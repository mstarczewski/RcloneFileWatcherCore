using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;

namespace RcloneFileWatcherCore.Logic.Services
{
    public class FileWatcherService : IDisposable
    {
        private const int BufferSize = 65536;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<string, FileDTO> _fileDTOs;
        private readonly List<PathDTO> _filePathDTO;
        private readonly List<FileSystemWatcher> _fileWatcherList = new();

        public FileWatcherService(ILogger logger, ConcurrentDictionary<string, FileDTO> fileDTOs, List<PathDTO> filePathDTO)
        {
            _logger = logger;
            _fileDTOs = fileDTOs;
            _filePathDTO = filePathDTO;
        }

        public void Start()
        {
            try
            {
                foreach (var item in _filePathDTO)
                {
                    _fileWatcherList.Add(CreateAndRegisterWatcher(item.WatchingPath, NotifyFilters.FileName | NotifyFilters.LastWrite, true));
                    _fileWatcherList.Add(CreateAndRegisterWatcher(item.WatchingPath, NotifyFilters.DirectoryName, false));
                    _logger.Log(Enums.LogLevel.Information, $"Watching: {item.WatchingPath}");
                }
            }
            catch
            {
                // One bad path fails the whole start. Tear down the watchers already created for
                // the earlier paths - otherwise they would keep feeding the queue of a runtime
                // that reports itself as stopped.
                Stop();
                throw;
            }
        }

        private FileSystemWatcher CreateAndRegisterWatcher(string path, NotifyFilters filters, bool isFileWatcher)
        {
            var watcher = new FileSystemWatcher
            {
                Path = path,
                NotifyFilter = filters,
                IncludeSubdirectories = true,
                EnableRaisingEvents = true,
                InternalBufferSize = BufferSize
            };

            watcher.Created += OnChanged;
            watcher.Deleted += OnChanged;
            watcher.Renamed += OnRenamed;
            watcher.Renamed += OnChanged;

            if (isFileWatcher)
                watcher.Changed += OnChanged;

            // FileSystemWatcher errors are environmental and usually transient (a backup creating a
            // restricted temp dir, the OS event buffer overflowing during a burst, a path briefly
            // unavailable). They don't mean the app failed - and the daily full sync reconciles any
            // events missed during a buffer overflow - so log them as Warning, not Error, to keep
            // them out of the kept-errors panel and the error emails.
            watcher.Error += (s, e) =>
               _logger.Log(Enums.LogLevel.Warning, $"Watcher issue at {path}: {e.GetException()?.Message}", e.GetException());

            return watcher;
        }

        private void OnRenamed(object sender, RenamedEventArgs e)
        {
            AddRenamedOldPathToCollection(e, (FileSystemWatcher)sender, Globals.TimeStamp.GetTimestampTicks());
        }

        private void OnChanged(object sender, FileSystemEventArgs e)
        {
            AddChangesToCollection(e, (FileSystemWatcher)sender, Globals.TimeStamp.GetTimestampTicks());
        }

        private void AddRenamedOldPathToCollection(RenamedEventArgs e, FileSystemWatcher watcher, long timestamp)
        {
            var isDir = watcher.NotifyFilter.HasFlag(NotifyFilters.DirectoryName);
            var relativeOldPath = GetRelativePath(watcher.Path, e.OldFullPath);
            var syncPath = isDir ? $"{relativeOldPath}/**" : relativeOldPath;
            // Key by the OLD path + kind (no timestamp/change-type) so repeated events for the same
            // path collapse to one entry, and the rename's old-path delete coexists with the new-path
            // entry. Latest event wins (upsert).
            var key = $"{watcher.Path};{relativeOldPath};{(isDir ? "D" : "F")}";

            _fileDTOs[key] = new FileDTO
            {
                SourcePath = watcher.Path,
                PathPreparedToSync = syncPath,
                FullPath = e.OldFullPath,
                NotifyFilters = watcher.NotifyFilter,
                WatcherChangeTypes = WatcherChangeTypes.Deleted,
                TimeStampTicks = timestamp,
                EnqueuedUtcTicks = DateTime.UtcNow.Ticks
            };

            _logger.Log(Enums.LogLevel.Debug, $"Action:{WatcherChangeTypes.Deleted} - {syncPath}");
        }

        private void AddChangesToCollection(FileSystemEventArgs e, FileSystemWatcher watcher, long timestamp)
        {
            var isDir = watcher.NotifyFilter.HasFlag(NotifyFilters.DirectoryName);
            var relativePath = GetRelativePath(watcher.Path, e.FullPath);
            var syncPath = isDir ? $"{relativePath}/**" : relativePath;
            // Key by path + kind only (no timestamp/change-type), latest event wins (upsert): a
            // file's Created+Changed and repeated Changes collapse to a single queue entry.
            var key = $"{watcher.Path};{relativePath};{(isDir ? "D" : "F")}";

            _fileDTOs[key] = new FileDTO
            {
                SourcePath = watcher.Path,
                PathPreparedToSync = syncPath,
                FullPath = e.FullPath,
                NotifyFilters = watcher.NotifyFilter,
                WatcherChangeTypes = e.ChangeType,
                TimeStampTicks = timestamp,
                EnqueuedUtcTicks = DateTime.UtcNow.Ticks
            };
            _logger.Log(Enums.LogLevel.Debug, $"Action:{e.ChangeType} - {syncPath}");
        }

        private static string GetRelativePath(string basePath, string fullPath)
        {
            var path = Path.GetRelativePath(basePath, fullPath);
            if (OperatingSystem.IsWindows())
            {
                return path.Replace('\\', '/');
            }
            return path;
        }

        /// <summary>
        /// Tears down all FileSystemWatchers so the service can be started again with a fresh
        /// configuration (used by the runtime reload path). Safe to call repeatedly.
        /// </summary>
        public void Stop()
        {
            foreach (var watcher in _fileWatcherList)
            {
                try
                {
                    watcher.EnableRaisingEvents = false;
                    watcher.Dispose();
                }
                catch (Exception ex)
                {
                    _logger.Log(Enums.LogLevel.Error, "Error disposing watcher", ex);
                }
            }
            _fileWatcherList.Clear();
        }

        public void Dispose() => Stop();
    }
}
