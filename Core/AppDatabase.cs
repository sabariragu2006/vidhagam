using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;

namespace DatabaseManager.Core
{
    public static class AppDatabase
    {
        private static readonly List<DbSession> _sessions = new List<DbSession>();
        private static readonly object _lock = new object();

        public static event Action<DbSession> SessionAdded;
        public static event Action<DbSession> SessionRemoved;
        public static event Action SessionsChanged;

        public static IReadOnlyList<DbSession> OpenSessions
        {
            get { lock (_lock) return _sessions.ToList().AsReadOnly(); }
        }

        public static DbSession OpenDatabase(string filePath)
        {
            lock (_lock)
            {
                var existing = _sessions.FirstOrDefault(s => s.FilePath == filePath);
                if (existing != null) return existing;

                try
                {
                    var session = new DbSession(filePath);
                    _sessions.Add(session);
                    SessionAdded?.Invoke(session);
                    SessionsChanged?.Invoke();
                    return session;
                }
                catch { return null; }
            }
        }

        public static DbSession CreateDatabase(string filePath)
        {
            try
            {
                SQLiteConnection.CreateFile(filePath);
                return OpenDatabase(filePath);
            }
            catch { return null; }
        }

        public static void CloseDatabase(string filePath)
        {
            lock (_lock)
            {
                var session = _sessions.FirstOrDefault(s => s.FilePath == filePath);
                if (session != null)
                {
                    session.Close();
                    _sessions.Remove(session);
                    SessionRemoved?.Invoke(session);
                    SessionsChanged?.Invoke();
                }
            }
        }

        public static void SaveState(string filePath)
        {
            try
            {
                lock (_lock)
                {
                    var paths = _sessions
                        .Where(s => File.Exists(s.FilePath))
                        .Select(s => s.FilePath)
                        .Distinct();
                    File.WriteAllLines(filePath, paths);
                }
            }
            catch { }
        }
        // Core/AppDatabase.cs - ensure this method exists:
        public static void CloseAll()
        {
            lock (_lock)
            {
                foreach (var session in _sessions.ToList())
                {
                    session.Close();
                    SessionRemoved?.Invoke(session);
                }
                _sessions.Clear();
                SessionsChanged?.Invoke();
            }
        }

        public static void RestoreState(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return;
                var paths = File.ReadAllLines(filePath)
                    .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
                    .Distinct();
                foreach (var path in paths) OpenDatabase(path);
            }
            catch { }
        }
    }
}