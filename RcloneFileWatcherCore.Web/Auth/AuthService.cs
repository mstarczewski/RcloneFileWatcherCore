using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using ILogger = RcloneFileWatcherCore.Infrastructure.Logging.Interfaces.ILogger;
using LogLevel = RcloneFileWatcherCore.Enums.LogLevel;

namespace RcloneFileWatcherCore.Web.Auth
{
    /// <summary>
    /// GUI access control. The on/off flag and the salted PBKDF2 password hash live in a small
    /// JSON file (gui-auth.json) so the password is never stored in plain text and the toggle
    /// survives restarts. With no file, access is open by default until a password is set in
    /// the Security page. A file that exists but cannot be read locks access rather than opening it.
    /// </summary>
    public class AuthService : IAuthService
    {
        private const int Iterations = 100_000;
        private const int SaltSize = 16;
        private const int HashSize = 32;

        private readonly string _filePath;
        private readonly ILogger _logger;
        private readonly object _lock = new object();
        private State _state;

        public AuthService(string filePath, ILogger logger = null)
        {
            _filePath = filePath;
            _logger = logger;
            _state = Load();
        }

        public bool Enabled
        {
            get { lock (_lock) return _state.Enabled; }
        }

        public bool HasPassword
        {
            get { lock (_lock) return !string.IsNullOrEmpty(_state.PasswordHash); }
        }

        public bool Verify(string password)
        {
            if (string.IsNullOrEmpty(password))
                return false;

            // Snapshot the hash under the lock so a concurrent SetPassword can't be observed mid-update.
            string hash;
            lock (_lock)
                hash = _state.PasswordHash;

            return !string.IsNullOrEmpty(hash) && VerifyHash(password, hash);
        }

        /// <summary>Hashes and stores a new password. Throws if the file cannot be written; the
        /// previous password then stays in effect.</summary>
        public void SetPassword(string password)
        {
            lock (_lock)
                Apply(new State { Enabled = _state.Enabled, PasswordHash = Hash(password) });
        }

        /// <summary>Turns the password requirement on or off. Throws if the file cannot be
        /// written; the previous setting then stays in effect.</summary>
        public void SetEnabled(bool enabled)
        {
            lock (_lock)
                Apply(new State { Enabled = enabled, PasswordHash = _state.PasswordHash });
        }

        private State Load()
        {
            // No file at all is the documented default: open access until a password is set.
            if (!File.Exists(_filePath))
                return new State();

            try
            {
                var state = JsonSerializer.Deserialize<State>(File.ReadAllText(_filePath));
                if (state != null)
                    return state;
                throw new InvalidDataException("The file holds no settings.");
            }
            catch (Exception ex)
            {
                // The file is there but unreadable, so we cannot tell whether a password was
                // required. Treating that as "no password" would open a protected GUI; lock it
                // instead and say how to recover.
                _logger?.Log(LogLevel.Critical,
                    $"GUI access settings in {_filePath} could not be read. Access is locked until the file is repaired or deleted (deleting it re-opens the GUI without a password).", ex);
                return new State { Enabled = true };
            }
        }

        // Persist first and only then switch the in-memory state, so the running app and the file
        // never disagree: a failed write is reported to the caller instead of silently leaving a
        // password that is gone after the next restart. Written via a temp file + rename so a crash
        // mid-write cannot leave a truncated file behind.
        private void Apply(State next)
        {
            var json = JsonSerializer.Serialize(next, new JsonSerializerOptions { WriteIndented = true });
            var tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
            _state = next;
        }

        private static string Hash(string password)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
            return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
        }

        private static bool VerifyHash(string password, string stored)
        {
            try
            {
                var parts = stored.Split('.');
                if (parts.Length != 3)
                    return false;
                var iterations = int.Parse(parts[0]);
                var salt = Convert.FromBase64String(parts[1]);
                var expected = Convert.FromBase64String(parts[2]);
                var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
                return CryptographicOperations.FixedTimeEquals(actual, expected);
            }
            catch
            {
                return false;
            }
        }

        private sealed class State
        {
            public bool Enabled { get; set; }
            public string PasswordHash { get; set; }
        }
    }
}
