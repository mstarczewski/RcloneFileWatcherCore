using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using RcloneFileWatcherCore.App;
using RcloneFileWatcherCore.Config;
using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging;
using RcloneFileWatcherCore.Logic.Interfaces;
using RcloneFileWatcherCore.Logic.Services;
using RcloneFileWatcherCore.Status;
using System.Collections.Concurrent;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace RcloneFileWatcherCore.Tests.App
{
    [TestClass]
    public class RuntimeReloadTests
    {
        [TestMethod]
        public void SavingConfig_ReloadsWatcherWithNewPaths_WithoutRestart()
        {
            // Arrange
            var logger = new Logger();
            var fileSystem = new FileSystemService();
            var runner = new Mock<IBatchExecutionService>().Object;
            var fileDTOs = new ConcurrentDictionary<string, FileDTO>();
            var status = new StatusService(fileDTOs, runner);

            var watchDir = Directory.CreateTempSubdirectory().FullName;
            var configFile = Path.GetTempFileName();

            var configService = new ConfigService(new ConfigDTO(), configFile, logger);
            using var controller = new RuntimeController(logger, fileSystem, runner, status, configService, fileDTOs);

            // Act: start with no paths, then save a config that adds one watched directory.
            controller.Start();
            var before = status.GetStatus();

            configService.Save(new ConfigDTO
            {
                SyncIntervalSeconds = 5,
                Path = new List<PathDTO>
                {
                    new PathDTO
                    {
                        WatchingPath = watchDir,
                        RcloneFilesFromPath = Path.Combine(watchDir, "files-from.txt")
                    }
                }
            });
            var after = status.GetStatus();

            // Assert: watcher kept running and is now watching the new path; file was persisted.
            Assert.AreEqual(0, before.WatchedPaths.Count);
            Assert.IsTrue(after.WatcherRunning);
            Assert.AreEqual(1, after.WatchedPaths.Count);
            Assert.AreEqual(watchDir, after.WatchedPaths[0]);
            Assert.IsTrue(File.Exists(configFile));

            // Cleanup
            controller.Stop();
            Assert.IsFalse(status.GetStatus().WatcherRunning);

            File.Delete(configFile);
            Directory.Delete(watchDir, recursive: true);
        }

        [TestMethod]
        public void Start_DoesNotWaitForTheStartupFullSync()
        {
            // Arrange: a startup full sync that keeps running until the test releases it.
            // Not disposed on purpose: the background sync may still be leaving Wait() when the
            // test method returns.
            var syncStarted = new ManualResetEventSlim();
            var releaseSync = new ManualResetEventSlim();
            var runnerMock = new Mock<IBatchExecutionService>();
            runnerMock.Setup(x => x.ExecuteBatch("fullsync.sh"))
                .Callback(() => { syncStarted.Set(); releaseSync.Wait(10000); })
                .Returns(true);

            var logger = new Logger();
            var fileDTOs = new ConcurrentDictionary<string, FileDTO>();
            var status = new StatusService(fileDTOs, runnerMock.Object);
            var configFile = Path.GetTempFileName();
            var configService = new ConfigService(
                new ConfigDTO { RunOneTimeFullStartupSync = true, RunOneTimeFullStartupSyncBatch = "fullsync.sh" },
                configFile, logger);
            using var controller = new RuntimeController(logger, new FileSystemService(), runnerMock.Object, status, configService, fileDTOs);

            try
            {
                // Act: Start() must return while the full sync is still in progress.
                controller.Start();

                // Assert: the sync runs in the background and the runtime is already usable.
                Assert.IsTrue(syncStarted.Wait(10000), "The startup full sync did not start.");
                Assert.IsFalse(releaseSync.IsSet);
                Assert.IsTrue(controller.IsRunning);
                Assert.IsTrue(status.GetStatus().WatcherRunning);
            }
            finally
            {
                releaseSync.Set();
                controller.Stop();
                File.Delete(configFile);
            }
        }

        [TestMethod]
        public async Task SyncNow_RetriesAtOnce_AChangeThatWasWaitingForItsRetry()
        {
            var runnerMock = new Mock<IBatchExecutionService>();
            runnerMock.Setup(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()))
                .Returns(true);
            var logger = new Logger();
            var fileDTOs = new ConcurrentDictionary<string, FileDTO>();
            var status = new StatusService(fileDTOs, runnerMock.Object);
            var watchDir = Directory.CreateTempSubdirectory().FullName;
            var configFile = Path.GetTempFileName();
            var configService = new ConfigService(new ConfigDTO
            {
                RunOneTimeFullStartupSync = false,
                Path = new List<PathDTO>
                {
                    new PathDTO
                    {
                        WatchingPath = watchDir,
                        SyncMode = SyncMode.Managed,
                        RcloneCommand = new RcloneCommandDTO { Source = watchDir, Destination = "remote:dst" }
                    }
                }
            }, configFile, logger);
            using var controller = new RuntimeController(logger, new FileSystemService(), runnerMock.Object, status, configService, fileDTOs);

            try
            {
                controller.Start();

                // A change whose last rclone run failed: its next attempt is an hour away.
                fileDTOs["k"] = new FileDTO
                {
                    SourcePath = watchDir,
                    PathPreparedToSync = "gone.txt",
                    FullPath = Path.Combine(watchDir, "gone.txt"),
                    NotifyFilters = NotifyFilters.FileName | NotifyFilters.LastWrite,
                    WatcherChangeTypes = WatcherChangeTypes.Deleted,
                    TimeStampTicks = 1,
                    FailedAttempts = 4,
                    NextAttemptUtcTicks = DateTime.UtcNow.AddHours(1).Ticks
                };

                var succeeded = await controller.SyncNowAsync();

                // "Sync now" does not wait for the pause to run out.
                Assert.IsTrue(succeeded);
                runnerMock.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()), Times.Once);
                Assert.AreEqual(0, fileDTOs.Count);
            }
            finally
            {
                controller.Stop();
                File.Delete(configFile);
                Directory.Delete(watchDir, recursive: true);
            }
        }

        [TestMethod]
        public void InvalidPathInNewConfig_LeavesTheWatcherStopped_AndRecoversOnTheNextSave()
        {
            var logger = new Logger();
            var runner = new Mock<IBatchExecutionService>().Object;
            var fileDTOs = new ConcurrentDictionary<string, FileDTO>();
            var status = new StatusService(fileDTOs, runner);
            var goodDir = Directory.CreateTempSubdirectory().FullName;
            var missingDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            var configFile = Path.GetTempFileName();
            var configService = new ConfigService(new ConfigDTO { RunOneTimeFullStartupSync = false }, configFile, logger);
            using var controller = new RuntimeController(logger, new FileSystemService(), runner, status, configService, fileDTOs);

            try
            {
                controller.Start();

                // A valid path followed by one that does not exist: the reload fails as a whole.
                configService.Save(new ConfigDTO
                {
                    RunOneTimeFullStartupSync = false,
                    Path = new List<PathDTO>
                    {
                        new PathDTO { WatchingPath = goodDir, RcloneFilesFromPath = "files-from.txt" },
                        new PathDTO { WatchingPath = missingDir, RcloneFilesFromPath = "files-from.txt" }
                    }
                });
                Assert.IsFalse(controller.IsRunning);
                Assert.IsFalse(status.GetStatus().WatcherRunning);

                // Fixing the config and saving again brings the watcher back without a restart.
                configService.Save(new ConfigDTO
                {
                    RunOneTimeFullStartupSync = false,
                    Path = new List<PathDTO> { new PathDTO { WatchingPath = goodDir, RcloneFilesFromPath = "files-from.txt" } }
                });
                Assert.IsTrue(controller.IsRunning);
            }
            finally
            {
                controller.Stop();
                File.Delete(configFile);
                Directory.Delete(goodDir, recursive: true);
            }
        }
    }
}
