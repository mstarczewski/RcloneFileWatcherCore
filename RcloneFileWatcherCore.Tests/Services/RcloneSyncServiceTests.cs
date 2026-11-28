using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Interfaces;
using RcloneFileWatcherCore.Logic.Services;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace RcloneFileWatcherCore.Tests.Services
{
    [TestClass]
    public class RcloneSyncServiceTests
    {
        private static (RcloneSyncService svc, Mock<IBatchExecutionService> runner, ConcurrentDictionary<string, FileDTO> queue)
            Build(List<PathDTO> paths, Func<DateTime> clock = null, Mock<ILogger> loggerMock = null)
        {
            var logger = (loggerMock ?? new Mock<ILogger>()).Object;
            var fileSystem = new Mock<IFileSystem>().Object;
            var queue = new ConcurrentDictionary<string, FileDTO>();
            var prepare = new FilePrepareService(logger, paths, queue, fileSystem);
            var runner = new Mock<IBatchExecutionService>();
            return (new RcloneSyncService(logger, prepare, queue, runner.Object, clock), runner, queue);
        }

        // Start of the fake clock used by the retry tests.
        private static readonly DateTime T0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        private static void VerifyRcloneRuns(Mock<IBatchExecutionService> runner, int expected, string because = null)
        {
            var actual = runner.Invocations.Count(i => i.Method.Name == nameof(IBatchExecutionService.ExecuteCommand));
            Assert.AreEqual(expected, actual, because);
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
        public void FailedChange_IsRetriedAfterGrowingPauses_NotOnEveryCycle()
        {
            var now = T0;
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, queue) = Build(config.Path, () => now);
            queue["k"] = DeletedFile("/watched", "gone.txt");
            SetupRclone(runner, succeeds: false);

            svc.Execute(config);                       // fails -> next attempt in 1 min
            VerifyRcloneRuns(runner, 1);
            now = T0.AddSeconds(59); svc.Execute(config);
            VerifyRcloneRuns(runner, 1, "not before the 1 min pause is over");
            now = T0.AddMinutes(1); svc.Execute(config);    // fails -> 5 min
            VerifyRcloneRuns(runner, 2);
            now = now.AddMinutes(4); svc.Execute(config);
            VerifyRcloneRuns(runner, 2, "not before the 5 min pause is over");
            now = now.AddMinutes(1); svc.Execute(config);   // fails -> 15 min
            VerifyRcloneRuns(runner, 3);
            now = now.AddMinutes(14); svc.Execute(config);
            VerifyRcloneRuns(runner, 3, "not before the 15 min pause is over");
            now = now.AddMinutes(1); svc.Execute(config);   // fails -> 60 min
            VerifyRcloneRuns(runner, 4);
            now = now.AddMinutes(59); svc.Execute(config);
            VerifyRcloneRuns(runner, 4, "not before the 60 min pause is over");
            now = now.AddMinutes(1); svc.Execute(config);   // hourly from here on
            VerifyRcloneRuns(runner, 5);
            now = now.AddMinutes(60); svc.Execute(config);
            VerifyRcloneRuns(runner, 6);

            Assert.AreEqual(1, queue.Count, "The change is still queued.");
        }

        [TestMethod]
        public void ChangeThatKeepsFailing_IsDroppedAfter24Hours_WithAnError()
        {
            var now = T0;
            var logger = new Mock<ILogger>();
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, queue) = Build(config.Path, () => now, logger);
            queue["k"] = DeletedFile("/watched", "gone.txt");
            SetupRclone(runner, succeeds: false);

            // A longer outage: one attempt per hour for a whole day keeps the change queued.
            for (var hour = 0; hour < 24; hour++)
            {
                svc.Execute(config);
                Assert.AreEqual(1, queue.Count, $"Still retried {hour} h after the first failure.");
                now = now.AddHours(1);
            }
            logger.Verify(x => x.Log(LogLevel.Error, It.Is<string>(m => m.Contains("giving up")), It.IsAny<Exception>()), Times.Never);

            svc.Execute(config);    // 24 h after the first failure

            Assert.AreEqual(0, queue.Count, "A change that can never be synced must not be retried forever.");
            // An error, not a warning: it must reach the kept errors and the error e-mail.
            logger.Verify(x => x.Log(LogLevel.Error, It.Is<string>(m => m.Contains("giving up")), It.IsAny<Exception>()), Times.Once);
        }

        [TestMethod]
        public void RetryThatSucceeds_EmptiesTheQueue()
        {
            var now = T0;
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, queue) = Build(config.Path, () => now);
            queue["k"] = DeletedFile("/watched", "gone.txt");
            SetupRclone(runner, succeeds: false);
            svc.Execute(config);

            // The link is back by the time the pause is over.
            SetupRclone(runner, succeeds: true);
            now = T0.AddMinutes(1);
            var result = svc.Execute(config);

            Assert.IsTrue(result);
            Assert.AreEqual(0, queue.Count);
        }

        [TestMethod]
        public void NewChange_IsSyncedAtOnce_WhileAnOlderOneWaitsForItsRetry()
        {
            var now = T0;
            var config = new ConfigDTO { Path = new List<PathDTO> { ManagedPath("/watched") } };
            var (svc, runner, queue) = Build(config.Path, () => now);
            queue["old"] = DeletedFile("/watched", "old.txt");
            SetupRclone(runner, succeeds: false);
            svc.Execute(config);    // old.txt now waits a minute

            queue["new"] = DeletedFile("/watched", "new.txt");
            SetupRclone(runner, succeeds: true);
            now = T0.AddSeconds(10);
            var result = svc.Execute(config);

            Assert.IsTrue(result);
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), "-",
                It.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "new.txt")), Times.Once);
            Assert.IsTrue(queue.ContainsKey("old"), "The failed change keeps waiting for its own retry.");
            Assert.IsFalse(queue.ContainsKey("new"));
        }

        [TestMethod]
        public void QuietPeriod_IsNotSwitchedOffByAChangeWaitingForARetry()
        {
            var now = T0;
            var config = new ConfigDTO
            {
                QuietPeriodSeconds = 30,
                QuietPeriodMaxWaitSeconds = 300,
                Path = new List<PathDTO> { ManagedPath("/watched") }
            };
            var (svc, runner, queue) = Build(config.Path, () => now);

            // An hour-old change that failed and is waiting; without ignoring it, "the oldest has
            // waited longer than the cap" would let every cycle through and defeat the debounce.
            var waiting = DeletedFile("/watched", "old.txt");
            waiting.EnqueuedUtcTicks = T0.AddHours(-1).Ticks;
            waiting.NextAttemptUtcTicks = T0.AddMinutes(30).Ticks;
            queue["old"] = waiting;

            var fresh = DeletedFile("/watched", "new.txt");
            fresh.EnqueuedUtcTicks = T0.Ticks;
            queue["new"] = fresh;

            var result = svc.Execute(config);

            Assert.IsTrue(result);
            VerifyNoRclone(runner);
            Assert.AreEqual(2, queue.Count);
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
