// ============================================================
//  DatabaseExplorer.xaml.cs
//  Target Framework: .NET Framework 4.7.2 / C# 7.3
//
//  SSS inline AI prompt feature:
//    - Lines starting with "sss" are coloured like comments (#6A9955)
//    - Pressing Enter on an "sss" line sends the prompt + table SQL to AI
//    - AI returns only the SQL code which replaces the sss line inline
// ============================================================

using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using DatabaseManager.Models;
using Microsoft.Win32;

namespace DatabaseManager.Pages
{
    public partial class DatabaseExplorer : UserControl
    {
        // ────────────────────────────────────────────────────────
        //  GEMINI CONFIG
        // ────────────────────────────────────────────────────────
        private static readonly string ApiKey = File.ReadAllText("apikey.txt").Trim();
        private const string ApiUrl = "https://openrouter.ai/api/v1/chat/completions";
        private const string Model = "deepseek/deepseek-r1";

        private static readonly HttpClient _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        // ────────────────────────────────────────────────────────
        //  SESSIONS
        // ────────────────────────────────────────────────────────
        public List<DatabaseSession> _openSessions = new List<DatabaseSession>();
        private DatabaseSession _activeSession;
        public string _selectedTable;

        private static readonly string LastDbPathsFile = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "open_databases.txt");

        private DataTable _activeDataTable;
        private SQLiteDataAdapter _activeAdapter;

        public event Action<string> SessionOpened;
        public event Action<string> SessionClosed;
        public string CurrentDbPath => _activeSession?.FilePath; // Replace _activeSession with your actual field name
        // Pages/DatabaseExplorer.xaml.cs - ADD THIS PROPERTY to the class:

        /// <summary>
        /// Gets the file path of the currently active database, or null if none.
        /// </summary>
        private Dictionary<DatabaseSession, TreeViewItem> _sessionNodes =
            new Dictionary<DatabaseSession, TreeViewItem>();

        // ────────────────────────────────────────────────────────
        //  SSS INLINE AI STATE
        // ────────────────────────────────────────────────────────

        // Tracks whether we are currently waiting for AI to respond
        private bool _aiInProgress = false;

        // ────────────────────────────────────────────────────────
        //  CONSTRUCTOR
        // ────────────────────────────────────────────────────────

        public DatabaseExplorer()
        {
            InitializeComponent();

            // Wire up the TextChanged handler for SSS line colouring
            TxtQueryInput.TextChanged += TxtQueryInput_TextChanged_SssColour;

            Loaded += (s, e) => AutoLoadLastDatabases();
            Unloaded += DatabaseExplorer_Unloaded;
        }

        private void DatabaseExplorer_Unloaded(object sender, RoutedEventArgs e)
        {
            SaveOpenDatabases();
        }

        // ════════════════════════════════════════════════════════
        //  SSS INLINE AI — TEXT CHANGED (colouring)
        //
        //  Plain TextBox does not support per-character colouring.
        //  We simulate it by changing the entire TextBox Foreground
        //  whenever the caret is on a line that starts with "sss".
        //  The neutral colour is restored when the caret leaves that line.
        // ════════════════════════════════════════════════════════

        private void TxtQueryInput_TextChanged_SssColour(object sender,
            TextChangedEventArgs e)
        {
            if (_aiInProgress) return;
            UpdateSssLineColour();
        }

        /// <summary>
        /// If the current line starts with "sss" (case-insensitive)
        /// the TextBox foreground shifts to the comment green.
        /// Otherwise it resets to the normal editor colour.
        /// </summary>
        private void UpdateSssLineColour()
        {
            string currentLine = GetCurrentLine();
            bool isSss = currentLine.TrimStart()
                .StartsWith("sss", StringComparison.OrdinalIgnoreCase);

            TxtQueryInput.Foreground = isSss
                ? new SolidColorBrush(Color.FromRgb(0x6A, 0x99, 0x55))  // VS green
                : new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD4)); // normal
        }

        // ════════════════════════════════════════════════════════
        //  SSS INLINE AI — KEY DOWN (Enter detection)
        // ════════════════════════════════════════════════════════


        // ════════════════════════════════════════════════════════
        //  SSS HANDLER — builds prompt, calls Gemini, replaces line
        // ════════════════════════════════════════════════════════

        private async Task HandleSssPromptAsync(string sssLine)
        {
            if (_aiInProgress) return;

            // Extract the user's intent (everything after "sss")
            string userIntent = sssLine.Substring(3).Trim();

            // Build the table schema context
            string schemaContext = string.Empty;
            if (!string.IsNullOrEmpty(_selectedTable) && _activeSession != null)
            {
                schemaContext = GetTableSqlSchema(_selectedTable);
            }

            // Build a strict code-only prompt
            string prompt = BuildSssPrompt(userIntent, schemaContext);

            // Show a waiting indicator in the status bar
            TxtQueryStatus.Text = "AI is generating SQL...";
            TxtQueryStatus.Foreground =
                new SolidColorBrush(Color.FromRgb(0x00, 0x7A, 0xCC));

            _aiInProgress = true;
            SetEditorEnabled(false);

            try
            {
                string aiCode = await CallGeminiCodeOnlyAsync(prompt);

                // Clean any accidental markdown fences
                aiCode = StripMarkdownFences(aiCode).Trim();

                // Replace the entire SSS line with the AI code
                ReplaceCurrentLineWith(aiCode);

                TxtQueryStatus.Text = "AI code inserted.";
                TxtQueryStatus.Foreground =
                    new SolidColorBrush(Color.FromRgb(0x4E, 0xC9, 0x4E));
            }
            catch (Exception ex)
            {
                TxtQueryStatus.Text = "AI error: " + ex.Message;
                TxtQueryStatus.Foreground = Brushes.Red;
            }
            finally
            {
                _aiInProgress = false;
                SetEditorEnabled(true);

                // Reset colour after replacement
                TxtQueryInput.Foreground =
                    new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD4));

                TxtQueryInput.Focus();
            }
        }

        // ════════════════════════════════════════════════════════
        //  GEMINI CODE-ONLY CALL
        // ════════════════════════════════════════════════════════

        private async Task<string> CallGeminiCodeOnlyAsync(string prompt)
        {
            string requestBody =
                "{" +
                "\"model\":" + GeminiJsonString(Model) + "," +
                "\"messages\":[{\"role\":\"user\",\"content\":" + GeminiJsonString(prompt) + "}]," +
                "\"temperature\":0.1," +
                "\"max_tokens\":512" +
                "}";

            var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl);
            request.Headers.Add("Authorization", "Bearer " + ApiKey);
            request.Headers.Add("HTTP-Referer", "https://sqlitepilot.local");
            request.Headers.Add("X-Title", "SQLitePilot");
            request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await _http.SendAsync(request);
            string body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception(
                    "OpenRouter error " + (int)response.StatusCode +
                    ": " + ExtractOpenRouterError(body));

            return ExtractOpenRouterReply(body);
        }
        // ════════════════════════════════════════════════════════
        //  PROMPT BUILDER
        // ════════════════════════════════════════════════════════

        private static string BuildSssPrompt(string userIntent, string schemaContext)
        {
            var sb = new StringBuilder();

            sb.AppendLine("You are a SQLite SQL code generator.");
            sb.AppendLine("RULES:");
            sb.AppendLine("1. Output ONLY valid SQLite SQL code.");
            sb.AppendLine("2. Do NOT output any explanation, comments, " +
                          "markdown, backticks, or prose.");
            sb.AppendLine("3. Do NOT include ```sql or ``` fences.");
            sb.AppendLine("4. The output must be executable SQLite SQL only.");
            sb.AppendLine();

            if (!string.IsNullOrEmpty(schemaContext))
            {
                sb.AppendLine("Table schema:");
                sb.AppendLine(schemaContext);
                sb.AppendLine();
            }

            if (!string.IsNullOrEmpty(userIntent))
            {
                sb.AppendLine("Task: " + userIntent);
            }
            else
            {
                sb.AppendLine("Task: Write a useful SQLite query for the " +
                              "table schema above.");
            }

            return sb.ToString();
        }
        private string ExtractOpenRouterReply(string json)
        {
            const string messageMarker = "\"message\":";
            int msgIdx = json.IndexOf(messageMarker, StringComparison.Ordinal);
            if (msgIdx < 0) return string.Empty;

            const string contentMarker = "\"content\":";
            int conIdx = json.IndexOf(contentMarker, msgIdx, StringComparison.Ordinal);
            if (conIdx < 0) return string.Empty;

            int start = json.IndexOf('"', conIdx + contentMarker.Length);
            if (start < 0) return string.Empty;
            start++;

            var sb = new StringBuilder();
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '\\' && i + 1 < json.Length)
                {
                    char next = json[++i];
                    switch (next)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 < json.Length)
                            {
                                string hex = json.Substring(i + 1, 4);
                                if (int.TryParse(hex,
                                    System.Globalization.NumberStyles.HexNumber,
                                    null, out int code))
                                {
                                    sb.Append((char)code);
                                    i += 4;
                                }
                            }
                            break;
                        default: sb.Append(next); break;
                    }
                }
                else if (c == '"') break;
                else sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private string ExtractOpenRouterError(string json)
        {
            const string errorBlock = "\"error\":";
            const string msgMarker = "\"message\":";

            int errIdx = json.IndexOf(errorBlock, StringComparison.Ordinal);
            int searchFrom = errIdx >= 0 ? errIdx : 0;
            int msgIdx = json.IndexOf(msgMarker, searchFrom, StringComparison.Ordinal);
            if (msgIdx < 0) return json;

            int start = json.IndexOf('"', msgIdx + msgMarker.Length);
            if (start < 0) return json;
            start++;

            int end = json.IndexOf('"', start);
            return end < 0 ? json : json.Substring(start, end - start);
        }
        // ════════════════════════════════════════════════════════
        //  HELPER — get CREATE TABLE sql for the selected table
        // ════════════════════════════════════════════════════════

        private string GetTableSqlSchema(string tableName)
        {
            if (_activeSession == null) return string.Empty;
            try
            {
                using (var cmd = _activeSession.Connection.CreateCommand())
                {
                    cmd.CommandText =
                        "SELECT sql FROM sqlite_master " +
                        "WHERE type='table' AND name=@n;";
                    cmd.Parameters.AddWithValue("@n", tableName);
                    object result = cmd.ExecuteScalar();
                    return result?.ToString() ?? string.Empty;
                }
            }
            catch { return string.Empty; }
        }


        private static string StripMarkdownFences(string code)
        {
            if (string.IsNullOrEmpty(code)) return code;

            var lines = code.Split(new[] { "\r\n", "\n" },
                StringSplitOptions.None).ToList();

            // Remove leading ```sql or ``` fence
            if (lines.Count > 0 &&
                lines[0].TrimStart().StartsWith("```",
                    StringComparison.OrdinalIgnoreCase))
                lines.RemoveAt(0);

            // Remove trailing ``` fence
            if (lines.Count > 0 &&
                lines[lines.Count - 1].TrimStart().StartsWith("```",
                    StringComparison.OrdinalIgnoreCase))
                lines.RemoveAt(lines.Count - 1);

            return string.Join("\n", lines);
        }

        private void SetEditorEnabled(bool enabled)
        {
            TxtQueryInput.IsEnabled = enabled;
        }

        // ════════════════════════════════════════════════════════
        //  GEMINI JSON HELPERS
        // ════════════════════════════════════════════════════════

        private static string ExtractGeminiText(string json)
        {
            const string marker = "\"text\":";
            int idx = json.IndexOf(marker);
            if (idx < 0) return string.Empty;

            int start = json.IndexOf('"', idx + marker.Length);
            if (start < 0) return string.Empty;
            start++;

            var sb = new StringBuilder();
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '\\' && i + 1 < json.Length)
                {
                    char next = json[i + 1];
                    switch (next)
                    {
                        case '"': sb.Append('"'); i++; break;
                        case '\\': sb.Append('\\'); i++; break;
                        case 'n': sb.Append('\n'); i++; break;
                        case 'r': sb.Append('\r'); i++; break;
                        case 't': sb.Append('\t'); i++; break;
                        default: sb.Append(next); i++; break;
                    }
                }
                else if (c == '"') break;
                else sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static string ExtractGeminiError(string json)
        {
            const string marker = "\"message\":";
            int idx = json.IndexOf(marker);
            if (idx < 0) return json;
            int start = json.IndexOf('"', idx + marker.Length);
            if (start < 0) return json;
            start++;
            int end = json.IndexOf('"', start);
            return end < 0 ? json : json.Substring(start, end - start);
        }

        private static string GeminiJsonString(string value)
        {
            if (value == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("X4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        // ════════════════════════════════════════════════════════
        //  PERSISTENCE
        // ════════════════════════════════════════════════════════

        public void SaveOpenDatabases()
        {
            try
            {
                var paths = _openSessions
                    .Where(s => File.Exists(s.FilePath))
                    .Select(s => s.FilePath)
                    .Distinct()
                    .ToArray();
                File.WriteAllLines(LastDbPathsFile, paths);
            }
            catch { }
        }

        private void AutoLoadLastDatabases()
        {
            if (_openSessions.Count > 0) return;
            try
            {
                if (!File.Exists(LastDbPathsFile)) return;
                var paths = File.ReadAllLines(LastDbPathsFile)
                    .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
                    .Distinct().ToList();
                foreach (var path in paths) OpenSession(path);
                if (_openSessions.Count > 0)
                    SetActiveSession(_openSessions.Last());
            }
            catch { }
        }

        // ════════════════════════════════════════════════════════
        //  PUBLIC API
        // ════════════════════════════════════════════════════════

        public void OpenSessionByPath(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            var existing = _openSessions.FirstOrDefault(s => s.FilePath == path);
            if (existing != null) { SetActiveSession(existing); return; }
            OpenSession(path);
            SaveOpenDatabases();
        }

        // ════════════════════════════════════════════════════════
        //  SESSION OPEN / CLOSE
        // ════════════════════════════════════════════════════════

        private void OpenSession(string path)
        {
            try
            {
                var session = new DatabaseSession(path);
                _openSessions.Add(session);
                var rootNode = BuildSessionNode(session);
                _sessionNodes[session] = rootNode;
                DbTree.Items.Add(rootNode);
                SetActiveSession(session);
                SessionOpened?.Invoke(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error opening database: " + ex.Message,
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RemoveSession(DatabaseSession session)
        {
            string path = session.FilePath;
            if (_sessionNodes.TryGetValue(session, out var node))
            {
                DbTree.Items.Remove(node);
                _sessionNodes.Remove(session);
            }
            session.Close();
            _openSessions.Remove(session);
            SessionClosed?.Invoke(path);
            SaveOpenDatabases();

            if (_openSessions.Count > 0)
                SetActiveSession(_openSessions.Last());
            else
            {
                _activeSession = null;
                ClearUi();
            }
        }

        // ════════════════════════════════════════════════════════
        //  SESSION MANAGEMENT
        // ════════════════════════════════════════════════════════

        private void SetActiveSession(DatabaseSession session)
        {
            if (_activeSession == session) return;
            _activeSession = session;

            foreach (var kvp in _sessionNodes)
            {
                bool isActive = kvp.Key == session;
                kvp.Value.Foreground = isActive
                    ? Brushes.White
                    : new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA));
                kvp.Value.FontWeight = isActive
                    ? FontWeights.SemiBold : FontWeights.Normal;
            }

            if (_activeSession != null)
            {
                TxtStatusLeft.Text = "📂  " + _activeSession.FileName;
                TxtStatusRight.Text = "Connected";
                SaveOpenDatabases();
            }
            else ClearUi();
        }

        private void CloseAllDatabases()
        {
            foreach (var s in _openSessions) s.Close();
            _openSessions.Clear();
            _sessionNodes.Clear();
            _activeSession = null;
            DbTree.Items.Clear();
            ClearUi();
        }

        private void ClearUi()
        {
            DataGridMain.ItemsSource = null;
            DataGridColumns.ItemsSource = null;
            DataGridIndexes.ItemsSource = null;
            TxtTableSql.Text = string.Empty;
            TxtRowCount.Text = "0 rows";
            TxtStatusLeft.Text = "No database open";
            TxtStatusRight.Text = "Ready";
        }

        // ════════════════════════════════════════════════════════
        //  TOOLBAR HANDLERS
        // ════════════════════════════════════════════════════════

        public void ToolbarOpenDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Open SQLite Database",
                Filter =
                    "SQLite Files (*.db;*.sqlite;*.sqlite3)" +
                    "|*.db;*.sqlite;*.sqlite3|All Files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() != true) return;
            var existing = _openSessions.FirstOrDefault(
                s => s.FilePath == dlg.FileName);
            if (existing != null) { SetActiveSession(existing); return; }
            OpenSession(dlg.FileName);
            SaveOpenDatabases();
        }

        public void ToolbarNewDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Create New SQLite Database",
                Filter = "SQLite Files (*.db)|*.db",
                DefaultExt = ".db",
                OverwritePrompt = true
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                SQLiteConnection.CreateFile(dlg.FileName);
                OpenSession(dlg.FileName);
                TxtQueryInput.Text = "-- New Database Created\r\nCREATE TABLE ";
                SaveOpenDatabases();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error creating database: " + ex.Message,
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void ToolbarDisconnect_Click(object sender, RoutedEventArgs e)
        {
            if (_activeSession != null) RemoveSession(_activeSession);
        }

        public void ToolbarRefresh_Click(object sender, RoutedEventArgs e)
            => RebuildActiveTree();

        public void ToolbarExport_Click(object sender, RoutedEventArgs e)
            => DataExportCsv_Click(sender, e);

        // ════════════════════════════════════════════════════════
        //  BUILD TREE
        // ════════════════════════════════════════════════════════

        private TreeViewItem BuildSessionNode(DatabaseSession session)
        {
            Style itemStyle = TryFindResource("VsTreeViewItem") as Style;

            var rootNode = new TreeViewItem
            {
                Header = "🗄  " + session.FileName,
                Tag = session,
                IsExpanded = true,
                Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA))
            };
            if (itemStyle != null) rootNode.Style = itemStyle;

            rootNode.Selected += (s, e) =>
            {
                if (e.OriginalSource is TreeViewItem tvi && tvi == rootNode)
                    SetActiveSession(session);
            };

            AppendTableNodes(rootNode, session, itemStyle);
            return rootNode;
        }

        private void AppendTableNodes(TreeViewItem rootNode,
            DatabaseSession session, Style itemStyle)
        {
            if (!session.IsConnected) return;

            var tablesNode = new TreeViewItem
            {
                Header = "📁  Tables",
                IsExpanded = true
            };
            if (itemStyle != null) tablesNode.Style = itemStyle;

            using (var cmd = session.Connection.CreateCommand())
            {
                cmd.CommandText =
                    "SELECT name FROM sqlite_master " +
                    "WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;";

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        string tbl = reader.GetString(0);
                        var tblNode = new TreeViewItem
                        {
                            Header = "📋  " + tbl,
                            Tag = tbl
                        };
                        if (itemStyle != null) tblNode.Style = itemStyle;

                        using (var pragmaCmd = session.Connection.CreateCommand())
                        {
                            pragmaCmd.CommandText =
                                "PRAGMA table_info([" + tbl + "]);";
                            using (var pr = pragmaCmd.ExecuteReader())
                            {
                                while (pr.Read())
                                {
                                    string colName = pr["name"].ToString();
                                    string colType = pr["type"].ToString();
                                    bool isPk = Convert.ToInt32(pr["pk"]) > 0;

                                    var colNode = new TreeViewItem
                                    {
                                        Header = (isPk ? "🔑" : "▪") +
                                                 "  " + colName +
                                                 "  (" + colType + ")",
                                        Tag = tbl + "." + colName
                                    };
                                    if (itemStyle != null) colNode.Style = itemStyle;
                                    tblNode.Items.Add(colNode);
                                }
                            }
                        }
                        tablesNode.Items.Add(tblNode);
                    }
                }
            }
            rootNode.Items.Add(tablesNode);
        }

        public List<ColumnMeta> GetColumnInfo(string tableName)
        {
            var cols = new List<ColumnMeta>();
            if (_activeSession == null) return cols;

            using (var cmd = _activeSession.Connection.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info([" + tableName + "]);";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        cols.Add(new ColumnMeta
                        {
                            Name = reader["name"].ToString(),
                            Type = reader["type"].ToString(),
                            NotNull = Convert.ToInt32(reader["notnull"]) == 1
                                               ? "YES" : "NO",
                            DefaultValue = reader["dflt_value"]?.ToString(),
                            PrimaryKey = Convert.ToInt32(reader["pk"]) > 0
                                               ? "YES" : "NO",
                            IsPrimaryKey = Convert.ToInt32(reader["pk"]) > 0
                        });
                    }
                }
            }
            return cols;
        }

        private void RebuildActiveTree()
        {
            if (_activeSession == null) return;
            if (!_sessionNodes.TryGetValue(_activeSession, out var rootNode)) return;

            Style itemStyle = TryFindResource("VsTreeViewItem") as Style;
            rootNode.Items.Clear();
            AppendTableNodes(rootNode, _activeSession, itemStyle);
            ExpandAllChildNodes(rootNode);

            if (!string.IsNullOrEmpty(_selectedTable))
            {
                LoadTableData(_selectedTable);
                LoadColumnData(_selectedTable);
            }
        }

        // ════════════════════════════════════════════════════════
        //  TREE SELECTION
        // ════════════════════════════════════════════════════════

        private void DbTree_SelectedItemChanged(object sender,
            RoutedPropertyChangedEventArgs<object> e)
        {
            if (!(e.NewValue is TreeViewItem selectedNode))
            { ClearDataPanels(); return; }

            if (selectedNode.Tag is DatabaseSession clickedSession)
            {
                SetActiveSession(clickedSession);
                ClearDataPanels();
                return;
            }

            if (selectedNode.Tag == null) { ClearDataPanels(); return; }

            string tag = selectedNode.Tag.ToString();
            if (tag.Contains(".")) return;

            var ownerSession = FindOwnerSession(selectedNode);
            if (ownerSession != null && ownerSession != _activeSession)
                SetActiveSession(ownerSession);

            _selectedTable = tag;
            LoadTableData(_selectedTable);
            LoadColumnData(_selectedTable);
            LoadIndexData(_selectedTable);
            LoadTableSql(_selectedTable);
        }

        private void ClearDataPanels()
        {
            DataGridMain.ItemsSource = null;
            _activeDataTable = null;
            _activeAdapter = null;
            DataGridColumns.ItemsSource = null;
            DataGridIndexes.ItemsSource = null;
            TxtTableSql.Text = string.Empty;
            TxtRowCount.Text = "0 rows";
        }

        private DatabaseSession FindOwnerSession(TreeViewItem node)
        {
            foreach (var kvp in _sessionNodes)
                if (ContainsNode(kvp.Value, node)) return kvp.Key;
            return null;
        }

        private bool ContainsNode(TreeViewItem parent, TreeViewItem target)
        {
            if (parent == target) return true;
            foreach (object child in parent.Items)
                if (child is TreeViewItem tvi && ContainsNode(tvi, target))
                    return true;
            return false;
        }

        // ════════════════════════════════════════════════════════
        //  DATA LOADERS
        // ════════════════════════════════════════════════════════

        private void LoadTableData(string tableName)
        {
            if (_activeSession == null) return;
            try
            {
                _activeAdapter = new SQLiteDataAdapter(
                    "SELECT * FROM [" + tableName + "] LIMIT 100;",
                    _activeSession.Connection);

                var builder = new SQLiteCommandBuilder(_activeAdapter);
                _activeAdapter.UpdateCommand = builder.GetUpdateCommand();

                _activeDataTable = new DataTable();
                _activeAdapter.Fill(_activeDataTable);

                DataGridMain.ItemsSource = _activeDataTable.DefaultView;
                TxtRowCount.Text = _activeDataTable.Rows.Count + " rows (Preview)";
            }
            catch (Exception ex)
            {
                TxtQueryStatus.Text = "Error: " + ex.Message;
                TxtQueryStatus.Foreground = Brushes.Red;
            }
        }

        private bool _isSaving = false;

        private void DataGridMain_CellEditEnding(object sender,
            DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit) return;
            if (_activeAdapter == null || _activeDataTable == null || _isSaving) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _isSaving = true;
                try
                {
                    _activeAdapter.Update(_activeDataTable);
                    _activeDataTable.AcceptChanges();
                    TxtQueryStatus.Text = "Row updated.";
                    TxtQueryStatus.Foreground =
                        new SolidColorBrush(Color.FromRgb(78, 201, 78));
                }
                catch (Exception ex)
                {
                    TxtQueryStatus.Text = "Save error: " + ex.Message;
                    TxtQueryStatus.Foreground = Brushes.Red;
                    _activeDataTable.RejectChanges();
                    LoadTableData(_selectedTable);
                }
                finally { _isSaving = false; }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void LoadColumnData(string tableName)
        {
            if (_activeSession == null) return;
            var cols = new List<ColumnMeta>();
            using (var cmd = _activeSession.Connection.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info([" + tableName + "]);";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        cols.Add(new ColumnMeta
                        {
                            Name = reader["name"].ToString(),
                            Type = reader["type"].ToString(),
                            NotNull = Convert.ToInt32(reader["notnull"]) == 1
                                             ? "YES" : "NO",
                            PrimaryKey = Convert.ToInt32(reader["pk"]) > 0
                                             ? "YES" : "NO"
                        });
                    }
                }
            }
            DataGridColumns.ItemsSource = cols;
        }

        private void LoadIndexData(string tableName)
        {
            if (_activeSession == null) return;
            var indexes = new List<object>();
            using (var cmd = _activeSession.Connection.CreateCommand())
            {
                cmd.CommandText = "PRAGMA index_list([" + tableName + "]);";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        indexes.Add(new
                        {
                            IndexName = reader["name"].ToString(),
                            Columns = "Details",
                            IsUnique = Convert.ToInt32(reader["unique"]) == 1
                                            ? "Yes" : "No"
                        });
                    }
                }
            }
            DataGridIndexes.ItemsSource = indexes;
        }

        private void LoadTableSql(string tableName)
        {
            if (_activeSession == null) return;
            using (var cmd = _activeSession.Connection.CreateCommand())
            {
                cmd.CommandText =
                    "SELECT sql FROM sqlite_master WHERE name = @name;";
                cmd.Parameters.AddWithValue("@name", tableName);
                var result = cmd.ExecuteScalar();
                TxtTableSql.Text = result?.ToString() ?? "-- No SQL";
            }
        }

        // ════════════════════════════════════════════════════════
        //  SQL EXECUTION
        // ════════════════════════════════════════════════════════

        private void ExecuteQuery_Click(object sender, RoutedEventArgs e)
        {
            string sql = TxtQueryInput.Text.Trim();
            if (string.IsNullOrEmpty(sql))
            {
                TxtQueryStatus.Text = "Query is empty.";
                TxtQueryStatus.Foreground = Brushes.Orange;
                return;
            }
            ExecuteSqlQuery(sql);
        }

        private void ExecuteSqlQuery(string sql)
        {
            if (_activeSession == null)
            {
                TxtQueryStatus.Text = "No database connected.";
                TxtQueryStatus.Foreground = Brushes.Red;
                return;
            }

            try
            {
                using (var cmd = _activeSession.Connection.CreateCommand())
                {
                    cmd.CommandText = sql;
                    try
                    {
                        using (var reader = cmd.ExecuteReader())
                        {
                            var dt = new DataTable();
                            dt.Load(reader);
                            CenterTabs.SelectedIndex = 0;
                            DataGridMain.ItemsSource = dt.DefaultView;
                            TxtRowCount.Text = dt.Rows.Count + " rows returned";
                            TxtQueryStatus.Text = "Query executed successfully.";
                            TxtQueryStatus.Foreground =
                                new SolidColorBrush(Color.FromRgb(78, 201, 78));
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        int rowsAffected = cmd.ExecuteNonQuery();
                        string up = sql.ToUpper();
                        if (up.Contains("CREATE") || up.Contains("DROP") ||
                            up.Contains("ALTER"))
                            RebuildActiveTree();
                        TxtQueryStatus.Text =
                            "Command executed. Rows affected: " + rowsAffected;
                        TxtQueryStatus.Foreground =
                            new SolidColorBrush(Color.FromRgb(78, 201, 78));
                        DataGridMain.ItemsSource = null;
                        TxtRowCount.Text = "0 rows";
                    }
                }
            }
            catch (Exception ex)
            {
                TxtQueryStatus.Text = "Error: " + ex.Message;
                TxtQueryStatus.Foreground = Brushes.Red;
            }
        }

        // ════════════════════════════════════════════════════════
        //  DATA OPERATIONS
        // ════════════════════════════════════════════════════════

        private void DataAddRow_Click(object sender, RoutedEventArgs e)
        {
            if (_activeSession == null || string.IsNullOrEmpty(_selectedTable))
            {
                MessageBox.Show("Please select a table first.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var columns = GetColumnInfo(_selectedTable);
            if (columns.Count == 0)
            {
                MessageBox.Show("Could not retrieve column information.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var dialog = new AddRowDialog(_selectedTable, columns)
            { Owner = Window.GetWindow(this) };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    var colNames = new List<string>();
                    var paramNames = new List<string>();
                    var values = new List<object>();

                    foreach (var col in columns)
                    {
                        if (col.IsPrimaryKey &&
                            string.IsNullOrWhiteSpace(dialog.Values[col.Name]))
                            continue;

                        colNames.Add("[" + col.Name + "]");
                        paramNames.Add("@p" + (colNames.Count));
                        values.Add(
                            (object)dialog.Values[col.Name] ?? DBNull.Value);
                    }

                    if (colNames.Count == 0)
                    {
                        MessageBox.Show("No columns to insert.", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    string sql =
                        "INSERT INTO [" + _selectedTable + "] " +
                        "(" + string.Join(", ", colNames) + ") " +
                        "VALUES (" + string.Join(", ", paramNames) + ")";

                    using (var cmd = _activeSession.Connection.CreateCommand())
                    {
                        cmd.CommandText = sql;
                        for (int i = 0; i < values.Count; i++)
                            cmd.Parameters.AddWithValue("@p" + (i + 1), values[i]);
                        cmd.ExecuteNonQuery();
                    }

                    LoadTableData(_selectedTable);
                    MessageBox.Show("Row added successfully!", "Success",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Error adding row: " + ex.Message, "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void DataDeleteRow_Click(object sender, RoutedEventArgs e)
        {
            if (_activeSession == null || string.IsNullOrEmpty(_selectedTable))
            {
                MessageBox.Show("Please select a table first.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (DataGridMain.SelectedItems.Count == 0)
            {
                MessageBox.Show("Please select at least one row.", "Warning",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show(
                    "Delete " + DataGridMain.SelectedItems.Count + " selected row(s)?",
                    "Confirm Delete",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            try
            {
                int deleted = 0;
                foreach (var item in
                    DataGridMain.SelectedItems.Cast<DataRowView>().ToList())
                {
                    var pkColumn = GetColumnInfo(_selectedTable)
                        .FirstOrDefault(c => c.IsPrimaryKey);
                    string whereClause;
                    object pkValue;

                    if (pkColumn != null &&
                        item.Row.Table.Columns.Contains(pkColumn.Name))
                    {
                        whereClause = "[" + pkColumn.Name + "] = @pk";
                        pkValue = item[pkColumn.Name];
                    }
                    else
                    {
                        whereClause = "rowid = @pk";
                        if (item.Row.Table.Columns.Contains("rowid"))
                            pkValue = item["rowid"];
                        else continue;
                    }

                    using (var cmd = _activeSession.Connection.CreateCommand())
                    {
                        cmd.CommandText =
                            "DELETE FROM [" + _selectedTable + "] WHERE " +
                            whereClause;
                        cmd.Parameters.AddWithValue("@pk", pkValue);
                        cmd.ExecuteNonQuery();
                        deleted++;
                    }
                }

                LoadTableData(_selectedTable);
                MessageBox.Show(deleted + " row(s) deleted.", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error deleting rows: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DataExportCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_activeSession == null || string.IsNullOrEmpty(_selectedTable))
            {
                MessageBox.Show("Please select a table first.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dlg = new SaveFileDialog
            {
                Title = "Export Table to CSV",
                Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*",
                DefaultExt = ".csv",
                AddExtension = true,
                OverwritePrompt = true
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var dt = new DataTable();
                using (var cmd = _activeSession.Connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT * FROM [" + _selectedTable + "]";
                    using (var adapter = new SQLiteDataAdapter(cmd))
                    {
                        adapter.Fill(dt);
                        using (var writer = new StreamWriter(
                            dlg.FileName, false, Encoding.UTF8))
                        {
                            writer.WriteLine(string.Join(",",
                                dt.Columns.Cast<DataColumn>()
                                  .Select(c => EscapeCsv(c.ColumnName))));

                            foreach (DataRow row in dt.Rows)
                                writer.WriteLine(string.Join(",",
                                    row.ItemArray.Select(EscapeCsv)));
                        }
                    }
                }
                MessageBox.Show(
                    "Exported " + dt.Rows.Count + " rows to " + dlg.FileName,
                    "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error exporting CSV: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string EscapeCsv(object value)
        {
            if (value == null || value == DBNull.Value) return string.Empty;
            string text = value.ToString();
            if (text.Contains(",") || text.Contains("\"") ||
                text.Contains("\n") || text.Contains("\r"))
                text = "\"" + text.Replace("\"", "\"\"") + "\"";
            return text;
        }

        // ════════════════════════════════════════════════════════
        //  CONTEXT MENU
        // ════════════════════════════════════════════════════════

        private void CtxNewTable_Click(object sender, RoutedEventArgs e)
        {
            if (_activeSession == null)
            {
                MessageBox.Show("No database selected.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dialog = new DatabaseManager.Dialogs.NewTableDialog
            { Owner = Window.GetWindow(this) };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    using (var cmd = _activeSession.Connection.CreateCommand())
                    {
                        cmd.CommandText = dialog.GeneratedSql;
                        cmd.ExecuteNonQuery();
                    }
                    RebuildActiveTree();
                    MessageBox.Show("Table created!", "Success",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Error: " + ex.Message, "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
        // ════════════════════════════════════════════════════════
        //  SSS INLINE AI — KEY DOWN  (now wired to PreviewKeyDown)
        // ════════════════════════════════════════════════════════

        private async void TxtQueryInput_KeyDown(object sender, KeyEventArgs e)
        {
            // ── F5 / Ctrl+Enter → run SQL ──────────────────────
            if (e.Key == Key.F5 ||
               (e.Key == Key.Enter &&
                Keyboard.Modifiers == ModifierKeys.Control))
            {
                ExecuteQuery_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            // ── Plain Enter → check for SSS ────────────────────
            if (e.Key == Key.Enter &&
                Keyboard.Modifiers == ModifierKeys.None)
            {
                string line = GetCurrentLine().TrimStart();

                if (line.StartsWith("sss", StringComparison.OrdinalIgnoreCase))
                {
                    // CRITICAL: mark as handled BEFORE the await so WPF
                    // never inserts the newline character.
                    e.Handled = true;

                    // Capture the line bounds NOW, before any await suspends us.
                    // After await the caret and text may have changed.
                    int lineStart, lineEnd;
                    GetCurrentLineBounds(out lineStart, out lineEnd);

                    await HandleSssPromptAsync(line, lineStart, lineEnd);
                }
            }
        }

        // ════════════════════════════════════════════════════════
        //  SSS HANDLER — builds prompt, calls Gemini, replaces line
        // ════════════════════════════════════════════════════════

        private async Task HandleSssPromptAsync(string sssLine,
            int lineStart, int lineEnd)
        {
            if (_aiInProgress) return;

            // Extract the user's intent (everything after "sss")
            string userIntent = sssLine.Substring(3).Trim();

            // Build the table schema context
            string schemaContext = string.Empty;
            if (!string.IsNullOrEmpty(_selectedTable) && _activeSession != null)
                schemaContext = GetTableSqlSchema(_selectedTable);

            // Build a strict code-only prompt
            string prompt = BuildSssPrompt(userIntent, schemaContext);

            // Show a waiting indicator in the status bar
            TxtQueryStatus.Text = "⏳ AI is generating SQL...";
            TxtQueryStatus.Foreground =
                new SolidColorBrush(Color.FromRgb(0x00, 0x7A, 0xCC));

            _aiInProgress = true;
            SetEditorEnabled(false);

            try
            {
                string aiCode = await CallGeminiCodeOnlyAsync(prompt);

                // Clean any accidental markdown fences
                aiCode = StripMarkdownFences(aiCode).Trim();

                if (string.IsNullOrEmpty(aiCode))
                {
                    TxtQueryStatus.Text = "AI returned empty response.";
                    TxtQueryStatus.Foreground = Brushes.Orange;
                    return;
                }

                // Replace using the pre-captured bounds — caret is irrelevant now
                ReplaceLineBounds(lineStart, lineEnd, aiCode);

                TxtQueryStatus.Text = "✔ AI code inserted.";
                TxtQueryStatus.Foreground =
                    new SolidColorBrush(Color.FromRgb(0x4E, 0xC9, 0x4E));
            }
            catch (Exception ex)
            {
                TxtQueryStatus.Text = "AI error: " + ex.Message;
                TxtQueryStatus.Foreground = Brushes.Red;
            }
            finally
            {
                _aiInProgress = false;
                SetEditorEnabled(true);

                // Reset colour after replacement
                TxtQueryInput.Foreground =
                    new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD4));

                TxtQueryInput.Focus();
            }
        }

        // ════════════════════════════════════════════════════════
        //  HELPER — capture line bounds at the current caret position
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Returns the start and end character indices of the line
        /// the caret currently sits on, WITHOUT moving the caret.
        /// Must be called synchronously before any await.
        /// </summary>
        private void GetCurrentLineBounds(out int lineStart, out int lineEnd)
        {
            int caretIdx = TxtQueryInput.CaretIndex;
            string text = TxtQueryInput.Text;

            if (string.IsNullOrEmpty(text))
            {
                lineStart = 0;
                lineEnd = 0;
                return;
            }

            // Start of line — search backward for \n
            int ls = caretIdx > 0
                ? text.LastIndexOf('\n', caretIdx - 1)
                : -1;
            lineStart = ls < 0 ? 0 : ls + 1;

            // End of line — search forward for \n
            int le = text.IndexOf('\n', caretIdx);
            lineEnd = le < 0 ? text.Length : le;
        }

        /// <summary>Returns the full text of the line where the caret sits.</summary>
        private string GetCurrentLine()
        {
            GetCurrentLineBounds(out int lineStart, out int lineEnd);
            string text = TxtQueryInput.Text;
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Substring(lineStart, lineEnd - lineStart);
        }

        /// <summary>
        /// Replaces characters from <paramref name="lineStart"/> to
        /// <paramref name="lineEnd"/> (exclusive of any trailing \n) with
        /// <paramref name="replacement"/> and moves the caret to the end of
        /// the inserted text.
        /// </summary>
        private void ReplaceLineBounds(int lineStart, int lineEnd, string replacement)
        {
            string text = TxtQueryInput.Text;

            // Guard against stale indices if the text was somehow modified
            if (lineStart < 0) lineStart = 0;
            if (lineEnd > text.Length) lineEnd = text.Length;
            if (lineStart > lineEnd) lineStart = lineEnd;

            TxtQueryInput.Text =
                text.Substring(0, lineStart) +
                replacement +
                text.Substring(lineEnd);

            TxtQueryInput.CaretIndex = lineStart + replacement.Length;
        }

        /// <summary>
        /// Kept for backward compatibility with other callers.
        /// Uses the current caret position — only call synchronously.
        /// </summary>
        private void ReplaceCurrentLineWith(string replacement)
        {
            GetCurrentLineBounds(out int lineStart, out int lineEnd);
            ReplaceLineBounds(lineStart, lineEnd, replacement);
        }

        // ════════════════════════════════════════════════════════
        //  EXPAND / COLLAPSE
        // ════════════════════════════════════════════════════════

        private void ExpandAll_Click(object sender, RoutedEventArgs e)
            => ExpandAllNodes(DbTree);

        private void CollapseAll_Click(object sender, RoutedEventArgs e)
            => CollapseAllNodes(DbTree);

        private void ExpandAllNodes(TreeView tree)
        {
            foreach (object item in tree.Items)
                if (item is TreeViewItem tvi)
                { tvi.IsExpanded = true; ExpandAllChildNodes(tvi); }
        }

        private void ExpandAllChildNodes(TreeViewItem parent)
        {
            parent.UpdateLayout();
            foreach (object child in parent.Items)
                if (child is TreeViewItem tvi)
                { tvi.IsExpanded = true; ExpandAllChildNodes(tvi); }
        }

        private void CollapseAllNodes(TreeView tree)
        {
            foreach (object item in tree.Items)
                if (item is TreeViewItem tvi)
                { tvi.IsExpanded = false; CollapseAllChildNodes(tvi); }
        }

        private void CollapseAllChildNodes(TreeViewItem parent)
        {
            foreach (object child in parent.Items)
                if (child is TreeViewItem tvi)
                { tvi.IsExpanded = false; CollapseAllChildNodes(tvi); }
        }

        // ════════════════════════════════════════════════════════
        //  STUBS
        // ════════════════════════════════════════════════════════

        private void CtxRefresh_Click(object sender, RoutedEventArgs e)
            => RebuildActiveTree();

        private void CtxDropTable_Click(object sender, RoutedEventArgs e) { }

        private void DataRefresh_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedTable != null) LoadTableData(_selectedTable);
        }

        private void PagePrev_Click(object sender, RoutedEventArgs e) { }
        private void PageNext_Click(object sender, RoutedEventArgs e) { }

        private void CmbPageSize_SelectionChanged(object sender,
            SelectionChangedEventArgs e)
        { }

        private void ClearQuery_Click(object sender, RoutedEventArgs e)
            => TxtQueryInput.Text = string.Empty;

        private void TxtSearch_TextChanged(object sender,
            TextChangedEventArgs e)
        { }

        // ════════════════════════════════════════════════════════
        //  MODELS
        // ════════════════════════════════════════════════════════

        public class ColumnMeta
        {
            public string Name { get; set; }
            public string Type { get; set; }
            public string NotNull { get; set; }
            public string DefaultValue { get; set; }
            public string PrimaryKey { get; set; }
            public bool IsPrimaryKey { get; set; }
        }
    }
} 