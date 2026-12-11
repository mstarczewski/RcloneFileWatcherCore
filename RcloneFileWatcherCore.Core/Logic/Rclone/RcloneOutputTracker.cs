using RcloneFileWatcherCore.Enums;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RcloneFileWatcherCore.Logic.Rclone
{
    /// <summary>
    /// Decides how serious each line of rclone's output is, for one rclone run - or one script,
    /// which may run rclone several times.
    ///
    /// rclone retries a failed sync on its own (--retries, 3 by default) and logs the errors of
    /// every attempt at ERROR level - also when the next attempt succeeds. That is the usual
    /// outcome when the source keeps changing while rclone walks it: a directory listed a moment
    /// ago is gone ("error reading source directory: directory not found"), rclone retries and
    /// the retry passes. Even the success is logged at ERROR level ("Attempt 2/3 succeeded").
    /// Counting those lines as the app's errors fills the kept-errors panel and the error e-mail
    /// with problems that no longer exist.
    ///
    /// So an ERROR line is logged as a warning when it appears and kept with the attempt in
    /// progress. When a retry succeeds, the kept lines are dropped. When rclone gives up - its last
    /// attempt failed, or it could not retry at all - they are reported as one error that lists
    /// them. CRITICAL lines mean rclone stops at once, so they are errors straight away.
    /// </summary>
    public sealed class RcloneOutputTracker
    {
        /// <summary>How many of the kept lines the reported error quotes.</summary>
        public const int SampleSize = 20;

        private static readonly Regex Level = new Regex(
            @"\b(ERROR|CRITICAL|FATAL|WARNING|NOTICE|INFO|DEBUG)\b\s*:", RegexOptions.Compiled);

        // rclone's verdict on each attempt of its own retry loop: "Attempt 2/3 succeeded" and
        // "Attempt 1/3 failed with 2 errors" (optionally "and: <last error>"). rclone logs these
        // without an object, so they are the whole message; matching their full shape keeps a
        // file path that happens to contain such text ("ERROR : Attempt 2/3 succeeded.txt:
        // Failed to copy...") from passing for one.
        private static readonly Regex Attempt = new Regex(
            @"^Attempt (\d+)/(\d+) (?:(succeeded)$|failed with \d+ errors(?: and: |$))", RegexOptions.Compiled);

        // "Fatal error received - not attempting retries" and "Can't retry any of the errors -
        // not attempting retries": rclone ends after this attempt. The whole message, so an
        // "object: text" line never matches.
        private static readonly Regex NoMoreAttempts = new Regex(
            @"^[^:]+ - not attempting retries$", RegexOptions.Compiled);

        private readonly object _lock = new object();
        private readonly List<string> _sample = new List<string>();
        private int _count;

        /// <summary>A line to log: the level to log it at and the text (without the [rclone] tag).</summary>
        public readonly struct Entry
        {
            public Entry(LogLevel level, string message)
            {
                Level = level;
                Message = message;
            }

            public LogLevel Level { get; }
            public string Message { get; }
        }

        /// <summary>
        /// Classifies one line of rclone output. Returns the line with the level to log it at and,
        /// when this line is rclone giving up, a second entry: the error that reports it.
        /// </summary>
        public IReadOnlyList<Entry> Classify(string line)
        {
            line ??= string.Empty;
            var level = Level.Match(line);
            switch (level.Success ? level.Groups[1].Value : null)
            {
                case "CRITICAL":
                case "FATAL":
                    // rclone stops right after this - there is no retry to wait for.
                    return new[] { new Entry(LogLevel.Error, line) };
                case "ERROR":
                    return ClassifyError(line);
                case "WARNING":
                    return new[] { new Entry(LogLevel.Warning, line) };
                case "DEBUG":
                    return new[] { new Entry(LogLevel.Debug, line) };
                default:
                    // NOTICE / INFO and lines without a level (e.g. transfer stats).
                    return new[] { new Entry(LogLevel.Information, line) };
            }
        }

        private IReadOnlyList<Entry> ClassifyError(string line)
        {
            lock (_lock)
            {
                var message = Message(line);
                var attempt = Attempt.Match(message);
                if (attempt.Success)
                {
                    if (attempt.Groups[3].Success)
                    {
                        // Everything the failed attempts reported has been dealt with.
                        Reset();
                        return new[] { new Entry(LogLevel.Information, line) };
                    }

                    // TryParse: this runs in the process output callback, where an exception
                    // would take the whole app down. A number that does not parse counts as the
                    // last attempt, so the errors are reported rather than dropped.
                    var intermediate =
                        int.TryParse(attempt.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                        && int.TryParse(attempt.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var of)
                        && number < of;
                    if (intermediate)
                    {
                        // rclone runs the whole sync again, so an error that persists shows up again
                        // in the next attempt; that attempt decides.
                        Reset();
                        return new[] { new Entry(LogLevel.Warning, line) };
                    }

                    return GiveUp(line);
                }

                if (NoMoreAttempts.IsMatch(message))
                    return GiveUp(line);

                Keep(line);
                return new[] { new Entry(LogLevel.Warning, line) };
            }
        }

        /// <summary>
        /// Call once the process has ended. Returns what to report for lines rclone never gave a
        /// verdict on, or null. <paramref name="exitCodeIsRclones"/> is true when the app ran
        /// rclone itself: exit code 0 then means rclone treated those lines as harmless. A script's
        /// exit code may belong to another command, so leftover lines are reported regardless.
        /// <paramref name="stoppedOnRequest"/>: the user stopped the run, so the leftovers are a
        /// warning - an interrupted run is not a failure worth an alert.
        /// </summary>
        public Entry? Finish(int exitCode, bool exitCodeIsRclones, bool stoppedOnRequest = false)
        {
            lock (_lock)
            {
                if (_count == 0)
                    return null;

                if (exitCodeIsRclones && exitCode == 0)
                {
                    Reset();
                    return null;
                }

                if (stoppedOnRequest)
                {
                    var stopped = Summarize($"rclone was stopped on request; before that it reported {Plural(_count)}:");
                    Reset();
                    return new Entry(LogLevel.Warning, stopped);
                }

                var who = exitCodeIsRclones ? "rclone" : "The rclone script";
                var summary = Summarize($"{who} ended (exit code {exitCode}) without recovering from {Plural(_count)}:");
                Reset();
                return new Entry(LogLevel.Error, summary);
            }
        }

        private IReadOnlyList<Entry> GiveUp(string line)
        {
            var summary = _count == 0
                ? $"rclone gave up: {Message(line)}"
                : Summarize($"rclone gave up ({Message(line)}). The failed attempt reported {Plural(_count)}:");
            Reset();
            return new[] { new Entry(LogLevel.Warning, line), new Entry(LogLevel.Error, summary) };
        }

        private string Summarize(string headline)
        {
            var text = new StringBuilder(headline);
            foreach (var kept in _sample)
                text.Append('\n').Append("    ").Append(kept);
            if (_count > _sample.Count)
                text.Append('\n').Append($"    ... and {_count - _sample.Count} more (logged above as warnings)");
            return text.ToString();
        }

        private void Keep(string line)
        {
            _count++;
            if (_sample.Count < SampleSize)
                _sample.Add(line);
        }

        private void Reset()
        {
            _count = 0;
            _sample.Clear();
        }

        // The part after rclone's "ERROR : " prefix, for the headline.
        private static string Message(string line)
        {
            var level = Level.Match(line);
            return level.Success ? line.Substring(level.Index + level.Length).Trim() : line.Trim();
        }

        private static string Plural(int count) => count == 1 ? "1 error" : $"{count} errors";
    }
}
