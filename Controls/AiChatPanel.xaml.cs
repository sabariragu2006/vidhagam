// ============================================================
//  AiChatPanel.xaml.cs
//  OpenRouter-powered AI chat panel for SQLitePilot.
//  Target Framework: .NET Framework 4.7.2 / C# 7.3
//  Streaming: Server-Sent Events (SSE), token-by-token
//  Persistence: Chat history saved to AppData\Roaming\SQLitePilot
// ============================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DatabaseManager.Controls
{
    public partial class AiChatPanel : UserControl
    {
        // ────────────────────────────────────────────────────────
        //  OPENROUTER CONFIG
        // ────────────────────────────────────────────────────────
        private static readonly string ApiKey = File.ReadAllText("apikey.txt").Trim();
        private const string ApiUrl = "https://openrouter.ai/api/v1/chat/completions";
        private const string Model = "deepseek/deepseek-r1";

        private static readonly HttpClient _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(120)
        };

        // ────────────────────────────────────────────────────────
        //  PERSISTENCE
        // ────────────────────────────────────────────────────────
        // %APPDATA%\SQLitePilot\chat_history.json
        private static readonly string HistoryDir =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SQLitePilot");

        private static readonly string HistoryFile =
            Path.Combine(HistoryDir, "chat_history.json");

        // Maximum number of turns (user+assistant pairs) to keep on disk.
        // Prevents the file from growing unbounded over many sessions.
        private const int MaxPersistedTurns = 100;

        // ────────────────────────────────────────────────────────
        //  STATE
        // ────────────────────────────────────────────────────────
        private readonly List<ChatMessage> _history = new List<ChatMessage>();
        private bool _isBusy = false;
        private CancellationTokenSource _cts;
        public string DatabaseContext { get; set; } = string.Empty;

        // ────────────────────────────────────────────────────────
        //  CONSTRUCTOR
        // ────────────────────────────────────────────────────────
        public AiChatPanel()
        {
            InitializeComponent();
            LoadHistory();
            SizeChanged += AiChatPanel_SizeChanged;
            // restore previous session before showing UI
        }

        // ════════════════════════════════════════════════════════
        //  PUBLIC API
        // ════════════════════════════════════════════════════════

        public void SetContext(string schemaText)
        {
            DatabaseContext = schemaText ?? string.Empty;
        }

        // ════════════════════════════════════════════════════════
        //  EVENT HANDLERS
        // ════════════════════════════════════════════════════════

        private async void BtnSend_Click(object sender, RoutedEventArgs e)
        {
            await SendMessageAsync();
        }

        private async void TxtInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter &&
                Keyboard.Modifiers != ModifierKeys.Shift)
            {
                e.Handled = true;
                await SendMessageAsync();
            }
        }

        private void QuickPrompt_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string prompt)
                TxtInput.Text = prompt;

            TxtInput.Focus();
            TxtInput.CaretIndex = TxtInput.Text.Length;
        }

        // ════════════════════════════════════════════════════════
        //  EVENT HANDLERS
        // ════════════════════════════════════════════════════════

        public void BtnClearChat_Click(object sender, RoutedEventArgs e)
        {
            // ✅ FIX: Save current conversation BEFORE clearing UI
            SaveCurrentConversation();

            // Clear UI only (don't clear _history yet - it will be repopulated for new conversation)
            MessagesPanel.Children.Clear();
            AppendWelcomeMessage();

            // Start a fresh in-memory history for the new conversation
            _history.Clear();
        }

        // ════════════════════════════════════════════════════════
        //  CONVERSATION PERSISTENCE
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Saves the current conversation to a timestamped JSON file.
        /// Called when starting a new conversation or when the panel is closed.
        /// </summary>
        private void SaveCurrentConversation()
        {
            if (_history.Count == 0) return; // Nothing to save

            try
            {
                Directory.CreateDirectory(HistoryDir);

                // Generate unique filename with timestamp
                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string fileName = $"conversation_{timestamp}.json";
                string filePath = Path.Combine(HistoryDir, fileName);

                // Serialize current history
                var sb = new StringBuilder();
                sb.Append("[");
                bool first = true;
                foreach (var msg in _history)
                {
                    if (!first) sb.Append(",");
                    first = false;
                    sb.Append("{");
                    sb.Append("\"role\":" + JsonString(msg.Role) + ",");
                    sb.Append("\"content\":" + JsonString(msg.Content) + ",");
                    sb.Append("\"timestamp\":" + JsonString(msg.Timestamp.ToString("o")));
                    sb.Append("}");
                }
                sb.Append("]");

                File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Silently fail - don't let save errors disrupt the UI
            }
        }

        /// <summary>
        /// Loads a conversation from a file into the panel.
        /// Used by ChatHistoryPage to restore old conversations.
        /// </summary>
        public void LoadConversationFromFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return;

                string json = File.ReadAllText(filePath, Encoding.UTF8);
                var messages = ParseHistoryJson(json);

                if (messages.Count == 0) return;

                // Clear current state
                _history.Clear();
                MessagesPanel.Children.Clear();

                // Add session divider
                var divider = new TextBlock
                {
                    Text = "─── Restored Conversation ───",
                    Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                    FontSize = 10,
                    FontFamily = new FontFamily("Segoe UI"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 8, 0, 8)
                };
                MessagesPanel.Children.Add(divider);

                // Replay messages
                foreach (var msg in messages)
                {
                    if (msg.Role == "user")
                    {
                        AppendUserBubble(msg.Content, msg.Timestamp);
                        _history.Add(new ChatMessage("user", msg.Content, msg.Timestamp));
                    }
                    else if (msg.Role == "assistant")
                    {
                        AppendAiBubble(msg.Content, msg.Timestamp);
                        _history.Add(new ChatMessage("assistant", msg.Content, msg.Timestamp));
                    }
                }

                ScrollToBottom();
            }
            catch
            {
                // Silently fail
            }
        }
        // ════════════════════════════════════════════════════════
        //  CORE SEND / RECEIVE
        // ════════════════════════════════════════════════════════

        private async Task SendMessageAsync()
        {
            string text = TxtInput.Text.Trim();
            if (string.IsNullOrEmpty(text) || _isBusy) return;

            TxtInput.Clear();
            AppendUserBubble(text);
            SetBusy(true);

            _cts = new CancellationTokenSource();
            TextBlock streamingBlock = AppendAiBubbleStreaming();
            var fullReply = new StringBuilder();

            try
            {
                await StreamOpenRouterAsync(
                    text,
                    token =>
                    {
                        fullReply.Append(token);
                        string snapshot = fullReply.ToString();

                        Dispatcher.Invoke(() =>
                        {
                            streamingBlock.Text = snapshot;
                            ScrollToBottom();
                        });
                    },
                    _cts.Token);

                string reply = fullReply.ToString().Trim();
                if (reply.Length == 0) reply = "Empty response.";

                // Add to in-memory history
                _history.Add(new ChatMessage("user", text, DateTime.Now));
                _history.Add(new ChatMessage("assistant", reply, DateTime.Now));

                // Persist to disk after every completed turn
                SaveHistory();

                Dispatcher.Invoke(() => streamingBlock.Text = reply);
            }
            catch (OperationCanceledException) when (_cts != null && _cts.IsCancellationRequested)
            {
                Dispatcher.Invoke(() =>
                {
                    string partial = fullReply.ToString().Trim();
                    streamingBlock.Text = partial.Length > 0
                        ? partial + " [cancelled]"
                        : "[Cancelled]";
                });
            }
            catch (OperationCanceledException)
            {
                Dispatcher.Invoke(() =>
                    AppendErrorBubble("Request timed out. Please try again."));
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                    AppendErrorBubble("Error: " + ex.Message));
            }
            finally
            {
                SetBusy(false);
                ScrollToBottom();
            }
        }

        // ════════════════════════════════════════════════════════
        //  PERSISTENCE — SAVE / LOAD
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Serialises <see cref="_history"/> to
        /// <c>%APPDATA%\SQLitePilot\chat_history.json</c>.
        /// Trims to the most recent <see cref="MaxPersistedTurns"/> pairs first.
        /// Silently swallows I/O errors so a disk issue never crashes the app.
        /// </summary>
        private void SaveHistory()
        {
            try
            {
                Directory.CreateDirectory(HistoryDir);

                // Keep only the most recent N turns (each turn = 2 messages)
                int maxMessages = MaxPersistedTurns * 2;
                int skip = _history.Count > maxMessages
                    ? _history.Count - maxMessages
                    : 0;

                var sb = new StringBuilder();
                sb.Append("[");
                bool first = true;

                for (int i = skip; i < _history.Count; i++)
                {
                    ChatMessage m = _history[i];
                    if (!first) sb.Append(",");
                    first = false;

                    sb.Append("{");
                    sb.Append("\"role\":" + JsonString(m.Role) + ",");
                    sb.Append("\"content\":" + JsonString(m.Content) + ",");
                    sb.Append("\"timestamp\":" + JsonString(m.Timestamp.ToString("o")));     // ISO 8601
                    sb.Append("}");
                }

                sb.Append("]");

                File.WriteAllText(HistoryFile, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Never let a save failure crash the UI
            }
        }

        /// <summary>
        /// Loads persisted history from disk, restores <see cref="_history"/>,
        /// and re-renders every bubble in the chat panel.
        /// If the file is missing or corrupt it starts fresh with a welcome message.
        /// </summary>
        private void LoadHistory()
        {
            bool loaded = false;

            try
            {
                if (File.Exists(HistoryFile))
                {
                    string json = File.ReadAllText(HistoryFile, Encoding.UTF8);
                    List<ChatMessage> messages = ParseHistoryJson(json);

                    if (messages.Count > 0)
                    {
                        _history.AddRange(messages);

                        // Show a session-divider before restoring bubbles
                        AppendSessionDivider();

                        // Re-render every stored message as a bubble
                        foreach (ChatMessage m in messages)
                        {
                            if (m.Role == "user")
                                AppendUserBubble(m.Content, m.Timestamp);
                            else
                                AppendAiBubble(m.Content, m.Timestamp);
                        }

                        loaded = true;
                    }
                }
            }
            catch
            {
                // Corrupt file — fall through to fresh start
                _history.Clear();
                MessagesPanel.Children.Clear();
            }

            if (!loaded)
                AppendWelcomeMessage();
        }

        // ════════════════════════════════════════════════════════
        //  MINIMAL JSON PARSER FOR HISTORY FILE
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Hand-rolled parser for the simple array of chat-message objects
        /// we write ourselves.  No external dependencies required.
        /// Format: [{"role":"...","content":"...","timestamp":"..."},...]
        /// </summary>
        private static List<ChatMessage> ParseHistoryJson(string json)
        {
            var result = new List<ChatMessage>();
            if (string.IsNullOrWhiteSpace(json)) return result;

            int i = 0;
            SkipWhitespace(json, ref i);

            // Expect opening '['
            if (i >= json.Length || json[i] != '[') return result;
            i++;

            while (i < json.Length)
            {
                SkipWhitespace(json, ref i);
                if (i >= json.Length) break;

                if (json[i] == ']') break;     // end of array
                if (json[i] == ',') { i++; continue; }

                if (json[i] != '{') break;     // unexpected — stop parsing
                i++;

                string role = null;
                string content = null;
                DateTime timestamp = DateTime.MinValue;

                // Parse object fields
                while (i < json.Length)
                {
                    SkipWhitespace(json, ref i);
                    if (i >= json.Length) break;
                    if (json[i] == '}') { i++; break; }
                    if (json[i] == ',') { i++; continue; }

                    // Read key
                    string key = ReadJsonString(json, ref i);
                    SkipWhitespace(json, ref i);

                    // Expect ':'
                    if (i < json.Length && json[i] == ':') i++;
                    SkipWhitespace(json, ref i);

                    // Read value
                    string val = ReadJsonString(json, ref i);

                    switch (key)
                    {
                        case "role": role = val; break;
                        case "content": content = val; break;
                        case "timestamp":
                            DateTime.TryParse(val,
                                System.Globalization.CultureInfo.InvariantCulture,
                                System.Globalization.DateTimeStyles.RoundtripKind,
                                out timestamp);
                            break;
                    }
                }

                if (!string.IsNullOrEmpty(role) && content != null)
                {
                    result.Add(new ChatMessage(
                        role,
                        content,
                        timestamp == DateTime.MinValue ? DateTime.Now : timestamp));
                }
            }

            return result;
        }

        private static void SkipWhitespace(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' ||
                                    s[i] == '\r' || s[i] == '\n'))
                i++;
        }

        /// <summary>
        /// Reads a JSON string starting at the current position (which must be
        /// a '"' character) and advances <paramref name="i"/> past the closing quote.
        /// </summary>
        private static string ReadJsonString(string json, ref int i)
        {
            if (i >= json.Length || json[i] != '"') return string.Empty;
            i++; // skip opening quote

            var sb = new StringBuilder();
            while (i < json.Length)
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
                        default:
                            sb.Append(next);
                            break;
                    }
                }
                else if (c == '"')
                {
                    i++; // skip closing quote
                    break;
                }
                else
                {
                    sb.Append(c);
                }
                i++;
            }
            return sb.ToString();
        }

        // ════════════════════════════════════════════════════════
        //  OPENROUTER STREAMING API
        // ════════════════════════════════════════════════════════

        private async Task StreamOpenRouterAsync(
            string userMessage,
            Action<string> onToken,
            CancellationToken ct)
        {
            string systemPrompt =
                "You are an expert SQLite database assistant embedded in " +
                "SQLitePilot, a professional database management tool. " +
                "Answer questions about SQLite, SQL queries, database design, " +
                "and optimization. Be concise but thorough. " +
                "Format code in plain text without markdown backticks " +
                "since this is a desktop app.";

            if (!string.IsNullOrEmpty(DatabaseContext))
                systemPrompt += "\n\nCurrent database schema:\n" + DatabaseContext;

            var sb = new StringBuilder();
            sb.Append("[");
            sb.Append("{\"role\":\"system\",\"content\":");
            sb.Append(JsonString(systemPrompt));
            sb.Append("}");

            foreach (var msg in _history)
            {
                sb.Append(",{\"role\":");
                sb.Append(JsonString(msg.Role));
                sb.Append(",\"content\":");
                sb.Append(JsonString(msg.Content));
                sb.Append("}");
            }

            sb.Append(",{\"role\":\"user\",\"content\":");
            sb.Append(JsonString(userMessage));
            sb.Append("}]");

            string requestBody =
                "{" +
                "\"model\":" + JsonString(Model) + "," +
                "\"messages\":" + sb.ToString() + "," +
                "\"temperature\":0.7," +
                "\"max_tokens\":1024," +
                "\"stream\":true" +
                "}";

            var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl);
            request.Headers.Add("Authorization", "Bearer " + ApiKey);
            request.Headers.Add("HTTP-Referer", "https://sqlitepilot.local");
            request.Headers.Add("X-Title", "SQLitePilot");
            request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await _http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, ct);

            if (!response.IsSuccessStatusCode)
            {
                string errorBody = await response.Content.ReadAsStringAsync();
                throw new Exception(
                    "OpenRouter error " + (int)response.StatusCode +
                    ": " + ExtractErrorMessage(errorBody));
            }

            using (Stream stream = await response.Content.ReadAsStreamAsync())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                while (!reader.EndOfStream)
                {
                    ct.ThrowIfCancellationRequested();
                    string line = await reader.ReadLineAsync();
                    if (line == null) break;
                    if (!line.StartsWith("data: ", StringComparison.Ordinal)) continue;

                    string data = line.Substring(6).Trim();
                    if (data == "[DONE]") break;

                    string token = ExtractStreamingDelta(data);
                    if (!string.IsNullOrEmpty(token))
                        onToken(token);
                }
            }
        }

        // ════════════════════════════════════════════════════════
        //  SSE / RESPONSE PARSERS
        // ════════════════════════════════════════════════════════

        private string ExtractStreamingDelta(string json)
        {
            const string deltaMarker = "\"delta\":";
            const string contentMarker = "\"content\":";

            int deltaIdx = json.IndexOf(deltaMarker, StringComparison.Ordinal);
            if (deltaIdx < 0) return string.Empty;

            int conIdx = json.IndexOf(contentMarker, deltaIdx, StringComparison.Ordinal);
            if (conIdx < 0) return string.Empty;

            int nullCheck = conIdx + contentMarker.Length;
            while (nullCheck < json.Length && json[nullCheck] == ' ') nullCheck++;
            if (nullCheck < json.Length && json[nullCheck] == 'n') return string.Empty;

            int start = json.IndexOf('"', conIdx + contentMarker.Length);
            if (start < 0) return string.Empty;
            start++;
            return UnescapeJsonString(json, start);
        }

        private string ExtractErrorMessage(string json)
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

        private static string UnescapeJsonString(string json, int start)
        {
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
            return sb.ToString();
        }

        private static string JsonString(string value)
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
        //  UI BUBBLE BUILDERS
        // ════════════════════════════════════════════════════════

        private void AppendWelcomeMessage()
        {
            AppendAiBubble(
                "Hello! I'm your SQLite AI assistant powered by DeepSeek via OpenRouter. " +
                "Ask me anything about your database, SQL queries, " +
                "schema design, or optimization tips.",
                DateTime.Now);
        }

        /// <summary>
        /// Thin horizontal divider shown when a previous session is restored,
        /// so the user can clearly see where the old history ends.
        /// </summary>
        private void AppendSessionDivider()
        {
            var label = new TextBlock
            {
                Text = "─── Previous session ───",
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 8)
            };
            MessagesPanel.Children.Add(label);
        }

        private void AppendUserBubble(string text, DateTime timestamp)
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x00, 0x7A, 0xCC)),
                CornerRadius = new CornerRadius(12, 12, 2, 12),
                Padding = new Thickness(12, 8, 12, 8),
                MaxWidth = 260,
                Margin = new Thickness(40, 4, 8, 4),
                HorizontalAlignment = HorizontalAlignment.Right
            };

            border.Child = new TextBlock
            {
                Text = text,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            };

            // Timestamp label
            var timeBlock = new TextBlock
            {
                Text = timestamp.ToString("HH:mm"),
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 12, 2)
            };

            var wrapper = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            wrapper.Children.Add(timeBlock);
            wrapper.Children.Add(border);

            MessagesPanel.Children.Add(wrapper);
            ScrollToBottom();
        }

        // Kept for backward-compat call sites that don't pass a timestamp
        private void AppendUserBubble(string text) => AppendUserBubble(text, DateTime.Now);

        private void AppendAiBubble(string text, DateTime timestamp)
        {
            TextBlock tb = AppendAiBubbleStreaming(timestamp);
            tb.Text = text;
        }

        private TextBlock AppendAiBubbleStreaming(DateTime? timestamp = null)
        {
            var timeBlock = new TextBlock
            {
                Text = (timestamp ?? DateTime.Now).ToString("HH:mm"),
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI"),
                Margin = new Thickness(12, 0, 0, 2)
            };

            var contentBlock = new TextBlock
            {
                Text = string.Empty,
                Foreground = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            };

            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x30)),
                CornerRadius = new CornerRadius(12, 12, 12, 2),
                Padding = new Thickness(12, 8, 12, 8),
                MaxWidth = 280,
                Margin = new Thickness(8, 2, 40, 4),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            border.Child = contentBlock;

            var wrapper = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            wrapper.Children.Add(timeBlock);
            wrapper.Children.Add(border);

            MessagesPanel.Children.Add(wrapper);
            ScrollToBottom();

            return contentBlock;
        }

        private void AppendErrorBubble(string text)
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(40, 0xF1, 0x4C, 0x4C)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xF1, 0x4C, 0x4C)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8),
                MaxWidth = 280,
                Margin = new Thickness(8, 4, 8, 4),
                HorizontalAlignment = HorizontalAlignment.Left
            };

            border.Child = new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF1, 0x4C, 0x4C)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };

            MessagesPanel.Children.Add(border);
            ScrollToBottom();
        }

        // ── Add inside AiChatPanel class ──────────────────────────

        /// <summary>
        /// Loads a conversation from ChatHistoryPage into the panel.
        /// Clears current history, replays all messages as bubbles,
        /// and restores the full message list for multi-turn context.
        /// </summary>
        public void LoadConversation(
            DatabaseManager.Pages.ChatHistoryPage.Conversation conv)
        {
            // Cancel any in-progress stream
            _cts?.Cancel();

            // Clear UI and in-memory history
            _history.Clear();
            MessagesPanel.Children.Clear();

            // Session divider so the user knows this is restored history
            var divider = new TextBlock
            {
                Text = "─── " + conv.Title + " ───",
                Foreground = new SolidColorBrush(
                                          Color.FromRgb(0x55, 0x55, 0x55)),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 8)
            };
            MessagesPanel.Children.Add(divider);

            // Replay every message as a bubble and push into history
            foreach (var msg in conv.Messages)
            {
                if (msg.Role == "user")
                {
                    AppendUserBubble(msg.Content, msg.Timestamp);
                    _history.Add(new ChatMessage("user",
                        msg.Content, msg.Timestamp));
                }
                else if (msg.Role == "assistant")
                {
                    AppendAiBubble(msg.Content, msg.Timestamp);
                    _history.Add(new ChatMessage("assistant",
                        msg.Content, msg.Timestamp));
                }
            }

            // Scroll to bottom and focus input
            ScrollToBottom();
            FocusInput();
        }
        /// <summary>
        /// Focuses the input textbox for immediate typing.
        /// Call this after making the panel visible.
        /// </summary>
        public void FocusInput()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                TxtInput.Focus();
                TxtInput.CaretIndex = TxtInput.Text.Length;
            }));
        }

        // ════════════════════════════════════════════════════════
        //  HELPERS
        // ════════════════════════════════════════════════════════

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            BtnSend.IsEnabled = !busy;
            TxtInput.IsEnabled = !busy;
            TxtTyping.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }
       

        private void AiChatPanel_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            double w = ActualWidth;

            // Update header width hint (only show when dragged away from default)
            TxtWidthHint.Text = Math.Abs(w - 320) > 10 ? $"{(int)w}px" : "";

            // Show resize hint bar while actively resizing
            ResizeHintBar.Visibility = Visibility.Visible;
            TxtResizeHint.Text = $"Panel width: {(int)w} px";

            // Hide hint bar 1.2 s after resize stops
            _resizeHideTimer?.Stop();
            _resizeHideTimer = new System.Windows.Threading.DispatcherTimer
            { Interval = TimeSpan.FromMilliseconds(1200) };
            _resizeHideTimer.Tick += (s, ev) =>
            {
                _resizeHideTimer.Stop();
                ResizeHintBar.Visibility = Visibility.Collapsed;
            };
            _resizeHideTimer.Start();

            // Clamp bubble max-width to 72% of panel width
            UpdateBubbleWidths(w);
        }

        private System.Windows.Threading.DispatcherTimer _resizeHideTimer;

        private void UpdateBubbleWidths(double panelWidth)
        {
            double maxBubble = Math.Max(140, panelWidth * 0.72);
            foreach (var child in MessagesPanel.Children)
            {
                if (child is Border b &&
                    (b.Style == (Style)FindResource("UserBubble") ||
                     b.Style == (Style)FindResource("AiBubble")))
                {
                    b.MaxWidth = maxBubble;
                }
            }
        }

        private void ScrollToBottom()
        {
            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(() => MessagesScroll.ScrollToBottom()));
        }

        // ════════════════════════════════════════════════════════
        //  PRIVATE MODELS
        // ════════════════════════════════════════════════════════

        private class ChatMessage
        {
            public string Role { get; }
            public string Content { get; }
            public DateTime Timestamp { get; }

            public ChatMessage(string role, string content, DateTime timestamp)
            {
                Role = role;
                Content = content;
                Timestamp = timestamp;
            }
        }
    }
}