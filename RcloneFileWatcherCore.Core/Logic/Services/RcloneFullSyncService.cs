using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Interfaces;
using System;
using System.Linq;

namespace RcloneFileWatcherCore.Logic.Services
{
    public class RcloneFullSyncService : IRcloneJobService
    {
        private readonly ILogger _logger;
        private readonly IBatchExecutionService _rcloneRunner;
        public RcloneFullSyncService(ILogger logger, IBatchExecutionService rcloneRunner)
        {
            _logger = logger;
            _rcloneRunner = rcloneRunner;
        }
        public bool Execute(ConfigDTO configDTO)
        {
            try
            {
                if (configDTO.FullSyncMode == SyncMode.Managed)
                {
                    // Disabled commands stay in the config but are skipped here.
                    var commands = configDTO.FullSyncCommands?.Where(c => c != null && c.Enabled).ToList();
                    if (commands == null || commands.Count == 0)
                    {
                        _logger.Log(LogLevel.Information, "Skipping full sync (no enabled managed commands configured).");
                        return false;
                    }

                    _logger.Log(LogLevel.Information, $"Running full sync ({commands.Count} managed command(s)).");
                    var allSucceeded = true;
                    var cancelGeneration = _rcloneRunner.CancelGeneration;
                    foreach (var command in commands)
                    {
                        // "Stop rclone" ends the whole full sync, not just the running command.
                        if (_rcloneRunner.CancelGeneration != cancelGeneration)
                        {
                            _logger.Log(LogLevel.Information, "Full sync stopped on request; remaining command(s) skipped.");
                            return false;
                        }

                        // Full sync = whole-tree reconcile: no --include-from filter. A failed
                        // command doesn't stop the others (they usually target different remotes),
                        // but the job as a whole reports the failure.
                        if (!_rcloneRunner.ExecuteCommand(command, includeFromPath: null))
                            allSucceeded = false;
                    }
                    return allSucceeded;
                }

                if (!string.IsNullOrWhiteSpace(configDTO.RunOneTimeFullStartupSyncBatch))
                {
                    _logger.Log(LogLevel.Information, "Running full sync.");
                    return _rcloneRunner.ExecuteBatch(configDTO.RunOneTimeFullStartupSyncBatch);
                }

                _logger.Log(LogLevel.Information, "Skipping full sync.");
                return false;
            }
            catch (Exception ex)
            {
                _logger.Log(LogLevel.Error, "Exception during full sync start", ex);
                return false;
            }
        }
    }
}