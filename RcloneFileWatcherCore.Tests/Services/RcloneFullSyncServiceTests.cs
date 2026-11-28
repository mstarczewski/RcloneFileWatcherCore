using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Interfaces;
using RcloneFileWatcherCore.Logic.Services;
using System.Collections.Generic;

namespace RcloneFileWatcherCore.Tests.Services
{
    [TestClass]
    public class RcloneFullSyncServiceTests
    {
        private static RcloneFullSyncService Create(Mock<IBatchExecutionService> runner)
            => new RcloneFullSyncService(new Mock<ILogger>().Object, runner.Object);

        // A runner whose rclone invocations all succeed (a bare mock returns false = failed run).
        private static Mock<IBatchExecutionService> SucceedingRunner()
        {
            var runner = new Mock<IBatchExecutionService>();
            runner.Setup(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>())).Returns(true);
            runner.Setup(x => x.ExecuteBatch(It.IsAny<string>())).Returns(true);
            return runner;
        }

        [TestMethod]
        public void Managed_RunsEachCommandWithoutIncludeFrom()
        {
            var runner = SucceedingRunner();
            var service = Create(runner);
            var config = new ConfigDTO
            {
                FullSyncMode = SyncMode.Managed,
                FullSyncCommands = new List<RcloneCommandDTO>
                {
                    new RcloneCommandDTO { Command = "sync", Source = "/a", Destination = "r:a" },
                    new RcloneCommandDTO { Command = "sync", Source = "/b", Destination = "r:b" },
                }
            };

            var result = service.Execute(config);

            Assert.IsTrue(result);
            // Full sync passes a null include-from path (whole-tree reconcile) for each command.
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), null, It.IsAny<IReadOnlyList<string>>()), Times.Exactly(2));
            runner.Verify(x => x.ExecuteBatch(It.IsAny<string>()), Times.Never);
        }

        [TestMethod]
        public void Managed_NoCommands_DoesNothing()
        {
            var runner = new Mock<IBatchExecutionService>();
            var service = Create(runner);
            var config = new ConfigDTO { FullSyncMode = SyncMode.Managed, FullSyncCommands = new List<RcloneCommandDTO>() };

            var result = service.Execute(config);

            Assert.IsFalse(result);
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()), Times.Never);
        }

        [TestMethod]
        public void Managed_SkipsDisabledCommands()
        {
            var runner = SucceedingRunner();
            var service = Create(runner);
            var config = new ConfigDTO
            {
                FullSyncMode = SyncMode.Managed,
                FullSyncCommands = new List<RcloneCommandDTO>
                {
                    new RcloneCommandDTO { Command = "sync", Source = "/a", Destination = "r:a", Enabled = true },
                    new RcloneCommandDTO { Command = "sync", Source = "/b", Destination = "r:b", Enabled = false },
                }
            };

            var result = service.Execute(config);

            Assert.IsTrue(result);
            // Only the enabled command runs.
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), null, It.IsAny<IReadOnlyList<string>>()), Times.Once);
        }

        [TestMethod]
        public void Managed_AllDisabled_DoesNothing()
        {
            var runner = new Mock<IBatchExecutionService>();
            var service = Create(runner);
            var config = new ConfigDTO
            {
                FullSyncMode = SyncMode.Managed,
                FullSyncCommands = new List<RcloneCommandDTO>
                {
                    new RcloneCommandDTO { Command = "sync", Source = "/a", Enabled = false },
                }
            };

            var result = service.Execute(config);

            Assert.IsFalse(result);
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()), Times.Never);
        }

        [TestMethod]
        public void Script_RunsBatch()
        {
            var runner = SucceedingRunner();
            var service = Create(runner);
            var config = new ConfigDTO
            {
                FullSyncMode = SyncMode.Script,
                RunOneTimeFullStartupSyncBatch = "/opt/fullsync.sh"
            };

            var result = service.Execute(config);

            Assert.IsTrue(result);
            runner.Verify(x => x.ExecuteBatch("/opt/fullsync.sh"), Times.Once);
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()), Times.Never);
        }

        [TestMethod]
        public void Managed_FailedCommand_ReportsFailure_ButStillRunsTheOthers()
        {
            var runner = new Mock<IBatchExecutionService>();
            runner.Setup(x => x.ExecuteCommand(It.Is<RcloneCommandDTO>(c => c.Source == "/a"), null, It.IsAny<IReadOnlyList<string>>())).Returns(false);
            runner.Setup(x => x.ExecuteCommand(It.Is<RcloneCommandDTO>(c => c.Source == "/b"), null, It.IsAny<IReadOnlyList<string>>())).Returns(true);
            var service = Create(runner);
            var config = new ConfigDTO
            {
                FullSyncMode = SyncMode.Managed,
                FullSyncCommands = new List<RcloneCommandDTO>
                {
                    new RcloneCommandDTO { Command = "sync", Source = "/a", Destination = "r:a" },
                    new RcloneCommandDTO { Command = "sync", Source = "/b", Destination = "r:b" },
                }
            };

            var result = service.Execute(config);

            Assert.IsFalse(result); // rclone failed, so the job must not report success
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), null, It.IsAny<IReadOnlyList<string>>()), Times.Exactly(2));
        }

        [TestMethod]
        public void Managed_StopRequest_SkipsTheRemainingCommands()
        {
            var runner = new Mock<IBatchExecutionService>();
            var generation = 0;
            runner.SetupGet(x => x.CancelGeneration).Returns(() => generation);
            // "Stop rclone" arrives while the first command runs: it is killed (returns false).
            runner.Setup(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), null, It.IsAny<IReadOnlyList<string>>()))
                .Callback(() => generation++)
                .Returns(false);
            var service = Create(runner);
            var config = new ConfigDTO
            {
                FullSyncMode = SyncMode.Managed,
                FullSyncCommands = new List<RcloneCommandDTO>
                {
                    new RcloneCommandDTO { Command = "sync", Source = "/a", Destination = "r:a" },
                    new RcloneCommandDTO { Command = "sync", Source = "/b", Destination = "r:b" },
                    new RcloneCommandDTO { Command = "sync", Source = "/c", Destination = "r:c" },
                }
            };

            var result = service.Execute(config);

            Assert.IsFalse(result);
            runner.Verify(x => x.ExecuteCommand(It.IsAny<RcloneCommandDTO>(), null, It.IsAny<IReadOnlyList<string>>()), Times.Once);
        }

        [TestMethod]
        public void Script_FailedBatch_ReportsFailure()
        {
            var runner = new Mock<IBatchExecutionService>(); // ExecuteBatch returns false
            var service = Create(runner);
            var config = new ConfigDTO { FullSyncMode = SyncMode.Script, RunOneTimeFullStartupSyncBatch = "/opt/fullsync.sh" };

            Assert.IsFalse(service.Execute(config));
        }
    }
}
