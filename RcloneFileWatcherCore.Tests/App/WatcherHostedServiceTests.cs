using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using RcloneFileWatcherCore.App;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace RcloneFileWatcherCore.Tests.App
{
    [TestClass]
    public class WatcherHostedServiceTests
    {
        private static (WatcherHostedService service, Mock<ILogger> logger, Mock<IRuntimeController> controller) Create(bool continueOnStartFailure)
        {
            var logger = new Mock<ILogger>();
            var controller = new Mock<IRuntimeController>();
            // What a watched directory that no longer exists looks like to the host.
            controller.Setup(x => x.Start()).Throws(new ArgumentException("The directory name is invalid."));
            var service = new WatcherHostedService(logger.Object, controller.Object,
                new WatcherHostOptions { ContinueOnStartFailure = continueOnStartFailure });
            return (service, logger, controller);
        }

        // A bare generic host, like the console app builds (no default logging providers).
        private static IHost BuildHost(WatcherHostedService service) =>
            new HostBuilder()
                .ConfigureServices(s => s.AddHostedService(_ => service))
                .Build();

        [TestMethod]
        public async Task StartFailure_WithGui_IsLogged_AndTheHostKeepsRunning()
        {
            var (service, logger, _) = Create(continueOnStartFailure: true);
            using var host = BuildHost(service);

            await host.StartAsync(); // must not throw

            logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<string>(), It.IsAny<ArgumentException>()), Times.Once);
            var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
            Assert.IsFalse(lifetime.ApplicationStopping.IsCancellationRequested, "the host must keep running");

            await host.StopAsync();
        }

        [TestMethod]
        public async Task StartFailure_InTheConsoleApp_FailsTheHostStart()
        {
            // Regression guard: since .NET 10 BackgroundService runs ExecuteAsync on a background
            // task, so a start failure there no longer reaches host.Run() - the console app would
            // stop silently with exit code 0. The failure must surface from the host start itself.
            var (service, _, _) = Create(continueOnStartFailure: false);
            using var host = BuildHost(service);

            await Assert.ThrowsExactlyAsync<ArgumentException>(() => host.StartAsync());
        }

        [TestMethod]
        public async Task StartFailure_InTheConsoleApp_SurfacesFromStartAsync()
        {
            var (service, _, _) = Create(continueOnStartFailure: false);

            await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.StartAsync(CancellationToken.None));
        }

        [TestMethod]
        public async Task Stop_StopsTheRuntime()
        {
            var (service, _, controller) = Create(continueOnStartFailure: true);
            using var host = BuildHost(service);

            await host.StartAsync();
            await host.StopAsync();

            controller.Verify(x => x.Stop(), Times.Once);
        }
    }
}
