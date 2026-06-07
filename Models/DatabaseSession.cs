using System;
using System.Data.SQLite;
using System.IO;

namespace DatabaseManager.Models
{
    public class DatabaseSession : IDisposable
    {
        public SQLiteConnection Connection { get; private set; }
        public string FilePath { get; private set; }
        public string FileName => Path.GetFileName(FilePath);
        public bool IsConnected => Connection != null && Connection.State == System.Data.ConnectionState.Open;

        public DatabaseSession(string path)
        {
            FilePath = path;
            string connStr = $"Data Source={path};Version=3;Read Only=False;";
            Connection = new SQLiteConnection(connStr);
            Connection.Open();
        }

        public void Close()
        {
            try
            {
                if (Connection != null)
                {
                    if (Connection.State == System.Data.ConnectionState.Open)
                        Connection.Close();
                    Connection.Dispose();
                }
            }
            catch { }
            Connection = null;
        }

        public void Dispose()
        {
            Close();
        }
    }
}