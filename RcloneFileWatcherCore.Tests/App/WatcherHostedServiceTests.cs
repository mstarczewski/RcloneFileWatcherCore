using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using RcloneFileWatcherCore.App;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace RcloneFileWatcherCore.Tests.App
{
    [TestClass]
    public class WatcherHostedServiceTests
    {
        private static (WatcherHostedService service, Mock<ILogger> logger) Create(bool continueOnStartFailure)
        {
            var logger = new Mock<ILogger>();
            var controller = new Mock<IRuntimeController>();
            // What a watched directory that no longer exists looks like to the host.
            controller.Setup(x => x.Start()).Throws(new ArgumentException("The directory name is invalid."));
            var service = new WatcherHostedService(logger.Object, controller.Object,
                new WatcherHostOptions { ContinueOnStartFailure = continueOnStartFailure });
            return (service, logger);
        }

        // Depending on the runtime, BackgroundService runs ExecuteAsync inline in StartAsync (.NET 8)
        // or on a background task (.NET 10), so a failure surfaces from either of the two.
        private static async Task StartAndWaitAsync(WatcherHostedService service)
        {
            await service.StartAsync(CancellationToken.None);
            if (service.ExecuteTask != null)
                await service.ExecuteTask;
        }

        [TestMethod]
        public async Task StartFailure_WithGui_IsLogged_AndTheHostKeepsRunning()
        {
            var (service, logger) = Create(continueOnStartFailure: true);

            await StartAndWaitAsync(service); // must not throw

            logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<string>(), It.IsAny<ArgumentException>()), Times.Once);
        }

        [TestMethod]
        public async Task StartFailure_InTheConsoleApp_StaysFatal()
        {
            var (service, _) = Create(continueOnStartFailure: false);

            await Assert.ThrowsExceptionAsync<ArgumentException>(() => StartAndWaitAsync(service));
        }
    }
}
