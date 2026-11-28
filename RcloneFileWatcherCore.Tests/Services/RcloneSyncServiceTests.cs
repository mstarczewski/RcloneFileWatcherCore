using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Interfaces;
using RcloneFileWatcherCore.Logic.Services;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace RcloneFileWatcherCore.Tests.Services
{
    [TestClass]
    public class RcloneSyncServiceTests
    {
        private static (RcloneSyncService svc, Mock<IBatchExecutionService> runner, ConcurrentDictionary<string, FileDTO> queue)
            Build(List<PathDTO> paths)
        {
            var logger = new Mock<ILogger>().Object;
            var fileSystem = new Mock<IFileSystem>().Object;
            var queue = new ConcurrentDictionary<string, FileDTO>();
            var prepare = new FilePrepareService(logger, paths, queue, fileSystem);
            var runner = new Mock<IBatchExecutionService>();
            return (new RcloneSyncService(logger, prepare, queue, runner.Object), runner, queue);
        }

        private static PathDTO ManagedPath(string dir) => new PathDTO
        {
            Enabled = true,
            WatchingPath = dir,
            SyncMode = SyncMode.Managed,
            RcloneCommand = new RcloneCommandDTO { Source = dir, Destination = "remote:dst" }
        };

        private static void VerifyNoRclone(Mock<IBatchExecutionService> runner)
        {
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()), Times.Never);
            runner.Verify(x => x.ExecuteBatch(It.IsAny<string>()), Times.Never);
        }

        [TestMethod]
        public void EmptyQueue_DoesNotInvokeRclone()
        {
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, _) = Build(config.Path);

            var result = svc.Execute(config);

            Assert.IsTrue(result); // nothing to do is success, not failure
            VerifyNoRclone(runner);
        }

        [TestMethod]
        public void QuietPeriod_DefersWhileChangesAreFresh()
        {
            var config = new ConfigDTO
            {
                QuietPeriodSeconds = 30,
                QuietPeriodMaxWaitSeconds = 300,
                Path = new List<PathDTO> { ManagedPath("/watched") }
            };
            var (svc, runner, queue) = Build(config.Path);

            // A change enqueued just now → within the quiet window → sync is deferred.
            queue["k"] = new FileDTO
            {
                SourcePath = "/watched",
                PathPreparedToSync = "x.txt",
                FullPath = "/watched/x.txt",
                EnqueuedUtcTicks = System.DateTime.UtcNow.Ticks,
                TimeStampTicks = 1
            };

            var result = svc.Execute(config);

            Assert.IsTrue(result);
            VerifyNoRclone(runner);
        }

        [TestMethod]
        public void QueuedChangeForUnknownPath_DoesNotInvokeRclone()
        {
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, queue) = Build(config.Path);

            // A change whose source path is not configured must not trigger any rclone run.
            queue["k"] = new FileDTO { SourcePath = "/some/other/path", TimeStampTicks = 1 };

            var result = svc.Execute(config);

            Assert.IsTrue(result);
            VerifyNoRclone(runner);
        }

        // A queued "file deleted" event: it passes the filter without touching the real disk
        // (the mocked file system reports the file as gone, which is what a delete looks like).
        private static FileDTO DeletedFile(string dir, string name) => new FileDTO
        {
            SourcePath = dir,
            PathPreparedToSync = name,
            FullPath = dir + "/" + name,
            NotifyFilters = System.IO.NotifyFilters.FileName | System.IO.NotifyFilters.LastWrite,
            WatcherChangeTypes = System.IO.WatcherChangeTypes.Deleted,
            TimeStampTicks = 1
        };

        private static void SetupRclone(Mock<IBatchExecutionService> runner, bool succeeds)
            => runner.Setup(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()))
                     .Returns(succeeds);

        [TestMethod]
        public void SuccessfulRclone_ReportsSuccess_AndEmptiesTheQueue()
        {
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, queue) = Build(config.Path);
            queue["k"] = DeletedFile("/watched", "gone.txt");
            SetupRclone(runner, succeeds: true);

            var result = svc.Execute(config);

            Assert.IsTrue(result);
            Assert.AreEqual(0, queue.Count);
            // The changed-files list goes to rclone via stdin ("-") in the default managed mode.
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), "-",
                It.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "gone.txt")), Times.Once);
        }

        [TestMethod]
        public void FailedRclone_ReportsFailure_AndRequeuesTheChange()
        {
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, queue) = Build(config.Path);
            queue["k"] = DeletedFile("/watched", "gone.txt");
            SetupRclone(runner, succeeds: false);

            var result = svc.Execute(config);

            Assert.IsFalse(result); // the dashboard must not show "Done." for a failed run
            Assert.AreEqual(1, queue.Count, "The change must be retried, not dropped.");
            Assert.AreEqual(1, queue["k"].FailedAttempts);
        }

        [TestMethod]
        public void FailedRclone_GivesUpAfterThreeAttempts()
        {
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, queue) = Build(config.Path);
            queue["k"] = DeletedFile("/watched", "gone.txt");
            SetupRclone(runner, succeeds: false);

            svc.Execute(config);
            svc.Execute(config);
            Assert.AreEqual(1, queue.Count, "Still retrying after two failures.");
            svc.Execute(config);

            Assert.AreEqual(0, queue.Count, "A permanently failing change must not be retried forever.");
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()), Times.Exactly(3));
        }

        [TestMethod]
        public void StopRequest_EndsTheJob_AndKeepsEverythingQueued()
        {
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/a"), ManagedPath("/b") } };
            var (svc, runner, queue) = Build(config.Path);
            queue["a"] = DeletedFile("/a", "one.txt");
            queue["b"] = DeletedFile("/b", "two.txt");

            // "Stop rclone" arrives while the first path's rclone runs: it is killed (returns false).
            var generation = 0;
            runner.SetupGet(x => x.CancelGeneration).Returns(() => generation);
            runner.Setup(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()))
                  .Callback(() => generation++)
                  .Returns(false);

            var result = svc.Execute(config);

            Assert.IsFalse(result);
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()), Times.Once);
            Assert.AreEqual(2, queue.Count, "Neither path's change may be lost by a stop.");
            Assert.IsTrue(queue.Values.All(f => f.FailedAttempts == 0), "A user stop is not a failed attempt.");
        }

        [TestMethod]
        public void ScriptModeWithoutScript_ReportsFailure()
        {
            var path = new PathDTO { Enabled = true, WatchingPath = "/watched", SyncMode = SyncMode.Script, RcloneBatch = "" };
            var config = new ConfigDTO { Path = new List<PathDTO> { path } };
            var (svc, runner, queue) = Build(config.Path);
            queue["k"] = DeletedFile("/watched", "gone.txt");

            var result = svc.Execute(config);

            Assert.IsFalse(result); // nothing ran, so this is not a success
            VerifyNoRclone(runner);
        }
    }
}
