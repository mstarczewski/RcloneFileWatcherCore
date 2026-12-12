using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using System;

namespace RcloneFileWatcherCore.Infrastructure.Logging
{
    /// <summary>
    /// Wraps an <see cref="ILogWriter"/> and forwards only lines whose <c>[Level]</c> tag is
    /// included in the allowed <see cref="LogLevel"/> mask. Used by the web GUI to keep stdout /
    /// journald quiet (Warning+ by default) while the in-memory GUI log still receives all levels
    /// enabled in the configuration.
    /// </summary>
    public class FilteringLogWriter : ILogWriter, IDisposable
    {
        private readonly ILogWriter _inner;
        private volatile int _allowedLevels;

        public LogLevel AllowedLevels
        {
            get => (LogLevel)_allowedLevels;
            set => _allowedLevels = (int)value;
        }

        public FilteringLogWriter(ILogWriter inner, LogLevel allowedLevels)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _allowedLevels = (int)allowedLevels;
        }

        public void Write(string message)
        {
            var allowed = (LogLevel)_allowedLevels;
            if (allowed == LogLevel.None)
                return;

            if (allowed != LogLevel.All && TryParseLevel(message, out var level) && (allowed & level) == 0)
                return;

            _inner.Write(message);
        }

        public void Dispose()
        {
            if (_inner is IDisposable disposable)
                disposable.Dispose();
        }

        /// <summary>
        /// Extracts the <see cref="LogLevel"/> from the first bracketed token of a formatted log
        /// line (e.g. <c>2026-05-31 10:00:00 [Information] ...</c>).
        /// </summary>
        public static bool TryParseLevel(string message, out LogLevel level)
        {
            level = LogLevel.None;
            if (string.IsNullOrEmpty(message))
                return false;

            var open = message.IndexOf('[');
            var close = open >= 0 ? message.IndexOf(']', open + 1) : -1;
            if (close <= open + 1)
                return false;

            var token = message.Substring(open + 1, close - open - 1);
            if (!char.IsLetter(token[0]))
                return false;

            if (!Enum.TryParse(token, ignoreCase: false, out LogLevel parsed))
                return false;

            if (parsed == LogLevel.None || parsed == LogLevel.All || !Enum.IsDefined(typeof(LogLevel), parsed))
                return false;

            level = parsed;
            return true;
        }
    }
}
