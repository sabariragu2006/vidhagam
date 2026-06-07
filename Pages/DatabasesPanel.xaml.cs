using DatabaseManager.Core;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DatabaseManager.Pages
{
    public partial class DatabasesPanel : UserControl
    {
        public event Action<string> OpenInExplorerRequested;
        public event Action<string> NavigateToExplorerRequested;
        public event Action<string> OpenInErDiagramRequested;
        public string SelectedDatabasePath => _selectedSession?.FilePath;

        private static readonly string PersistenceFile = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "open_databases.txt");

        private DbSession _selectedSession;
        private string _searchText = "";

        public DatabasesPanel()
        {
            InitializeComponent();
            Loaded += DatabasesPanel_Loaded;

            AppDatabase.SessionAdded += OnSessionAdded;
            AppDatabase.SessionRemoved += OnSessionRemoved;
            AppDatabase.SessionsChanged += OnSessionsChanged;
        }


        private void DatabasesPanel_Loaded(object sender, RoutedEventArgs e)
        {
            AppDatabase.RestoreState(PersistenceFile);
            RefreshSessionList();
        }
        public void SelectSessionByPath(string filePath)
        {
            var session = AppDatabase.OpenSessions
                .FirstOrDefault(s => s.FilePath == filePath);
            if (session != null)
                SelectSession(session);
        }

        // ── AppDatabase event handlers ────────────────────────

        private void OnSessionAdded(DbSession session)
        {
            Dispatcher.BeginInvoke(new Action(RefreshSessionList));
        }

        private void OnSessionRemoved(DbSession session)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_selectedSession?.FilePath == session.FilePath)
                {
                    _selectedSession = null;
                    ShowEmptyDetail();
                }
                RefreshSessionList();
            }));
        }

        private void OnSessionsChanged()
        {
            Dispatcher.BeginInvoke(new Action(RefreshSessionList));
        }

        // ── Public API ────────────────────────────────────────

        public void NotifySessionOpened(string filePath)
        {
            // Session already registered in AppDatabase by explorer; just refresh
            RefreshSessionList();
        }

        public void NotifySessionClosed(string filePath)
        {
            if (_selectedSession?.FilePath == filePath)
            {
                _selectedSession = null;
                ShowEmptyDetail();
            }
            RefreshSessionList();
        }

        // ── Toolbar handlers ──────────────────────────────────

        private void BtnOpenDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Open SQLite Database",
                Filter = "SQLite Files (*.db;*.sqlite;*.sqlite3)|*.db;*.sqlite;*.sqlite3|All Files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() != true) return;

            var session = AppDatabase.OpenDatabase(dlg.FileName);
            if (session != null)
            {
                SelectSession(session);
                OpenInExplorerRequested?.Invoke(dlg.FileName);
                AppDatabase.SaveState(PersistenceFile);
            }
        }

        private void BtnNewDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Create New SQLite Database",
                Filter = "SQLite Files (*.db)|*.db",
                DefaultExt = ".db",
                OverwritePrompt = true
            };
            if (dlg.ShowDialog() != true) return;

            var session = AppDatabase.CreateDatabase(dlg.FileName);
            if (session != null)
            {
                SelectSession(session);
                OpenInExplorerRequested?.Invoke(dlg.FileName);
                AppDatabase.SaveState(PersistenceFile);
            }
            else
            {
                MessageBox.Show("Error creating database.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnRefreshAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var s in AppDatabase.OpenSessions) s.Reload();
            RefreshSessionList();
            if (_selectedSession != null) ShowDetail(_selectedSession);
            TxtStatusRight.Text = "Refreshed";
        }

        private void BtnOpenInExplorer_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedSession == null) return;
            NavigateToExplorerRequested?.Invoke(_selectedSession.FilePath);
        }

        private void BtnOpenInErDiagram_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedSession == null) return;
            OpenInErDiagramRequested?.Invoke(_selectedSession.FilePath);
        }

        private void BtnDisconnect_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedSession == null) return;
            var path = _selectedSession.FilePath;
            AppDatabase.CloseDatabase(path);
            AppDatabase.SaveState(PersistenceFile);
            TxtStatusRight.Text = "Disconnected";
        }

        // ── Session list (left panel) ─────────────────────────

        private void RefreshSessionList()
        {
            SessionList.Children.Clear();

            var sessions = AppDatabase.OpenSessions;
            TxtSessionCount.Text = sessions.Count + " database" + (sessions.Count != 1 ? "s" : "");

            var filtered = string.IsNullOrEmpty(_searchText)
                ? sessions
                : sessions.Where(s =>
                    s.FileName.ToLower().Contains(_searchText) ||
                    s.FilePath.ToLower().Contains(_searchText)).ToList();

            foreach (var session in filtered)
                SessionList.Children.Add(BuildSessionCard(session));

            if (!filtered.Any())
            {
                SessionList.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(_searchText)
                        ? "No databases open.\nClick Open Database to get started."
                        : $"No results for \"{_searchText}\"",
                    Foreground = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88)),
                    FontSize = 12,
                    FontFamily = new FontFamily("Segoe UI"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(16, 20, 16, 0),
                    TextAlignment = TextAlignment.Center
                });
            }

            TxtStatusLeft.Text = $"Databases  —  {sessions.Count} open";
        }

        private Border BuildSessionCard(DbSession session)
        {
            bool isSelected = _selectedSession?.FilePath == session.FilePath;

            var card = new Border
            {
                Background = isSelected
                    ? new SolidColorBrush(Color.FromRgb(0x09, 0x47, 0x71))
                    : new SolidColorBrush(Color.FromRgb(0x25, 0x25, 0x26)),
                BorderBrush = isSelected
                    ? new SolidColorBrush(Color.FromRgb(0x00, 0x7A, 0xCC))
                    : new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)),
                BorderThickness = new Thickness(isSelected ? 1.5 : 1),
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(8, 3, 8, 3),
                Padding = new Thickness(12, 10, 12, 10),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var grid = new System.Windows.Controls.Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconStack = new System.Windows.Controls.Grid { Width = 28, Height = 28 };
            iconStack.Children.Add(new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x3A, 0x52))
            });
            iconStack.Children.Add(new TextBlock
            {
                Text = "🗄",
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(iconStack, 0);

            var nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(new TextBlock
            {
                Text = session.FileName,
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            nameStack.Children.Add(new TextBlock
            {
                Text = TruncatePath(session.FilePath, 35),
                Foreground = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88)),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(nameStack, 1);

            var badge = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x3A, 0x52)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 3, 7, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            badge.Child = new TextBlock
            {
                Text = session.TableCount + " tables",
                Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0x7A, 0xCC)),
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI")
            };
            Grid.SetColumn(badge, 2);

            grid.Children.Add(iconStack);
            grid.Children.Add(nameStack);
            grid.Children.Add(badge);
            card.Child = grid;

            card.MouseEnter += (s, ev) =>
            {
                if (_selectedSession?.FilePath != session.FilePath)
                    card.Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x30));
            };
            card.MouseLeave += (s, ev) =>
            {
                if (_selectedSession?.FilePath != session.FilePath)
                    card.Background = new SolidColorBrush(Color.FromRgb(0x25, 0x25, 0x26));
            };
            card.MouseLeftButtonUp += (s, ev) => SelectSession(session);

            return card;
        }

        // ── Detail panel (right) ──────────────────────────────

        private void SelectSession(DbSession session)
        {
            _selectedSession = session;
            RefreshSessionList();
            ShowDetail(session);
        }

        private void ShowDetail(DbSession session)
        {
            TxtDetailName.Text = session.FileName;
            TxtDetailPath.Text = session.FilePath;
            DetailActions.Visibility = Visibility.Visible;
            EmptyState.Visibility = Visibility.Collapsed;
            StatsRow.Visibility = Visibility.Visible;
            TablesList.Visibility = Visibility.Visible;

            TxtStatTables.Text = session.TableCount.ToString();
            TxtStatSize.Text = session.FileSizeDisplay;
            TxtStatIndexes.Text = session.Tables.Sum(t => t.IndexCount).ToString();
            TablesList.ItemsSource = session.Tables;
            TxtStatusRight.Text = session.TableCount + " tables";
        }

        private void ShowEmptyDetail()
        {
            TxtDetailName.Text = "No database selected";
            TxtDetailPath.Text = "Select a database from the list";
            DetailActions.Visibility = Visibility.Collapsed;
            EmptyState.Visibility = Visibility.Visible;
            StatsRow.Visibility = Visibility.Collapsed;
            TablesList.Visibility = Visibility.Collapsed;
            TxtStatusRight.Text = "Ready";
        }

        private string TruncatePath(string path, int maxLen)
        {
            if (path.Length <= maxLen) return path;
            return "..." + path.Substring(path.Length - maxLen);
        }
    }
} 