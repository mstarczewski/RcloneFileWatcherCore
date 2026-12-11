using Microsoft.VisualStudio.TestTools.UnitTesting;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Logic.Rclone;
using System.Collections.Generic;
using System.Linq;

namespace RcloneFileWatcherCore.Tests.Logic
{
    // The fixtures are real rclone 1.76 output, captured while directories were deleted during a
    // sync - what Syncthing does to a Rust "target/" folder while cargo builds.
    [TestClass]
    public class RcloneOutputTrackerTests
    {
        private const string DirGone1 = "2026/12/11 20:39:55 ERROR : target/release/build/crate101: error reading source directory: directory not found";
        private const string DirGone2 = "2026/12/11 20:39:55 ERROR : target/release/build/crate102: error reading source directory: directory not found";
        private const string NotDeleting = "2026/12/11 20:39:55 ERROR : Local file system at dst: not deleting files as there were IO errors";
        private const string Attempt1Of3Failed = "2026/12/11 20:39:55 ERROR : Attempt 1/3 failed with 826 errors and: march failed with 825 error(s): first error: directory not found";
        private const string Attempt2Of3Succeeded = "2026/12/11 20:39:55 ERROR : Attempt 2/3 succeeded";

        private static List<RcloneOutputTracker.Entry> Feed(RcloneOutputTracker tracker, params string[] lines)
            => lines.SelectMany(tracker.Classify).ToList();

        private static List<RcloneOutputTracker.Entry> Errors(IEnumerable<RcloneOutputTracker.Entry> entries)
            => entries.Where(e => e.Level == LogLevel.Error).ToList();

        [TestMethod]
        public void ErrorsRcloneRecoversFromByRetrying_AreNotReportedAsErrors()
        {
            var tracker = new RcloneOutputTracker();

            var logged = Feed(tracker, DirGone1, DirGone2, NotDeleting, Attempt1Of3Failed, Attempt2Of3Succeeded);

            Assert.AreEqual(0, Errors(logged).Count, "Nothing rclone recovered from may reach the kept errors or the e-mail.");
            Assert.AreEqual(LogLevel.Warning, logged[0].Level, "The error itself is still logged, as a warning.");
            Assert.AreEqual(LogLevel.Information, logged.Last().Level, "rclone logs its own success at ERROR level.");
            Assert.IsNull(tracker.Finish(exitCode: 0, exitCodeIsRclones: true));
        }

        [TestMethod]
        public void WhenRcloneGivesUp_TheLastAttemptsErrorsAreReportedAsOneError()
        {
            var tracker = new RcloneOutputTracker();
            var lastAttemptError = "2026/12/11 20:42:37 ERROR : locked: Failed to copy: failed to open source object: open s2/locked: permission denied";

            var logged = Feed(tracker,
                DirGone1, "2026/12/11 20:42:37 ERROR : Attempt 1/2 failed with 1 errors and: directory not found",
                lastAttemptError, "2026/12/11 20:42:37 ERROR : Attempt 2/2 failed with 1 errors and: failed to open source object: open s2/locked: permission denied");

            var errors = Errors(logged);
            Assert.AreEqual(1, errors.Count, "One error per run that failed, not one per line.");
            StringAssert.Contains(errors[0].Message, "gave up");
            StringAssert.Contains(errors[0].Message, lastAttemptError);
            Assert.IsFalse(errors[0].Message.Contains("crate101"), "An error only the first attempt hit was recovered and is not repeated.");
            Assert.IsNull(tracker.Finish(exitCode: 1, exitCodeIsRclones: true), "Already reported when rclone gave up.");
        }

        [TestMethod]
        public void WithoutRetries_TheOnlyAttemptsFailureIsReported()
        {
            var tracker = new RcloneOutputTracker();

            var logged = Feed(tracker, DirGone1, DirGone2,
                "2026/12/11 20:42:47 ERROR : Attempt 1/1 failed with 2 errors and: directory not found");

            var errors = Errors(logged);
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains(errors[0].Message, DirGone1);
            StringAssert.Contains(errors[0].Message, DirGone2);
        }

        [TestMethod]
        public void ErrorsRcloneCannotRetry_AreReported()
        {
            var tracker = new RcloneOutputTracker();

            var logged = Feed(tracker, DirGone1, "2026/12/11 20:00:00 ERROR : Can't retry any of the errors - not attempting retries");

            Assert.AreEqual(1, Errors(logged).Count);
            StringAssert.Contains(Errors(logged)[0].Message, DirGone1);
        }

        [TestMethod]
        public void CriticalLine_IsAnErrorAtOnce()
        {
            var tracker = new RcloneOutputTracker();
            var critical = "2026/12/11 20:42:37 CRITICAL: Failed to create file system for \"nosuchremote:x\": didn't find section in config file (\"nosuchremote\")";

            var logged = Feed(tracker, critical);

            Assert.AreEqual(1, logged.Count);
            Assert.AreEqual(LogLevel.Error, logged[0].Level);
            Assert.AreEqual(critical, logged[0].Message);
        }

        [TestMethod]
        public void OtherLevels_KeepTheirMeaning()
        {
            var tracker = new RcloneOutputTracker();

            var logged = Feed(tracker,
                "2026/12/11 20:00:00 WARNING: something odd",
                "2026/12/11 20:00:00 NOTICE: Failed to sync: directory not found",
                "2026/12/11 20:00:00 INFO  : Notes.md: Copied (new)",
                "2026/12/11 20:00:00 DEBUG : rclone: Version \"v1.76.1\" starting",
                "Transferred:   	          32 B / 32 B, 100%, 0 B/s, ETA -");

            CollectionAssert.AreEqual(
                new[] { LogLevel.Warning, LogLevel.Information, LogLevel.Information, LogLevel.Debug, LogLevel.Information },
                logged.Select(e => e.Level).ToArray());
        }

        [TestMethod]
        public void ErrorsWithoutAVerdict_DependOnWhoseExitCodeItIs()
        {
            // rclone ran by the app and exited 0: rclone itself counts the run as a success.
            var managed = new RcloneOutputTracker();
            Feed(managed, DirGone1);
            Assert.IsNull(managed.Finish(exitCode: 0, exitCodeIsRclones: true));

            // rclone ran by the app and failed (e.g. stopped): report.
            var stopped = new RcloneOutputTracker();
            Feed(stopped, DirGone1);
            var stoppedError = stopped.Finish(exitCode: 137, exitCodeIsRclones: true);
            Assert.IsNotNull(stoppedError);
            Assert.AreEqual(LogLevel.Error, stoppedError.Value.Level);
            StringAssert.Contains(stoppedError.Value.Message, DirGone1);

            // A script's exit code may belong to another command: report even when it is 0.
            var script = new RcloneOutputTracker();
            Feed(script, DirGone1);
            Assert.IsNotNull(script.Finish(exitCode: 0, exitCodeIsRclones: false));
        }

        [TestMethod]
        public void ScriptRunningRcloneTwice_ReportsTheRunThatFailed_EvenIfTheNextOneRecovers()
        {
            var tracker = new RcloneOutputTracker();

            var logged = Feed(tracker,
                // first rclone: gives up
                DirGone1, "2026/12/11 20:00:00 ERROR : Attempt 1/1 failed with 1 errors and: directory not found",
                // second rclone: recovers
                DirGone2, Attempt1Of3Failed, Attempt2Of3Succeeded);

            var errors = Errors(logged);
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains(errors[0].Message, DirGone1);
            Assert.IsNull(tracker.Finish(exitCode: 0, exitCodeIsRclones: false));
        }

        [TestMethod]
        public void VerdictTextInsideAFilePath_IsNotTakenForRclonesVerdict()
        {
            var tracker = new RcloneOutputTracker();
            var realError = "2026/12/11 20:00:00 ERROR : Notes/Attempt 2/3 succeeded.txt: Failed to copy: permission denied";

            var logged = Feed(tracker,
                realError,
                "2026/12/11 20:00:00 ERROR : Attempt 2/3 succeeded.txt: Failed to copy: permission denied",
                "2026/12/11 20:00:00 ERROR : Attempt 1/3 failed with 2 errors.log: Failed to copy: permission denied",
                "2026/12/11 20:00:00 ERROR : x/y - not attempting retries.md: Failed to copy: permission denied",
                "2026/12/11 20:00:00 ERROR : Attempt 1/1 failed with 4 errors and: permission denied");

            // The file errors stay pending; only rclone's own verdict ends the attempt.
            var error = Errors(logged).Single();
            StringAssert.Contains(error.Message, realError);
            StringAssert.Contains(error.Message, "4 errors");
        }

        [TestMethod]
        public void UnparsableAttemptNumber_DoesNotThrow_AndCountsAsGivingUp()
        {
            var tracker = new RcloneOutputTracker();

            var logged = Feed(tracker, DirGone1, "2026/12/11 20:00:00 ERROR : Attempt 99999999999/3 failed with 1 errors");

            StringAssert.Contains(Errors(logged).Single().Message, DirGone1);
        }

        [TestMethod]
        public void ErrorsBeforeAStopOnRequest_AreAWarning()
        {
            var tracker = new RcloneOutputTracker();
            Feed(tracker, DirGone1);

            var leftover = tracker.Finish(exitCode: 137, exitCodeIsRclones: true, stoppedOnRequest: true);

            Assert.IsNotNull(leftover);
            Assert.AreEqual(LogLevel.Warning, leftover.Value.Level);
            StringAssert.Contains(leftover.Value.Message, "stopped on request");
        }

        [TestMethod]
        public void GiveUpWithoutRetrying_DoesNotClaimRetries()
        {
            var tracker = new RcloneOutputTracker();

            var logged = Feed(tracker, DirGone1, "2026/12/11 20:00:00 ERROR : Fatal error received - not attempting retries");

            var error = Errors(logged).Single();
            StringAssert.Contains(error.Message, "gave up (Fatal error received - not attempting retries)");
            Assert.IsFalse(error.Message.Contains("after its own retries"));
        }

        [TestMethod]
        public void ReportedError_QuotesABoundedSample()
        {
            var tracker = new RcloneOutputTracker();
            var lines = Enumerable.Range(1, 3000)
                .Select(i => $"2026/12/11 20:39:55 ERROR : target/release/build/crate{i}: error reading source directory: directory not found")
                .Append("2026/12/11 20:39:55 ERROR : Attempt 3/3 failed with 3000 errors and: directory not found")
                .ToArray();

            var error = Errors(Feed(tracker, lines)).Single();

            var quoted = error.Message.Split('\n').Count(l => l.Contains("error reading source directory"));
            Assert.AreEqual(RcloneOutputTracker.SampleSize, quoted);
            StringAssert.Contains(error.Message, "3000 errors");
            StringAssert.Contains(error.Message, $"and {3000 - RcloneOutputTracker.SampleSize} more");
        }
    }
}
