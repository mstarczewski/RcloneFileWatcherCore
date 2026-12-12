using RcloneFileWatcherCore.Enums;
using System;

namespace RcloneFileWatcherCore.Config
{
    /// <summary>
    /// Parses the pipe/comma/semicolon/space separated LogLevel string from the config
    /// (e.g. "Information|Error") into the <see cref="LogLevel"/> flags enum. Shared by the
    /// config loader and the runtime reload path so both interpret the value identically.
    /// </summary>
    public static class LogLevelParser
    {
        public static LogLevel Parse(string configLogLevel)
        {
            if (string.IsNullOrWhiteSpace(configLogLevel))
            {
                return LogLevel.All;
            }

            LogLevel result = LogLevel.None;
            var parts = configLogLevel.Split(new[] { ',', ';', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var part in parts)
            {
                if (Enum.TryParse(part.Trim(), ignoreCase: true, out LogLevel level))
                {
                    result |= level;
                }
            }

            return result == LogLevel.None ? LogLevel.All : result;
        }

        /// <summary>
        /// Parses the optional console / stdout log-level filter (<see cref="DTO.ConfigDTO.ConsoleLogLevel"/>):
        /// empty = <see cref="LogLevel.All"/> (no extra restriction beyond <see cref="DTO.ConfigDTO.LogLevel"/>),
        /// <c>"None"</c> = <see cref="LogLevel.None"/> (silence stdout), otherwise the selected levels
        /// plus <see cref="LogLevel.Always"/>.
        /// </summary>
        public static LogLevel ParseConsoleFilter(string consoleLogLevel)
        {
            if (string.IsNullOrWhiteSpace(consoleLogLevel))
                return LogLevel.All;

            if (string.Equals(consoleLogLevel.Trim(), "None", StringComparison.OrdinalIgnoreCase))
                return LogLevel.None;

            return Parse(consoleLogLevel) | LogLevel.Always;
        }
    }
}
