using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Interfaces;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RcloneFileWatcherCore.Logic.Services
{
    public class FilePrepareService
    {
        private readonly ConcurrentDictionary<string, FileDTO> _fileList;
        private readonly List<PathDTO> _syncPathDTO;
        private readonly ILogger _logger;
        private readonly IFileSystem _fileSystem;

        public FilePrepareService(ILogger logger, List<PathDTO> syncPathDTO, ConcurrentDictionary<string, FileDTO> fileList, IFileSystem fileSystem)
        {
            _logger = logger;
            _syncPathDTO = syncPathDTO;
            _fileList = fileList;
            _fileSystem = fileSystem;
        }

        /// <summary>
        /// Collects the list of changed paths to sync for the given source path (applying the
        /// exclude/ready filtering and clearing processed entries). Returns the lines for rclone's
        /// --include-from (empty if nothing changed), or null when the path is unknown. The caller
        /// decides whether to write them to a file or pipe them to rclone via stdin.
        /// </summary>
        public List<string> PrepareFilesToSync(string sourcePath, long lastTimeStamp)
            => PrepareFilesToSync(sourcePath, lastTimeStamp, long.MaxValue, out _);

        /// <summary>
        /// Same as <see cref="PrepareFilesToSync(string, long)"/>, additionally returning the queue
        /// entries that were taken for this run in <paramref name="taken"/> so the caller can put
        /// them back if rclone fails. Changes still waiting for a retry (their
        /// <see cref="FileDTO.NextAttemptUtcTicks"/> is after <paramref name="nowUtcTicks"/>) are
        /// left in the queue untouched.
        /// </summary>
        public List<string> PrepareFilesToSync(string sourcePath, long lastTimeStamp, long nowUtcTicks, out List<KeyValuePair<string, FileDTO>> taken)
        {
            taken = new List<KeyValuePair<string, FileDTO>>();
            _logger.Log(LogLevel.Information, $"Prepare files to sync {sourcePath}");
            var rclonePath = _syncPathDTO.FirstOrDefault(x => x.WatchingPath == sourcePath);
            if (rclonePath == null)
            {
                _logger.Log(LogLevel.Error, $"No Path found for source Path: {sourcePath}");
                return null;
            }

            var filesToWrite = new HashSet<string>();

            var items = _fileList
                .Where(x => x.Value.SourcePath == sourcePath
                    && x.Value.TimeStampTicks <= lastTimeStamp
                    && x.Value.NextAttemptUtcTicks <= nowUtcTicks)
                .ToList();

            foreach (var item in items)
            {
                if (IsFileFiltered(item.Value, rclonePath.ExcludeContains))
                {
                    _fileList.TryRemove(item.Key, out _);
                    continue;
                }

                if (IsFileReady(item.Value.FullPath))
                {
                    string fileNameFinal = ToFilterPattern(item.Value);
                    if (!string.IsNullOrEmpty(fileNameFinal))
                    {
                        filesToWrite.Add(fileNameFinal);
                        // Remove exactly the entry we read: if a newer event replaced it in the
                        // meantime, that one stays queued for the next cycle.
                        if (_fileList.TryRemove(item))
                            taken.Add(item);
                    }
                }
            }

            return filesToWrite.ToList();
        }

        /// <summary>
        /// Turns a queued change into a line for rclone's --include-from. Every line is a glob
        /// pattern there, so the literal path is escaped; a directory event keeps its "/**" suffix,
        /// which is the only part meant as a wildcard.
        /// </summary>
        private static string ToFilterPattern(FileDTO file)
        {
            const string directorySuffix = "/**";
            var path = NormalizePath(file.PathPreparedToSync);
            if (string.IsNullOrEmpty(path))
                return string.Empty;

            if (file.NotifyFilters == NotifyFilters.DirectoryName && path.EndsWith(directorySuffix, StringComparison.Ordinal))
                return EscapeGlob(path.Substring(0, path.Length - directorySuffix.Length)) + directorySuffix;

            return EscapeGlob(path);
        }

        /// <summary>
        /// Escapes the characters rclone's filter syntax treats specially (<c>\ * ? [ ] { }</c>) so
        /// a file such as "Report [final].pdf" matches itself instead of being read as a character
        /// class. A leading <c>#</c> or <c>;</c> is escaped too - rclone would otherwise skip the
        /// whole line as a comment.
        /// </summary>
        public static string EscapeGlob(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            var sb = new StringBuilder(path.Length + 8);
            for (var i = 0; i < path.Length; i++)
            {
                var c = path[i];
                var special = c is '\\' or '*' or '?' or '[' or ']' or '{' or '}'
                    || (i == 0 && c is '#' or ';');
                if (special)
                    sb.Append('\\');
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Collapses the change list when a whole directory was created/renamed/deleted: such an
        /// event is represented as a "<c>dir/**</c>" rule, so every individual entry under that
        /// directory (and any nested "<c>dir/sub/**</c>" rule) is redundant and removed. Turns a
        /// burst of thousands of per-file lines into one rule that rclone resolves by walking just
        /// that subtree. No-op when there are no directory rules.
        /// </summary>
        public static List<string> CollapseDirectoryRules(List<string> entries)
        {
            if (entries == null || entries.Count == 0)
                return entries;

            // A directory rule is "<prefix>/**"; keep the prefix WITH its trailing slash, e.g. "a/b/".
            var ruleBases = entries
                .Where(e => e.EndsWith("/**", StringComparison.Ordinal))
                .Select(e => e.Substring(0, e.Length - 2))
                .ToList();
            if (ruleBases.Count == 0)
                return entries;

            var result = new List<string>(entries.Count);
            foreach (var e in entries)
            {
                if (e.EndsWith("/**", StringComparison.Ordinal))
                {
                    var prefix = e.Substring(0, e.Length - 2);
                    // Drop a nested rule (a/b/**) when a shorter rule (a/**) already covers it.
                    var coveredByShorter = ruleBases.Any(b => b.Length < prefix.Length && prefix.StartsWith(b, StringComparison.Ordinal));
                    if (!coveredByShorter)
                        result.Add(e);
                }
                else if (!ruleBases.Any(b => e.StartsWith(b, StringComparison.Ordinal)))
                {
                    result.Add(e); // a file not under any directory rule
                }
            }
            return result;
        }

        /// <summary>Writes the --include-from lines to a file (used in script mode and when the
        /// managed command is configured to read the filter from a file rather than stdin).</summary>
        public bool WriteIncludeFromFile(string path, IEnumerable<string> lines)
        {
            try
            {
                File.WriteAllLines(path, lines);
                return true;
            }
            catch (Exception ex)
            {
                _logger.Log(LogLevel.Error, $"Error writing include-from file {path}", ex);
                return false;
            }
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            if (OperatingSystem.IsWindows())
            {
                var normalized = path.Replace(@"\\", "/").Replace(@"\", "/");
                return normalized.StartsWith("/") ? normalized[1..] : normalized;
            }
            return path.StartsWith("/") ? path[1..] : path;
        }

        public bool IsFileFiltered(FileDTO fileDTO, List<string> excludeContains)
        {
            bool fileExists = _fileSystem.FileExists(fileDTO.FullPath);
            bool directoryExists = _fileSystem.DirectoryExists(fileDTO.FullPath);
            bool isCreatedDeletedRenamed = IsCreatedDeletedRenamed(fileDTO.WatcherChangeTypes);
            bool isExcluded = IsExcluded(ExclusionMatchPath(fileDTO), excludeContains);

            if ((IsExistingFile(fileDTO, fileExists)
                 || IsDeletedFile(fileDTO, fileExists)
                 || IsExistingDirectoryWithChange(fileDTO, directoryExists, isCreatedDeletedRenamed)
                 || IsDeletedDirectory(fileDTO, directoryExists))
                && !isExcluded)
            {
                return false;
            }
            return true;
        }

        private static bool IsExistingFile(FileDTO fileDTO, bool fileExists)
        {
            return !fileDTO.NotifyFilters.Equals(NotifyFilters.DirectoryName) && fileExists;
        }

        private static bool IsDeletedFile(FileDTO fileDTO, bool fileExists)
        {
            return !fileExists
                && !fileDTO.NotifyFilters.Equals(NotifyFilters.DirectoryName)
                && fileDTO.WatcherChangeTypes.Equals(WatcherChangeTypes.Deleted);
        }

        private static bool IsExistingDirectoryWithChange(FileDTO fileDTO, bool directoryExists, bool isCreatedDeletedRenamed)
        {
            return directoryExists
                && fileDTO.NotifyFilters.Equals(NotifyFilters.DirectoryName)
                && isCreatedDeletedRenamed;
        }

        private static bool IsDeletedDirectory(FileDTO fileDTO, bool directoryExists)
        {
            return !directoryExists
                && fileDTO.NotifyFilters.Equals(NotifyFilters.DirectoryName)
                && fileDTO.WatcherChangeTypes.Equals(WatcherChangeTypes.Deleted);
        }

        private static bool IsCreatedDeletedRenamed(WatcherChangeTypes changeType)
        {
            return changeType is WatcherChangeTypes.Created
                or WatcherChangeTypes.Deleted
                or WatcherChangeTypes.Renamed;
        }

        private static bool IsExcluded(string fullPath, List<string> excludeContains)
        {
            if (excludeContains == null || excludeContains.Count == 0)
                return false;

            // Paths use '\' on Windows, but exclusions are often written with '/' (as in the
            // docs: "/target/"), so match either spelling there.
            var slashed = Path.DirectorySeparatorChar == '\\' ? fullPath.Replace('\\', '/') : fullPath;

            // An empty entry would be contained in every path and silently stop the live sync.
            return excludeContains.Any(x => !string.IsNullOrEmpty(x) && (fullPath.Contains(x) || slashed.Contains(x)));
        }

        // The path the exclusion substrings are matched against. A directory event gets a trailing
        // separator, so an exclusion written as a folder - e.g. "/target/" for a Rust build output -
        // covers the event for that folder itself (".../target" created or deleted) and not only
        // the paths inside it. Without it, "target/**" would still reach rclone.
        private static string ExclusionMatchPath(FileDTO fileDTO)
        {
            var path = fileDTO.FullPath ?? string.Empty;
            var isDirectory = fileDTO.NotifyFilters == NotifyFilters.DirectoryName;
            if (!isDirectory || path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar))
                return path;
            return path + Path.DirectorySeparatorChar;
        }

        private bool IsFileReady(string filename)
        {
            try
            {
                _logger.Log(LogLevel.Debug, $"Is File Ready checking: {filename}");
                if (Directory.Exists(filename))
                    return true;
                if (!File.Exists(filename))
                    return true;
                // Opening exclusively (FileShare.None) succeeds only when no other process still
                // holds the file - that successful open is the readiness signal.
                using var inputStream = File.Open(filename, FileMode.Open, FileAccess.Read, FileShare.None);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
