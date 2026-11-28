using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Interfaces;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace RcloneFileWatcherCore.Logic.Services
{
    public class RcloneSyncService : IRcloneJobService
    {
        // How many failed rclone runs a queued change survives before it is dropped.
        private const int MaxSyncAttempts = 3;

        private readonly ILogger _logger;
        private readonly FilePrepareService _filePrepare;
        private readonly ConcurrentDictionary<string, FileDTO> _fileDTOs;
        private readonly IBatchExecutionService _rcloneRunner;

        public RcloneSyncService(ILogger logger, FilePrepareService filePrepare, ConcurrentDictionary<string, FileDTO> fileDTOs, IBatchExecutionService rcloneRunner)
        {
            _logger = logger;
            _filePrepare = filePrepare;
            _fileDTOs = fileDTOs;
            _rcloneRunner = rcloneRunner;
        }
        public bool Execute(ConfigDTO configDTO)
        {
            try
            {
                // Optional quiet-period debounce: while changes keep arriving (e.g. a long copy),
                // wait until they settle (no new change for QuietPeriodSeconds) before syncing,
                // capped by QuietPeriodMaxWaitSeconds so continuous activity can't starve the sync.
                if (configDTO.QuietPeriodSeconds > 0)
                {
                    long newest = long.MinValue, oldest = long.MaxValue;
                    var count = 0;
                    foreach (var dto in _fileDTOs.Values)
                    {
                        count++;
                        if (dto.EnqueuedUtcTicks > newest) newest = dto.EnqueuedUtcTicks;
                        if (dto.EnqueuedUtcTicks < oldest) oldest = dto.EnqueuedUtcTicks;
                    }
                    if (count > 0)
                    {
                        var nowTicks = DateTime.UtcNow.Ticks;
                        var quietS = (nowTicks - newest) / (double)TimeSpan.TicksPerSecond;
                        var waitedS = (nowTicks - oldest) / (double)TimeSpan.TicksPerSecond;
                        var maxWait = configDTO.QuietPeriodMaxWaitSeconds > 0 ? configDTO.QuietPeriodMaxWaitSeconds : int.MaxValue;
                        if (quietS < configDTO.QuietPeriodSeconds && waitedS < maxWait)
                        {
                            var capText = configDTO.QuietPeriodMaxWaitSeconds > 0 ? $"{configDTO.QuietPeriodMaxWaitSeconds}s" : "none";
                            _logger.Log(Enums.LogLevel.Information,
                                $"Deferring sync (quiet period): {count} change(s) queued; newest change {quietS:F0}s ago (need {configDTO.QuietPeriodSeconds}s of quiet); oldest has waited {waitedS:F0}s (max-wait cap {capText}).");
                            return true;
                        }
                    }
                }

                long lastTimeStamp = Globals.TimeStamp.GetTimestampTicks();
                Globals.TimeStamp.SetTimestampTicks();
                var sourcePathList = _fileDTOs
                    .Where(x => x.Value.TimeStampTicks <= lastTimeStamp)
                    .Select(x => x.Value.SourcePath)
                    .Distinct()
                    .ToList();

                var allSucceeded = true;
                var cancelGeneration = _rcloneRunner.CancelGeneration;

                foreach (var sourcePath in sourcePathList)
                {
                    if (string.IsNullOrWhiteSpace(sourcePath))
                        continue;

                    // "Stop rclone" ends the whole job; paths not reached yet stay queued.
                    if (_rcloneRunner.CancelGeneration != cancelGeneration)
                    {
                        _logger.Log(Enums.LogLevel.Information, "Sync stopped on request; remaining paths stay queued.");
                        allSucceeded = false;
                        break;
                    }

                    var files = _filePrepare.PrepareFilesToSync(sourcePath, lastTimeStamp, out var taken);
                    if (files == null || files.Count == 0)
                        continue;

                    // Optionally collapse whole-directory changes into a single "dir/**" rule.
                    if (configDTO.CollapseDirectoryChanges)
                        files = FilePrepareService.CollapseDirectoryRules(files);

                    var path = configDTO.Path?.FirstOrDefault(p => p.WatchingPath == sourcePath);
                    if (path == null || !path.Enabled)
                        continue;

                    // Visibility: how many entries this cycle hands to rclone (after collapsing).
                    _logger.Log(Enums.LogLevel.Information, $"Sync {sourcePath}: passing {files.Count} item(s) to rclone");

                    // null = nothing could be run (configuration problem, nothing to retry);
                    // false = the run failed, so its changes go back to the queue.
                    bool? succeeded = null;
                    try
                    {
                        if (path.SyncMode == Enums.SyncMode.Managed)
                        {
                            var cmd = path.RcloneCommand;
                            if (cmd == null)
                            {
                                _logger.Log(Enums.LogLevel.Error, $"Managed sync mode set but no rclone command configured for {sourcePath}");
                            }
                            else if (cmd.IncludeFrom && cmd.IncludeFromStdin)
                            {
                                // Pipe the list to rclone via stdin (--include-from -) - no file on disk.
                                succeeded = _rcloneRunner.ExecuteCommand(cmd, "-", files);
                            }
                            else
                            {
                                // Managed but reading the filter from a file (or no filter at all).
                                // Never run against a list that could not be written - the file would
                                // still hold the previous run's entries.
                                succeeded = (!cmd.IncludeFrom || _filePrepare.WriteIncludeFromFile(path.RcloneFilesFromPath, files))
                                    && _rcloneRunner.ExecuteCommand(cmd, path.RcloneFilesFromPath);
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(path.RcloneBatch))
                        {
                            // Script mode: the .bat/.sh references the --include-from file, so write it.
                            succeeded = _filePrepare.WriteIncludeFromFile(path.RcloneFilesFromPath, files)
                                && _rcloneRunner.ExecuteBatch(path.RcloneBatch);
                        }
                        else
                        {
                            _logger.Log(Enums.LogLevel.Error, $"Script sync mode set but no script configured for {sourcePath}");
                        }
                    }
                    catch (Exception ex)
                    {
                        // e.g. the script file is missing: fail this path only and keep going.
                        _logger.Log(Enums.LogLevel.Error, $"Could not run the sync for {sourcePath}", ex);
                        succeeded = false;
                    }

                    if (succeeded != true)
                        allSucceeded = false;
                    if (succeeded == false)
                        Requeue(sourcePath, taken, stopped: _rcloneRunner.CancelGeneration != cancelGeneration);
                }
                return allSucceeded;
            }
            catch (Exception ex)
            {
                _logger.Log(Enums.LogLevel.Error, "Exception during sync process", ex);
                return false;
            }
        }

        /// <summary>
        /// Puts the changes of a failed run back in the queue so the next cycle retries them,
        /// instead of losing them until the next full sync. Retries are bounded by
        /// <see cref="MaxSyncAttempts"/> so one permanently failing file can't keep the same run
        /// (and its errors) repeating forever. A run stopped by the user is not counted as a failure.
        /// </summary>
        private void Requeue(string sourcePath, List<KeyValuePair<string, FileDTO>> taken, bool stopped)
        {
            int requeued = 0, givenUp = 0;
            foreach (var entry in taken)
            {
                if (!stopped)
                    entry.Value.FailedAttempts++;

                if (entry.Value.FailedAttempts >= MaxSyncAttempts)
                {
                    givenUp++;
                    continue;
                }

                // TryAdd: a newer event for the same path that arrived meanwhile takes precedence.
                if (_fileDTOs.TryAdd(entry.Key, entry.Value))
                    requeued++;
            }

            if (requeued > 0)
                _logger.Log(Enums.LogLevel.Warning, $"Sync {sourcePath} did not complete: {requeued} change(s) re-queued for the next cycle.");
            if (givenUp > 0)
                _logger.Log(Enums.LogLevel.Warning, $"Sync {sourcePath}: giving up on {givenUp} change(s) after {MaxSyncAttempts} failed attempts; the next full sync will reconcile them.");
        }
    }
}