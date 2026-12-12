using Microsoft.VisualStudio.TestTools.UnitTesting;
using RcloneFileWatcherCore.Config;
using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RcloneFileWatcherCore.Tests.Infrastructure
{
    [TestClass]
    public class FilteringLogWriterTests
    {
        private sealed class CapturingWriter : ILogWriter
        {
            public List<string> Lines { get; } = new List<string>();
            public void Write(string message) => Lines.Add(message);
        }

        [TestMethod]
        public void AllowsOnlyConfiguredLevels_AndDropsInformation()
        {
            var inner = new CapturingWriter();
            var filtered = new FilteringLogWriter(
                inner,
                LogLevel.Warning | LogLevel.Error | LogLevel.Critical | LogLevel.Always);

            filtered.Write("2026-12-12 10:00:00 [Trace] t");
            filtered.Write("2026-12-12 10:00:00 [Debug] d");
            filtered.Write("2026-12-12 10:00:00 [Information] info");
            filtered.Write("2026-12-12 10:00:00 [Warning] warn");
            filtered.Write("2026-12-12 10:00:00 [Error] err");
            filtered.Write("2026-12-12 10:00:00 [Critical] crit");
            filtered.Write("2026-12-12 10:00:00 [Always] v1.0");

            Assert.AreEqual(4, inner.Lines.Count);
            Assert.IsTrue(inner.Lines[0].Contains("[Warning]"));
            Assert.IsTrue(inner.Lines[1].Contains("[Error]"));
            Assert.IsTrue(inner.Lines[2].Contains("[Critical]"));
            Assert.IsTrue(inner.Lines[3].Contains("[Always]"));
        }

        [TestMethod]
        public void NoneLevel_SuppressesEverything()
        {
            var inner = new CapturingWriter();
            var filtered = new FilteringLogWriter(inner, LogLevel.None);

            filtered.Write("2026-12-12 10:00:00 [Error] boom");
            filtered.Write("2026-12-12 10:00:00 [Always] v1.0");
            filtered.Write("unformatted line");

            Assert.AreEqual(0, inner.Lines.Count);
        }

        [TestMethod]
        public void UnrecognizedLines_PassThrough_WhenNotNone()
        {
            var inner = new CapturingWriter();
            var filtered = new FilteringLogWriter(inner, LogLevel.Error);

            filtered.Write("plain text");
            filtered.Write("2026-12-12 10:00:00 [123] numeric tag is not a LogLevel");
            filtered.Write("2026-12-12 10:00:00 [Information, Error] combined flags are not a single level");

            Assert.AreEqual(3, inner.Lines.Count);
        }

        [TestMethod]
        public void ParseConsoleFilter_HandlesEmptyNoneAndLevels()
        {
            Assert.AreEqual(LogLevel.All, LogLevelParser.ParseConsoleFilter(null));
            Assert.AreEqual(LogLevel.All, LogLevelParser.ParseConsoleFilter(""));
            Assert.AreEqual(LogLevel.None, LogLevelParser.ParseConsoleFilter("None"));
            Assert.AreEqual(LogLevel.None, LogLevelParser.ParseConsoleFilter(" none "));
            Assert.AreEqual(
                LogLevel.Warning | LogLevel.Error | LogLevel.Always,
                LogLevelParser.ParseConsoleFilter("Warning|Error"));
        }

        [TestMethod]
        public void ConfigServiceSave_UpdatesConsoleFilterLive_WhileKeepingGuiLogFull()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "rfw-console-filter-" + Path.GetRandomFileName());
            Directory.CreateDirectory(tempDir);
            try
            {
                var configPath = Path.Combine(tempDir, "config.cfg");
                var console = new CapturingWriter();
                var broadcast = new BroadcastLogWriter();
                var consoleFilter = new FilteringLogWriter(console, LogLevel.All);
                var logger = new Logger(new CompositeLogWriter(consoleFilter, broadcast))
                {
                    EnabledLevels = LogLevel.Information | LogLevel.Warning | LogLevel.Error
                };

                var initial = new ConfigDTO { LogLevel = "Information|Warning|Error" };
                var configService = new ConfigService(initial, configPath, logger, consoleFilter);

                // Initially (empty ConsoleLogLevel): Information reaches both console and GUI.
                logger.Info("before-filter");
                Assert.IsTrue(console.Lines.Any(l => l.Contains("before-filter")));
                Assert.IsTrue(broadcast.GetRecent().Any(l => l.Contains("before-filter")));

                // Restrict console/journald to Warning|Error live via ConfigService.Save.
                configService.Save(new ConfigDTO
                {
                    LogLevel = "Information|Warning|Error",
                    ConsoleLogLevel = "Warning|Error"
                });

                console.Lines.Clear();
                logger.Info("after-filter-info");
                logger.Warn("after-filter-warn");

                // GUI still sees Information, console only sees Warning.
                Assert.IsTrue(broadcast.GetRecent().Any(l => l.Contains("after-filter-info")));
                Assert.IsFalse(console.Lines.Any(l => l.Contains("after-filter-info")));
                Assert.IsTrue(console.Lines.Any(l => l.Contains("after-filter-warn")));

                // Silence console completely ("None") while GUI log still receives everything.
                configService.Save(new ConfigDTO
                {
                    LogLevel = "Information|Warning|Error",
                    ConsoleLogLevel = "None"
                });

                console.Lines.Clear();
                logger.Error("after-none-error");
                Assert.IsTrue(broadcast.GetRecent().Any(l => l.Contains("after-none-error")));
                Assert.AreEqual(0, console.Lines.Count);
            }
            finally
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
