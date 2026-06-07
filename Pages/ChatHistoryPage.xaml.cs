// ============================================================
//  ChatHistoryPage.xaml.cs
//  Target Framework: .NET Framework 4.7.2 / C# 7.3
// ============================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DatabaseManager.Pages
{
    public partial class ChatHistoryPage : UserControl
    {
        // ────────────────────────────────────────────────────────
        //  PATHS
        // ────────────────────────────────────────────────────────
        private static readonly string HistoryDir =
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.ApplicationData),
                "SQLitePilot");

        private static readonly string HistoryFile =
            Path.Combine(HistoryDir, "chat_history.json");

        // ────────────────────────────────────────────────────────
        //  DATA MODELS
        // ────────────────────────────────────────────────────────

        public class ChatMessage
        {
            public string Role { get; set; }
            public string Content { get; set; }
            public DateTime Timestamp { get; set; }
        }

        public class Conversation
        {
            public string Id { get; set; }
            public string Title { get; set; }
            public DateTime StartedAt { get; set; }
            public DateTime LastAt { get; set; }
            public List<ChatMessage> Messages { get; set; }
            public int TurnCount =>
                Messages.Count(m => m.Role == "user");
        }

        // ────────────────────────────────────────────────────────
        //  STATE
        // ────────────────────────────────────────────────────────
        private List<Conversation> _allConversations =
            new List<Conversation>();

        private Conversation _selectedConversation = null;

        // ────────────────────────────────────────────────────────
        //  EVENTS
        // ────────────────────────────────────────────────────────
        public event Action<Conversation> OpenConversationRequested;
        public event Action NewConversationRequested;

        // ────────────────────────────────────────────────────────
        //  CONSTRUCTOR
        // ────────────────────────────────────────────────────────
        public ChatHistoryPage()
        {
            InitializeComponent();
            Loaded += (s, e) => Refresh();
        }

        // ════════════════════════════════════════════════════════
        //  PUBLIC API
        // ════════════════════════════════════════════════════════

        public void Refresh()
        {
            _allConversations = LoadConversations();
            RenderList(_allConversations);
        }

        // ════════════════════════════════════════════════════════
        //  EVENT HANDLERS
        // ════════════════════════════════════════════════════════

        private void TxtSearch_TextChanged(object sender,
            TextChangedEventArgs e)
        {
            string query = TxtSearch.Text.Trim().ToLower();

            if (string.IsNullOrEmpty(query))
            {
                RenderList(_allConversations);
                return;
            }

            var filtered = _allConversations
                .Where(c =>
                    c.Title.ToLower().Contains(query) ||
                    c.Messages.Any(m =>
                        m.Content.ToLower().Contains(query)))
                .ToList();

            RenderList(filtered);
        }

        private void BtnNewConversation_Click(object sender,
            RoutedEventArgs e)
        {
            NewConversationRequested?.Invoke();
        }

        private void BtnOpenInChat_Click(object sender,
            RoutedEventArgs e)
        {
            if (_selectedConversation != null)
                OpenConversationRequested?.Invoke(
                    _selectedConversation);
        }

        private void BtnClearAll_Click(object sender,
            RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                "Delete all chat history? This cannot be undone.",
                "Clear History",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            try
            {
                if (File.Exists(HistoryFile))
                    File.WriteAllText(HistoryFile, "[]",
                        Encoding.UTF8);
            }
            catch { }

            _allConversations.Clear();
            _selectedConversation = null;
            RenderList(_allConversations);
            ClearPreview();
        }

        // ════════════════════════════════════════════════════════
        //  RENDER LIST
        // ════════════════════════════════════════════════════════

        private void RenderList(List<Conversation> conversations)
        {
            ConversationList.Children.Clear();

            TxtConvCount.Text = conversations.Count +
                " conversation" +
                (conversations.Count == 1 ? "" : "s");

            if (conversations.Count == 0)
            {
                ConversationList.Children.Add(new TextBlock
                {
                    Text = "No conversations yet.",
                    Foreground = new SolidColorBrush(
                                              Color.FromRgb(
                                                  0x55, 0x55, 0x55)),
                    FontSize = 12,
                    FontFamily = new FontFamily("Segoe UI"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 40, 0, 0)
                });
                return;
            }

            var today = DateTime.Today;
            var yesterday = today.AddDays(-1);

            var groups = new[]
            {
                new
                {
                    Label = "Today",
                    Items = conversations
                        .Where(c => c.LastAt.Date == today)
                        .OrderByDescending(c => c.LastAt).ToList()
                },
                new
                {
                    Label = "Yesterday",
                    Items = conversations
                        .Where(c => c.LastAt.Date == yesterday)
                        .OrderByDescending(c => c.LastAt).ToList()
                },
                new
                {
                    Label = "Older",
                    Items = conversations
                        .Where(c => c.LastAt.Date < yesterday)
                        .OrderByDescending(c => c.LastAt).ToList()
                }
            };

            foreach (var group in groups)
            {
                if (group.Items.Count == 0) continue;

                ConversationList.Children.Add(new TextBlock
                {
                    Text = group.Label,
                    Foreground = new SolidColorBrush(
                                     Color.FromRgb(
                                         0x77, 0x77, 0x77)),
                    FontSize = 11,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(2, 4, 0, 6)
                });

                foreach (var conv in group.Items)
                    ConversationList.Children.Add(
                        BuildConversationCard(conv));

                ConversationList.Children.Add(
                    new Border { Height = 8 });
            }
        }

        // ════════════════════════════════════════════════════════
        //  BUILD CARD
        // ════════════════════════════════════════════════════════

        private Button BuildConversationCard(Conversation conv)
        {
            var firstUser = conv.Messages.FirstOrDefault(
                m => m.Role == "user");

            string preview = string.Empty;
            if (firstUser != null)
                preview = firstUser.Content.Length > 80
                    ? firstUser.Content.Substring(0, 80) + "..."
                    : firstUser.Content;

            var titleBlock = new TextBlock
            {
                Text = conv.Title,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var previewBlock = new TextBlock
            {
                Text = preview,
                Foreground = new SolidColorBrush(
                                   Color.FromRgb(0xAA, 0xAA, 0xAA)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            };

            string timeStr = conv.LastAt.Date == DateTime.Today
                ? conv.LastAt.ToString("HH:mm")
                : conv.LastAt.ToString("MMM dd");

            var metaBlock = new TextBlock
            {
                Text = timeStr + "  ·  " +
                             conv.TurnCount + " turn" +
                             (conv.TurnCount == 1 ? "" : "s"),
                Foreground = new SolidColorBrush(
                                 Color.FromRgb(0x55, 0x55, 0x55)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10,
                Margin = new Thickness(0, 4, 0, 0)
            };

            var badge = new Border
            {
                Width = 32,
                Height = 32,
                Background = new SolidColorBrush(
                                      Color.FromArgb(
                                          40, 0x00, 0x7A, 0xCC)),
                BorderBrush = new SolidColorBrush(
                                      Color.FromArgb(
                                          60, 0x00, 0x7A, 0xCC)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = new TextBlock
            {
                Text = "🤖",
                FontSize = 16,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var textStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            textStack.Children.Add(titleBlock);
            textStack.Children.Add(previewBlock);
            textStack.Children.Add(metaBlock);

            var deleteBtn = new Button
            {
                Content = "✕",
                Width = 22,
                Height = 22,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(
                                          Color.FromRgb(
                                              0xF1, 0x4C, 0x4C)),
                FontSize = 11,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                ToolTip = "Delete conversation"
            };

            var convRef = conv;
            deleteBtn.Click += (s, e) =>
            {
                e.Handled = true;
                DeleteConversation(convRef);
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(
                new ColumnDefinition
                { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(badge, 0);
            Grid.SetColumn(textStack, 1);
            Grid.SetColumn(deleteBtn, 2);

            grid.Children.Add(badge);
            grid.Children.Add(textStack);
            grid.Children.Add(deleteBtn);

            var card = new Button
            {
                Style = FindResource("ConvCard") as Style,
                Content = grid,
                Tag = conv
            };
            card.Click += ConversationCard_Click;
            return card;
        }

        // ════════════════════════════════════════════════════════
        //  CARD CLICK
        // ════════════════════════════════════════════════════════

        private void ConversationCard_Click(object sender,
            RoutedEventArgs e)
        {
            if (!(sender is Button btn) ||
                !(btn.Tag is Conversation conv)) return;

            _selectedConversation = conv;
            ShowPreview(conv);

            foreach (var child in ConversationList.Children)
            {
                if (child is Button b)
                    b.Background = new SolidColorBrush(
                        Color.FromRgb(0x2D, 0x2D, 0x30));
            }
            btn.Background = new SolidColorBrush(
                Color.FromRgb(0x09, 0x47, 0x71));
        }

        // ════════════════════════════════════════════════════════
        //  PREVIEW PANEL
        // ════════════════════════════════════════════════════════

        private void ShowPreview(Conversation conv)
        {
            TxtPreviewTitle.Text = conv.Title.Length > 60
                ? conv.Title.Substring(0, 60) + "..."
                : conv.Title;

            TxtPreviewMeta.Text =
                conv.StartedAt.ToString("MMM dd, yyyy  HH:mm") +
                "  ·  " + conv.TurnCount + " turn" +
                (conv.TurnCount == 1 ? "" : "s") +
                "  ·  " + conv.Messages.Count + " messages";

            TxtMessageCount.Text =
                conv.Messages.Count + " messages  ·  " +
                conv.TurnCount + " turns";

            BtnOpenInChat.Visibility = Visibility.Visible;
            PreviewFooter.Visibility = Visibility.Visible;
            PreviewMessages.Visibility = Visibility.Visible;

            // Hide the empty-state StackPanel sibling
            foreach (UIElement child in
                ((Grid)PreviewMessages.Parent).Children)
            {
                if (child is StackPanel sp &&
                    sp.Name != "PreviewMessages")
                    sp.Visibility = Visibility.Hidden;
            }

            PreviewMessages.Children.Clear();

            foreach (var msg in conv.Messages)
            {
                if (msg.Role == "user")
                    PreviewMessages.Children.Add(
                        BuildUserPreviewBubble(msg));
                else if (msg.Role == "assistant")
                    PreviewMessages.Children.Add(
                        BuildAiPreviewBubble(msg));
            }

            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(() => PreviewScroll.ScrollToBottom()));
        }

        private void ClearPreview()
        {
            TxtPreviewTitle.Text = "Select a conversation";
            TxtPreviewMeta.Text = string.Empty;
            BtnOpenInChat.Visibility = Visibility.Collapsed;
            PreviewFooter.Visibility = Visibility.Collapsed;
            PreviewMessages.Visibility = Visibility.Collapsed;
            PreviewMessages.Children.Clear();
        }

        // ════════════════════════════════════════════════════════
        //  PREVIEW BUBBLES
        // ════════════════════════════════════════════════════════

        private UIElement BuildUserPreviewBubble(ChatMessage msg)
        {
            var bubble = new Border
            {
                Background = new SolidColorBrush(
                                          Color.FromRgb(
                                              0x00, 0x7A, 0xCC)),
                CornerRadius = new CornerRadius(12, 12, 2, 12),
                Padding = new Thickness(12, 8, 12, 8),
                MaxWidth = 480,
                Margin = new Thickness(60, 4, 0, 4),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            bubble.Child = new TextBlock
            {
                Text = msg.Content,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            };

            var time = new TextBlock
            {
                Text = msg.Timestamp.ToString("HH:mm"),
                Foreground = new SolidColorBrush(
                                          Color.FromRgb(
                                              0x55, 0x55, 0x55)),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 4, 2)
            };

            var wrapper = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 2, 0, 2)
            };
            wrapper.Children.Add(time);
            wrapper.Children.Add(bubble);
            return wrapper;
        }

        private UIElement BuildAiPreviewBubble(ChatMessage msg)
        {
            var bubble = new Border
            {
                Background = new SolidColorBrush(
                                          Color.FromRgb(
                                              0x2D, 0x2D, 0x30)),
                CornerRadius = new CornerRadius(12, 12, 12, 2),
                Padding = new Thickness(12, 8, 12, 8),
                MaxWidth = 480,
                Margin = new Thickness(0, 4, 60, 4),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            bubble.Child = new TextBlock
            {
                Text = msg.Content,
                Foreground = new SolidColorBrush(
                                   Color.FromRgb(
                                       0xCC, 0xCC, 0xCC)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            };

            var time = new TextBlock
            {
                Text = msg.Timestamp.ToString("HH:mm"),
                Foreground = new SolidColorBrush(
                                 Color.FromRgb(0x55, 0x55, 0x55)),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI"),
                Margin = new Thickness(4, 0, 0, 2)
            };

            var wrapper = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 2)
            };
            wrapper.Children.Add(time);
            wrapper.Children.Add(bubble);
            return wrapper;
        }

        // ════════════════════════════════════════════════════════
        //  DELETE CONVERSATION
        // ════════════════════════════════════════════════════════

        private void DeleteConversation(Conversation conv)
        {
            var result = MessageBox.Show(
                "Delete \"" + conv.Title + "\"?",
                "Delete Conversation",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            _allConversations.Remove(conv);

            var remaining = _allConversations
                .SelectMany(c => c.Messages)
                .OrderBy(m => m.Timestamp)
                .ToList();

            SaveMessages(remaining);

            if (_selectedConversation == conv)
            {
                _selectedConversation = null;
                ClearPreview();
            }

            RenderList(_allConversations);
        }

        // ════════════════════════════════════════════════════════
        //  DISK I/O
        // ════════════════════════════════════════════════════════

        private List<Conversation> LoadConversations()
        {
            var result = new List<Conversation>();
            try
            {
                if (!File.Exists(HistoryFile)) return result;

                string json = File.ReadAllText(HistoryFile,
                                      Encoding.UTF8);
                var messages = ParseMessagesJson(json);
                if (messages.Count == 0) return result;

                messages = messages
                    .OrderBy(m => m.Timestamp).ToList();

                var currentGroup = new List<ChatMessage>
                    { messages[0] };

                for (int i = 1; i < messages.Count; i++)
                {
                    TimeSpan gap = messages[i].Timestamp -
                                   messages[i - 1].Timestamp;

                    if (gap.TotalMinutes > 30)
                    {
                        result.Add(BuildConversation(currentGroup));
                        currentGroup = new List<ChatMessage>();
                    }
                    currentGroup.Add(messages[i]);
                }

                if (currentGroup.Count > 0)
                    result.Add(BuildConversation(currentGroup));
            }
            catch { }

            result.Sort((a, b) => b.LastAt.CompareTo(a.LastAt));
            return result;
        }

        private static Conversation BuildConversation(
            List<ChatMessage> messages)
        {
            var firstUser = messages
                .FirstOrDefault(m => m.Role == "user");
            string title = firstUser != null
                ? (firstUser.Content.Length > 50
                    ? firstUser.Content.Substring(0, 50) + "..."
                    : firstUser.Content)
                : "Untitled conversation";

            return new Conversation
            {
                Id = Guid.NewGuid().ToString(),
                Title = title,
                StartedAt = messages.First().Timestamp,
                LastAt = messages.Last().Timestamp,
                Messages = messages
            };
        }

        private void SaveMessages(List<ChatMessage> messages)
        {
            try
            {
                Directory.CreateDirectory(HistoryDir);
                var sb = new StringBuilder("[");
                bool first = true;

                foreach (var m in messages)
                {
                    if (!first) sb.Append(",");
                    first = false;
                    sb.Append("{");
                    sb.Append("\"role\":" + Js(m.Role) + ",");
                    sb.Append("\"content\":" + Js(m.Content) + ",");
                    sb.Append("\"timestamp\":" +
                        Js(m.Timestamp.ToString("o")));
                    sb.Append("}");
                }

                sb.Append("]");
                File.WriteAllText(HistoryFile, sb.ToString(),
                    Encoding.UTF8);
            }
            catch { }
        }

        // ════════════════════════════════════════════════════════
        //  JSON HELPERS
        // ════════════════════════════════════════════════════════

        private static List<ChatMessage> ParseMessagesJson(string json)
        {
            var result = new List<ChatMessage>();
            if (string.IsNullOrWhiteSpace(json)) return result;

            int i = 0;
            Sk(json, ref i);
            if (i >= json.Length || json[i] != '[') return result;
            i++;

            while (i < json.Length)
            {
                Sk(json, ref i);
                if (i >= json.Length) break;
                if (json[i] == ']') break;
                if (json[i] == ',') { i++; continue; }
                if (json[i] != '{') break;
                i++;

                string role = null;
                string content = null;
                DateTime timestamp = DateTime.MinValue;

                while (i < json.Length)
                {
                    Sk(json, ref i);
                    if (i >= json.Length) break;
                    if (json[i] == '}') { i++; break; }
                    if (json[i] == ',') { i++; continue; }

                    string key = Rs(json, ref i);
                    Sk(json, ref i);
                    if (i < json.Length && json[i] == ':') i++;
                    Sk(json, ref i);
                    string val = Rs(json, ref i);

                    switch (key)
                    {
                        case "role": role = val; break;
                        case "content": content = val; break;
                        case "timestamp":
                            DateTime.TryParse(val,
                                System.Globalization.CultureInfo
                                    .InvariantCulture,
                                System.Globalization.DateTimeStyles
                                    .RoundtripKind,
                                out timestamp);
                            break;
                    }
                }

                if (!string.IsNullOrEmpty(role) && content != null)
                    result.Add(new ChatMessage
                    {
                        Role = role,
                        Content = content,
                        Timestamp = timestamp == DateTime.MinValue
                                        ? DateTime.Now : timestamp
                    });
            }

            return result;
        }

        private static void Sk(string s, ref int i)
        {
            while (i < s.Length &&
                   (s[i] == ' ' || s[i] == '\t' ||
                    s[i] == '\r' || s[i] == '\n'))
                i++;
        }

        private static string Rs(string json, ref int i)
        {
            if (i >= json.Length || json[i] != '"')
                return string.Empty;
            i++;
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
                                string hex =
                                    json.Substring(i + 1, 4);
                                if (int.TryParse(hex,
                                    System.Globalization
                                        .NumberStyles.HexNumber,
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
                else if (c == '"') { i++; break; }
                else sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static string Js(string value)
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
                            sb.Append("\\u")
                              .Append(((int)c).ToString("X4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}