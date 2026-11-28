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
        /// its changes back in the queue; this bounds the retries.</summary>
        public int FailedAttempts { get; set; }
    }
}
