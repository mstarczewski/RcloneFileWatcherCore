using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RcloneFileWatcherCore.Tests.Services
{
    // Runs a stand-in for rclone that prints real rclone output to stderr, to check what the app
    // logs end to end. Uses a shell script, so it runs on Linux and macOS only.
    [TestClass]
    public class RcloneRunServiceTests
    {
        private string _dir;

        [TestInitialize]
        public void Setup() => _dir = Directory.CreateTempSubdirectory().FullName;

        // Checked in each test, not in TestInitialize: an Assert.Inconclusive thrown from the
        // initializer may be reported as a failure, and the release workflow tests on Windows too.
        private static void RequireShell()
        {
            if (OperatingSystem.IsWindows())
                Assert.Inconclusive("The stand-in for rclone is a shell script.");
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (_dir != null)
                Directory.Delete(_dir, recursive: true);
        }

        private string FakeRclone(int exitCode, params string[] stderrLines)
        {
            var path = Path.Combine(_dir, "rclone");
            var script = "#!/bin/sh\ncat >&2 <<'RCLONE_OUTPUT'\n" + string.Join("\n", stderrLines) + "\nRCLONE_OUTPUT\nexit " + exitCode + "\n";
            File.WriteAllText(path, script);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return path;
        }

        private static (RcloneRunService runner, List<(LogLevel Level, string Message)> log) Build()
        {
            var log = new List<(LogLevel, string)>();
            var logger = new Mock<ILogger>();
            logger.Setup(x => x.Log(It.IsAny<LogLevel>(), It.IsAny<string>(), It.IsAny<Exception>()))
                  .Callback<LogLevel, string, Exception>((level, message, _) => { lock (log) log.Add((level, message)); });
            return (new RcloneRunService(logger.Object), log);
        }

        private static RcloneCommandDTO Command(string rclone) => new RcloneCommandDTO
        {
            RclonePath = rclone,
            Command = "sync",
            Source = "/srv/src",
            Destination = "remote:dst",
            IncludeFrom = false
        };

        [TestMethod]
        public void SyncThatRcloneRecoversFromByRetrying_LogsNoError()
        {
            RequireShell();
            var rclone = FakeRclone(0,
                "2026/12/11 20:16:26 ERROR : Repos/Rust/RustCommander/target/patches/debug/build/zune-inflate: error reading source directory: directory not found",
                "2026/12/11 20:16:27 ERROR : Repos/Rust/RustCommander/target/release/build/parking: error reading source directory: directory not found",
                "2026/12/11 20:16:27 ERROR : Local file system at /srv/src: not deleting files as there were IO errors",
                "2026/12/11 20:16:27 ERROR : Attempt 1/3 failed with 2 errors and: march failed with 2 error(s): first error: directory not found",
                "2026/12/11 20:16:28 ERROR : Attempt 2/3 succeeded");
            var (runner, log) = Build();

            var succeeded = runner.ExecuteCommand(Command(rclone), includeFromPath: null);

            Assert.IsTrue(succeeded);
            Assert.AreEqual(0, log.Count(e => e.Level == LogLevel.Error),
                "Unexpected errors:\n" + string.Join("\n", log.Where(e => e.Level == LogLevel.Error).Select(e => e.Message)));
            Assert.IsTrue(log.Any(e => e.Level == LogLevel.Warning && e.Message.Contains("zune-inflate")), "The rclone line is still in the log, as a warning.");
        }

        [TestMethod]
        public void SyncRcloneGivesUpOn_LogsOneErrorWithTheDetails()
        {
            RequireShell();
            var rclone = FakeRclone(3,
                "2026/12/11 20:39:12 ERROR : Local file system at /srv/src: error reading source root directory: directory not found",
                "2026/12/11 20:39:12 ERROR : Attempt 1/2 failed with 1 errors and: directory not found",
                "2026/12/11 20:39:12 ERROR : Local file system at /srv/src: error reading source root directory: directory not found",
                "2026/12/11 20:39:12 ERROR : Attempt 2/2 failed with 1 errors and: directory not found",
                "2026/12/11 20:39:12 NOTICE: Failed to sync: directory not found");
            var (runner, log) = Build();

            var succeeded = runner.ExecuteCommand(Command(rclone), includeFromPath: null);

            Assert.IsFalse(succeeded);
            var errors = log.Where(e => e.Level == LogLevel.Error).ToList();
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains(errors[0].Message, "gave up");
            StringAssert.Contains(errors[0].Message, "error reading source root directory");
        }
    }
}
