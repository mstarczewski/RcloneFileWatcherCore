using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using System;

namespace RcloneFileWatcherCore.Config
{
    public class ConfigService : IConfigService
    {
        private readonly ILogger _logger;
        private readonly FilteringLogWriter _consoleFilter;
        private readonly object _lock = new object();
        private ConfigDTO _current;

        public ConfigService(ConfigDTO initial, string filePath, ILogger logger, FilteringLogWriter consoleFilter = null)
        {
            _current = ConfigNormalizer.Normalize(initial ?? new ConfigDTO());
            FilePath = filePath;
            _logger = logger;
            _consoleFilter = consoleFilter;
        }

        public ConfigDTO Current
        {
            get { lock (_lock) { return _current; } }
        }

        public string FilePath { get; }

        public event Action<ConfigDTO> Changed;

        public void Save(ConfigDTO config)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            ConfigNormalizer.Normalize(config);
            ConfigWriter.Save(FilePath, config);

            lock (_lock)
            {
                _current = config;
            }

            // Log levels (including the optional console/journald filter) apply live; the log
            // writer itself (file vs console) stays as set at startup, so changing LogPath still
            // needs a restart.
            _logger.EnabledLevels = LogLevelParser.Parse(config.LogLevel);
            if (_consoleFilter != null)
                _consoleFilter.AllowedLevels = LogLevelParser.ParseConsoleFilter(config.ConsoleLogLevel);
            _logger.Log(LogLevel.Information, $"Configuration saved to {FilePath}");

            Changed?.Invoke(config);
        }
    }
}
