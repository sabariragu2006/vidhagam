using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;

namespace DatabaseManager.Core
{
    public class DbSession
    {
        public string FilePath { get; }
        public string FileName => Path.GetFileName(FilePath);
        public SQLiteConnection Connection { get; private set; }
        public bool IsConnected => Connection?.State == System.Data.ConnectionState.Open;
        public int TableCount { get; private set; }
        public long FileSize { get; private set; }
        public string FileSizeDisplay => FormatBytes(FileSize);
        public List<TableInfo> Tables { get; } = new List<TableInfo>();

        public DbSession(string filePath)
        {
            FilePath = filePath;
            Reload();
        }

        public void Reload()
        {
            try
            {
                var fi = new FileInfo(FilePath);
                FileSize = fi.Exists ? fi.Length : 0;
                Tables.Clear();

                if (!IsConnected)
                {
                    Connection = new SQLiteConnection($"Data Source={FilePath};Version=3;");
                    Connection.Open();
                }

                var tableNames = new List<string>();
                using (var cmd = new SQLiteCommand(
                    "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;",
                    Connection))
                using (var rdr = cmd.ExecuteReader())
                    while (rdr.Read()) tableNames.Add(rdr.GetString(0));

                TableCount = tableNames.Count;

                foreach (var tblName in tableNames)
                {
                    var info = new TableInfo { Name = tblName };
                    var cols = new List<string>();

                    using (var cmd = new SQLiteCommand($"PRAGMA table_info(\"{tblName}\");", Connection))
                    using (var rdr = cmd.ExecuteReader())
                        while (rdr.Read()) cols.Add(rdr["name"].ToString());

                    info.ColumnCount = cols.Count;
                    info.ColumnSummary = cols.Count > 0
                        ? string.Join(", ", cols.Count > 3 ? cols.GetRange(0, 3) : cols)
                          + (cols.Count > 3 ? "..." : "")
                        : "No columns";

                    try
                    {
                        using (var cmd = new SQLiteCommand($"SELECT COUNT(*) FROM \"{tblName}\";", Connection))
                            info.RowCount = Convert.ToInt64(cmd.ExecuteScalar());
                    }
                    catch { info.RowCount = -1; }

                    int idxCount = 0;
                    using (var cmd = new SQLiteCommand($"PRAGMA index_list(\"{tblName}\");", Connection))
                    using (var rdr = cmd.ExecuteReader())
                        while (rdr.Read()) idxCount++;
                    info.IndexCount = idxCount;

                    Tables.Add(info);
                }
            }
            catch { TableCount = 0; FileSize = 0; }
        }

        public void Close()
        {
            try { Connection?.Close(); Connection?.Dispose(); }
            catch { }
            Connection = null;
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#") + " KB";
            return (bytes / (1024.0 * 1024)).ToString("0.##") + " MB";
        }
    }

    public class TableInfo
    {
        public string Name { get; set; }
        public int ColumnCount { get; set; }
        public string ColumnSummary { get; set; }
        public long RowCount { get; set; }
        public int IndexCount { get; set; }
    }
}