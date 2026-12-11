using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Rclone;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RcloneFileWatcherCore.Logic.Services
{
    public class RcloneRunService : IBatchExecutionService
    {
        private readonly ILogger _logger;
        // Tracks rclone/script processes currently running so the GUI can abort them.
        private readonly ConcurrentDictionary<int, Process> _running = new ConcurrentDictionary<int, Process>();

        public RcloneRunService(ILogger logger)
        {
            _logger = logger;
        }

        /// <summary>True while at least one rclone/script process is running.</summary>
        public bool AnyRunning => !_running.IsEmpty;

        private int _cancelGeneration;

        /// <inheritdoc />
        public int CancelGeneration => Volatile.Read(ref _cancelGeneration);

        /// <summary>Hard-stops every running rclone/script process (and its children).</summary>
        public void CancelRunning()
        {
            // Bump first, so a job that is between two rclone invocations sees the request too.
            Interlocked.Increment(ref _cancelGeneration);

            foreach (var process in _running.Values)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        _logger.Log(LogLevel.Information, $"Stopping rclone process (PID {process.Id})");
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Log(LogLevel.Error, "Error stopping rclone process", ex);
                }
            }
        }

        public bool ExecuteBatch(string batchPath)
        {
            if (string.IsNullOrWhiteSpace(batchPath))
            {
                _logger.Log(LogLevel.Error, "Rclone batch file is empty or null.");
                return false;
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = batchPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using (var process = new Process { StartInfo = startInfo })
            {
                // Capture the script's output (the rclone it runs) so it shows in the GUI log too,
                // matching managed mode - previously script-mode output was lost.
                var output = new RcloneOutputTracker();
                process.OutputDataReceived += (s, e) => { if (e.Data != null) LogRcloneLine(output, e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null) LogRcloneLine(output, e.Data); };

                _logger.Log(LogLevel.Information, $"Starting Rclone with batch file: {batchPath}");
                var cancelGeneration = CancelGeneration;
                process.Start();
                _running[process.Id] = process;
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                try
                {
                    process.WaitForExit();
                    // The script's exit code may come from another command, so it doesn't vouch
                    // for errors rclone left without a verdict.
                    LogFinish(output.Finish(process.ExitCode, exitCodeIsRclones: false,
                        stoppedOnRequest: CancelGeneration != cancelGeneration));
                    _logger.Log(LogLevel.Information, $"Rclone process exited with code: {process.ExitCode}");
                    return process.ExitCode == 0;
                }
                finally
                {
                    _running.TryRemove(process.Id, out _);
                }
            }
        }

        public bool ExecuteCommand(RcloneCommandDTO command, string includeFromPath, IReadOnlyList<string> includeFromStdin = null)
        {
            if (command == null)
            {
                _logger.Log(LogLevel.Error, "Rclone command is null.");
                return false;
            }

            var exe = string.IsNullOrWhiteSpace(command.RclonePath) ? "rclone" : command.RclonePath.Trim();
            // Expand {datetime}/{year}/... once per run so --suffix/--backup-dir/--log-file get a
            // consistent timestamp across all arguments of this invocation.
            var now = DateTime.Now;
            var arguments = RclonePlaceholders.Expand(
                RcloneCommandBuilder.BuildArguments(command, includeFromPath), now);

            // rclone sends its output to --log-file when set (so nothing reaches stdout/stderr);
            // otherwise it logs to stderr. To surface rclone's messages in our log/GUI either way,
            // we capture stdout/stderr AND, when a --log-file is configured, tail that file live.
            var logFilePath = ExtractFlagValue(arguments, "--log-file");
            var tailLogFile = !string.IsNullOrWhiteSpace(logFilePath) && logFilePath != "-";

            // rclone appends to an existing --log-file. Remember where this run's output starts so
            // the tail doesn't replay earlier runs (a fixed file name would otherwise re-log every
            // old line - and re-raise every old error - on each sync).
            long logStartOffset = 0;
            if (tailLogFile)
            {
                try
                {
                    var existing = new FileInfo(logFilePath);
                    if (existing.Exists)
                        logStartOffset = existing.Length;
                }
                catch { /* unreadable now - the tail reports it if it still is */ }
            }

            // rclone reads and writes UTF-8. Without explicit encodings .NET uses the console/ANSI
            // code page on Windows, which corrupts non-ASCII file names in the stdin filter list
            // (so they never match) and in the captured output.
            var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            var startInfo = new ProcessStartInfo
            {
                FileName = RclonePlaceholders.Expand(exe, now),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = includeFromStdin != null,
                StandardOutputEncoding = utf8,
                StandardErrorEncoding = utf8,
                CreateNoWindow = true
            };
            if (includeFromStdin != null)
                startInfo.StandardInputEncoding = utf8;
            foreach (var arg in arguments)
                startInfo.ArgumentList.Add(arg);

            int pid = -1;
            try
            {
                using var process = new Process { StartInfo = startInfo };
                var output = new RcloneOutputTracker();
                process.OutputDataReceived += (s, e) => { if (e.Data != null) LogRcloneLine(output, e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null) LogRcloneLine(output, e.Data); };

                var commandLine = string.Join(" ", new[] { startInfo.FileName }
                    .Concat(arguments)
                    .Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
                _logger.Log(LogLevel.Information, $"Starting rclone: {commandLine}");
                var cancelGeneration = CancelGeneration;
                process.Start();
                pid = process.Id;
                _running[pid] = process;
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                // Pipe the changed-files list to rclone's stdin (--include-from -) on a separate
                // task: a very large list can fill the stdin pipe buffer, so writing it off the
                // calling thread (while stdout/stderr drain asynchronously) avoids any back-pressure
                // stall. Closing the stream signals EOF so rclone proceeds.
                Task stdinTask = null;
                if (includeFromStdin != null)
                {
                    stdinTask = Task.Run(() =>
                    {
                        using var stdin = process.StandardInput;
                        foreach (var line in includeFromStdin)
                            stdin.WriteLine(line);
                    });
                }

                Task tailTask = null;
                CancellationTokenSource tailCts = null;
                if (tailLogFile)
                {
                    tailCts = new CancellationTokenSource();
                    var token = tailCts.Token;
                    tailTask = Task.Run(() => TailLogFile(logFilePath, logStartOffset, output, token));
                }

                process.WaitForExit();
                try { stdinTask?.Wait(2000); } catch { /* best effort */ }

                if (tailCts != null)
                {
                    // Let the tail drain the last lines rclone flushed, then stop it. After the
                    // cancel it reads to the end of the file and returns; wait for that (bounded),
                    // because the tracker's verdict below must see every line.
                    Thread.Sleep(300);
                    tailCts.Cancel();
                    try { tailTask?.Wait(TimeSpan.FromSeconds(30)); } catch { /* best effort */ }
                    tailCts.Dispose();
                }

                LogFinish(output.Finish(process.ExitCode, exitCodeIsRclones: true,
                    stoppedOnRequest: CancelGeneration != cancelGeneration));
                _logger.Log(LogLevel.Information, $"Rclone process exited with code: {process.ExitCode}");
                return process.ExitCode == 0;
            }
            catch (Exception ex)
            {
                _logger.Log(LogLevel.Error, $"Failed to run rclone ({exe})", ex);
                return false;
            }
            finally
            {
                if (pid >= 0)
                    _running.TryRemove(pid, out _);
            }
        }

        private void TailLogFile(string path, long startOffset, RcloneOutputTracker output, CancellationToken ct)
        {
            try
            {
                // Wait for rclone to create the file (a per-run {datetime} name doesn't exist yet),
                // then read from where this run started writing until the process exits.
                var waited = 0;
                while (!File.Exists(path) && !ct.IsCancellationRequested && waited < 5000)
                {
                    Thread.Sleep(200);
                    waited += 200;
                }
                if (!File.Exists(path))
                    return;

                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                // Skip what earlier runs wrote. A file shorter than the remembered offset was
                // rotated or truncated in between, so it is read from the beginning.
                if (startOffset > 0 && stream.Length >= startOffset)
                    stream.Seek(startOffset, SeekOrigin.Begin);
                using var reader = new StreamReader(stream);

                while (true)
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        LogRcloneLine(output, line);

                    if (ct.IsCancellationRequested)
                    {
                        while ((line = reader.ReadLine()) != null)
                            LogRcloneLine(output, line);
                        break;
                    }
                    Thread.Sleep(300);
                }
            }
            catch (Exception ex)
            {
                _logger.Log(LogLevel.Error, $"Error reading rclone log file {path}", ex);
            }
        }

        // Logs a line of rclone output at the level the tracker gives it: rclone's ERROR lines
        // become warnings while rclone may still recover from them, and an error is logged only
        // when rclone gives up (see RcloneOutputTracker).
        private void LogRcloneLine(RcloneOutputTracker output, string line)
        {
            foreach (var entry in output.Classify(line))
                _logger.Log(entry.Level, $"[rclone] {entry.Message}");
        }

        private void LogFinish(RcloneOutputTracker.Entry? leftover)
        {
            if (leftover is RcloneOutputTracker.Entry entry)
                _logger.Log(entry.Level, $"[rclone] {entry.Message}");
        }

        private static string ExtractFlagValue(IReadOnlyList<string> args, string flag)
        {
            for (var i = 0; i < args.Count - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.Ordinal))
                    return args[i + 1];
            }
            return null;
        }
    }
}
