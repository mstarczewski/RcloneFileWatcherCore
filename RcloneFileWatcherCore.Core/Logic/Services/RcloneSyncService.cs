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
        // A change whose rclone run failed is tried again after a growing pause: 1, 5 and 15
        // minutes, then every hour (the last entry repeats). A link that is down for a few
        // minutes is covered by the short pauses; a longer outage by the hourly ones, without
        // re-running rclone - and re-logging its errors - on every sync cycle.
        private static readonly TimeSpan[] RetryDelays =
        {
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(5),
            TimeSpan.FromMinutes(15),
            TimeSpan.FromHours(1)
        };

        // How long a change keeps being retried, counted from its first failure. After that it
        // is dropped with an error, so a file that can never be synced does not retry forever.
        private static readonly TimeSpan RetryWindow = TimeSpan.FromHours(24);

        private readonly ILogger _logger;
        private readonly FilePrepareService _filePrepare;
        private readonly ConcurrentDictionary<string, FileDTO> _fileDTOs;
        private readonly IBatchExecutionService _rcloneRunner;
        private readonly Func<DateTime> _utcNow;

        /// <param name="utcNow">Clock used for the retry schedule and the quiet period; the
        /// system clock when omitted (tests pass their own).</param>
        public RcloneSyncService(ILogger logger, FilePrepareService filePrepare, ConcurrentDictionary<string, FileDTO> fileDTOs, IBatchExecutionService rcloneRunner, Func<DateTime> utcNow = null)
        {
            _logger = logger;
            _filePrepare = filePrepare;
            _fileDTOs = fileDTOs;
            _rcloneRunner = rcloneRunner;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }
        public bool Execute(ConfigDTO configDTO)
        {
            try
            {
                // Changes waiting for a retry are not part of this cycle until their time comes.
                var nowTicks = _utcNow().Ticks;

                // Optional quiet-period debounce: while changes keep arriving (e.g. a long copy),
                // wait until they settle (no new change for QuietPeriodSeconds) before syncing,
                // capped by QuietPeriodMaxWaitSeconds so continuous activity can't starve the sync.
                if (configDTO.QuietPeriodSeconds > 0)
                {
                    long newest = long.MinValue, oldest = long.MaxValue;
                    var count = 0;
                    foreach (var dto in _fileDTOs.Values)
                    {
                        // An old change that is waiting for a retry must not look like "the oldest
                        // has waited long enough" and switch the debounce off for the new ones.
                        if (dto.NextAttemptUtcTicks > nowTicks)
                            continue;
                        count++;
                        if (dto.EnqueuedUtcTicks > newest) newest = dto.EnqueuedUtcTicks;
                        if (dto.EnqueuedUtcTicks < oldest) oldest = dto.EnqueuedUtcTicks;
                    }
                    if (count > 0)
                    {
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
                    .Where(x => x.Value.TimeStampTicks <= lastTimeStamp && x.Value.NextAttemptUtcTicks <= nowTicks)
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

                    var files = _filePrepare.PrepareFilesToSync(sourcePath, lastTimeStamp, nowTicks, out var taken);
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
        /// Puts the changes of a failed run back in the queue instead of losing them until the
        /// next full sync. Each is retried after a growing pause (<see cref="RetryDelays"/>) for
        /// up to <see cref="RetryWindow"/> from its first failure; past that it is dropped and an
        /// error is logged, so it shows in the kept errors and in the error e-mail. A change that
        /// is waiting does not hold back new ones - they go out in the next cycle as usual. A run
        /// stopped by the user is not a failure: its changes are simply due again.
        /// </summary>
        private void Requeue(string sourcePath, List<KeyValuePair<string, FileDTO>> taken, bool stopped)
        {
            if (stopped)
            {
                var kept = 0;
                foreach (var entry in taken)
                {
                    // TryAdd: a newer event for the same path that arrived meanwhile takes precedence.
                    if (_fileDTOs.TryAdd(entry.Key, entry.Value))
                        kept++;
                }
                if (kept > 0)
                    _logger.Log(Enums.LogLevel.Information, $"Sync {sourcePath} was stopped: {kept} change(s) stay queued.");
                return;
            }

            var now = _utcNow().Ticks;
            var givenUp = 0;
            var retries = new SortedDictionary<TimeSpan, int>();
            foreach (var entry in taken)
            {
                var change = entry.Value;
                change.FailedAttempts++;
                if (change.FirstFailureUtcTicks == 0)
                    change.FirstFailureUtcTicks = now;

                if (now - change.FirstFailureUtcTicks >= RetryWindow.Ticks)
                {
                    givenUp++;
                    continue;
                }

                var delay = RetryDelays[Math.Min(change.FailedAttempts, RetryDelays.Length) - 1];
                change.NextAttemptUtcTicks = now + delay.Ticks;
                if (_fileDTOs.TryAdd(entry.Key, change))
                    retries[delay] = retries.TryGetValue(delay, out var n) ? n + 1 : 1;
            }

            if (retries.Count > 0)
            {
                var schedule = string.Join(", ", retries.Select(r => $"{r.Value} change(s) in {r.Key.TotalMinutes:F0} min"));
                _logger.Log(Enums.LogLevel.Warning,
                    $"Sync {sourcePath} did not complete; will retry {schedule} (a change is retried for up to {RetryWindow.TotalHours:F0} h).");
            }
            if (givenUp > 0)
            {
                _logger.Log(Enums.LogLevel.Error,
                    $"Sync {sourcePath}: giving up on {givenUp} change(s) that kept failing for {RetryWindow.TotalHours:F0} h. They are no longer queued - run a full sync to reconcile them.");
            }
        }
    }
}