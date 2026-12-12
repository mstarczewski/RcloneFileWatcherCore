using Microsoft.Extensions.Hosting;
using RcloneFileWatcherCore.Globals;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace RcloneFileWatcherCore.App
{
    /// <summary>How the host reacts when the runtime cannot start with the loaded configuration.</summary>
    public class WatcherHostOptions
    {
        /// <summary>
        /// False (console app): a start failure is fatal, as before. True (web GUI): the failure
        /// is logged and the host keeps running with the watcher stopped, so the configuration
        /// can be corrected from the browser.
        /// </summary>
        public bool ContinueOnStartFailure { get; set; }
    }

    /// <summary>
    /// Hosts the runtime inside the generic host. Replaces the old blocking
    /// <c>AutoResetEvent.WaitOne()</c> loop: the watcher (FileSystemWatcher) and scheduler
    /// (timer) run on their own threads via the <see cref="IRuntimeController"/>, so startup
    /// only kicks them off and the host keeps the process alive until shutdown.
    /// </summary>
    public class WatcherHostedService : BackgroundService
    {
        private readonly ILogger _logger;
        private readonly IRuntimeController _controller;
        private readonly WatcherHostOptions _options;

        public WatcherHostedService(ILogger logger, IRuntimeController controller, WatcherHostOptions options)
        {
            _logger = logger;
            _controller = controller;
            _options = options;
        }

        /// <summary>
        /// Starts the runtime synchronously, as part of the host start. Deliberately not in
        /// <see cref="ExecuteAsync"/>: since .NET 10 BackgroundService runs ExecuteAsync on a
        /// background task, so a start failure there would never reach <c>host.Run()</c> - the
        /// console app would stop silently with exit code 0 instead of reporting a fatal error.
        /// </summary>
        public override Task StartAsync(CancellationToken cancellationToken)
        {
            _logger.Log(Enums.LogLevel.Always, AppVersion.GetVersion());
            try
            {
                _controller.Start();
            }
            catch (Exception ex) when (_options.ContinueOnStartFailure)
            {
                // e.g. a watched directory that no longer exists. With a GUI attached the host
                // must come up anyway, otherwise there is nothing to fix the configuration with.
                _logger.Log(Enums.LogLevel.Error, "Watcher could not be started; correct the configuration and save it to try again", ex);
            }
            return base.StartAsync(cancellationToken);
        }

        // Nothing to run in the background: the watcher and scheduler run on their own threads.
        protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.CompletedTask;

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            _controller.Stop();
            await base.StopAsync(cancellationToken);
        }
    }
}
