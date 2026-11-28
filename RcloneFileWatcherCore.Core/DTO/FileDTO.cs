using System.IO;

namespace RcloneFileWatcherCore.DTO
{
    public class FileDTO
    {
        public string PathPreparedToSync { get; set; }
        public string SourcePath { get; set; }
        public string FullPath { get; set; }
        public NotifyFilters NotifyFilters { get; set; }
        public WatcherChangeTypes WatcherChangeTypes { get; set; }
        public long TimeStampTicks { get; set; }

        /// <summary>Wall-clock time (UTC ticks) the change was enqueued - used by the optional
        /// quiet-period debounce to tell how long ago changes arrived.</summary>
        public long EnqueuedUtcTicks { get; set; }

        /// <summary>How many rclone runs that included this change have failed. A failed run puts
        /// its changes back in the queue; the count picks the pause before the next attempt.</summary>
        public int FailedAttempts { get; set; }

        /// <summary>When the first of those failures happened (UTC ticks); 0 = never failed.
        /// Bounds for how long the change keeps being retried.</summary>
        public long FirstFailureUtcTicks { get; set; }

        /// <summary>Earliest time (UTC ticks) the change may be handed to rclone again after a
        /// failed run; 0 = any time. Until then it stays queued but is left out of sync cycles.</summary>
        public long NextAttemptUtcTicks { get; set; }
    }
}
