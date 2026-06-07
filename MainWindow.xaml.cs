// ============================================================
//  MainWindow.xaml.cs
//  Target Framework: .NET Framework 4.7.2 / C# 7.3
// ============================================================

using DatabaseManager.Controls;
using DatabaseManager.Core;
using DatabaseManager.Pages;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DatabaseManager
{
    public partial class MainWindow : Window
    {
        // ────────────────────────────────────────────────────────
        //  FIELDS
        // ────────────────────────────────────────────────────────
        private static readonly string PersistenceFile = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            "open_databases.txt");

        private UserControl _currentPage;
        private UserControl _previousPage;
        private DatabasesPanel _databasesPanel;
        private DatabaseExplorer _explorerPage;
        private ChatHistoryPage _chatHistoryPage;

        private double _currentZoom = 1.0;
        private string _currentFont = "Segoe UI";
        private double _currentFontSize = 12.0;
        private bool _aiPanelOpen = false;

        private const double AiPanelDefaultWidth = 320;

        // ────────────────────────────────────────────────────────
        //  CONSTRUCTOR
        // ────────────────────────────────────────────────────────
        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // ── Create pages ──────────────────────────────────
            _databasesPanel = new DatabasesPanel();
            _explorerPage = new DatabaseExplorer();
            _chatHistoryPage = new ChatHistoryPage();

            // ── Explorer session events ───────────────────────
            _explorerPage.SessionOpened += path =>
            {
                AppDatabase.OpenDatabase(path);
                AppDatabase.SaveState(PersistenceFile);
                _databasesPanel.NotifySessionOpened(path);
            };

            _explorerPage.SessionClosed += path =>
            {
                AppDatabase.CloseDatabase(path);
                AppDatabase.SaveState(PersistenceFile);
                _databasesPanel.NotifySessionClosed(path);
            };

            // ── Databases panel events ────────────────────────
            _databasesPanel.OpenInExplorerRequested += path =>
            {
                _explorerPage.OpenSessionByPath(path);
            };

            _databasesPanel.NavigateToExplorerRequested += path =>
            {
                _explorerPage.OpenSessionByPath(path);
                NavigateTo(_explorerPage);
            };

            _databasesPanel.OpenInErDiagramRequested +=
                OnOpenInErDiagram;

            // ── Chat history events ───────────────────────────
            // Opens selected conversation inside the AI panel
            _chatHistoryPage.OpenConversationRequested += conv =>
            {
                if (!_aiPanelOpen) ToggleAiPanel();
                AiPanel.LoadConversation(conv);
            };

            // Clears the AI panel for a fresh conversation
            _chatHistoryPage.NewConversationRequested += () =>
            {
                if (!_aiPanelOpen) ToggleAiPanel();
                AiPanel.BtnClearChat_Click(
                    null, new RoutedEventArgs());
            };

            // ── Default page ──────────────────────────────────
            NavigateTo(_databasesPanel);
        }

        // ════════════════════════════════════════════════════════
        //  NAVIGATION
        // ════════════════════════════════════════════════════════

        private void NavigateTo(UserControl page)
        {
            _currentPage = page;
            MainContent.Content = page;
            SyncStatusBar();
        }

        private void NavigateToChatHistory()
        {
            _chatHistoryPage.Refresh();
            NavigateTo(_chatHistoryPage);
        }

        private void SyncStatusBar()
        {
            if (_currentPage is DatabaseExplorer explorer)
                TxtStatusLeft.Text =
                    explorer.TxtStatusLeft?.Text ?? "Ready";
            else
                TxtStatusLeft.Text = "Ready";
        }

        // ════════════════════════════════════════════════════════
        //  NAV CLICK HANDLERS
        // ════════════════════════════════════════════════════════

        private void NavDatabases_Click(object sender,
            RoutedEventArgs e)
            => NavigateTo(_databasesPanel);

        private void NavExplorer_Click(object sender,
            RoutedEventArgs e)
            => NavigateTo(_explorerPage);

        private void OnOpenInErDiagram(string path)
        {
            var erView = new ERDiagramView();
            erView.BackRequested += (s, args) =>
                NavigateTo(_previousPage ?? _databasesPanel);
            _previousPage = _currentPage;
            NavigateTo(erView);
        }

        private void File_NewDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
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
                _databasesPanel.SelectSessionByPath(dlg.FileName);
                _explorerPage.OpenSessionByPath(dlg.FileName);
                AppDatabase.SaveState(PersistenceFile);
            }
            else
            {
                MessageBox.Show("Error creating database.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void File_OpenDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open SQLite Database",
                Filter = "SQLite Files (*.db;*.sqlite;*.sqlite3)|*.db;*.sqlite;*.sqlite3|All Files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() != true) return;

            var session = AppDatabase.OpenDatabase(dlg.FileName);
            if (session != null)
            {
                _databasesPanel.SelectSessionByPath(dlg.FileName);
                _explorerPage.OpenSessionByPath(dlg.FileName);
                AppDatabase.SaveState(PersistenceFile);
            }
            else
            {
                MessageBox.Show("Could not open database.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void File_CloseDatabase_Click(object sender, RoutedEventArgs e)
        {
            // Try explorer first (uses its selected session)
            if (_currentPage is DatabaseExplorer ex)
            {
                ex.ToolbarDisconnect_Click(sender, e);
                return;
            }

            // Otherwise use the databases panel's selected path
            var path = _databasesPanel.SelectedDatabasePath;
            if (!string.IsNullOrEmpty(path))
            {
                AppDatabase.CloseDatabase(path);
                AppDatabase.SaveState(PersistenceFile);
            }
            else
            {
                MessageBox.Show("No database selected.", "Close Database",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void File_CloseAll_Click(object sender, RoutedEventArgs e)
        {
            if (AppDatabase.OpenSessions.Count == 0)
            {
                TxtStatusLeft.Text = "No databases open.";
                return;
            }

            AppDatabase.CloseAll();
            AppDatabase.SaveState(PersistenceFile);
            TxtStatusLeft.Text = "All databases closed.";
        }
        private void File_ChatHistory_Click(object sender,
            RoutedEventArgs e)
            => NavigateToChatHistory();

        private void File_Exit_Click(object sender,
            RoutedEventArgs e)
            => Application.Current.Shutdown();

        // ════════════════════════════════════════════════════════
        //  VIEW MENU
        // ════════════════════════════════════════════════════════

        private void View_Refresh_Click(object sender,
            RoutedEventArgs e)
        {
            if (_currentPage is DatabaseExplorer ex)
                ex.ToolbarRefresh_Click(sender, e);
        }

        private void View_ZoomIn_Click(object sender,
            RoutedEventArgs e)
        {
            _currentZoom = Math.Min(_currentZoom + 0.1, 2.0);
            ApplyZoom();
        }

        private void View_ZoomOut_Click(object sender,
            RoutedEventArgs e)
        {
            _currentZoom = Math.Max(_currentZoom - 0.1, 0.5);
            ApplyZoom();
        }

        private void View_ResetZoom_Click(object sender,
            RoutedEventArgs e)
        {
            _currentZoom = 1.0;
            ApplyZoom();
        }

        private void ApplyZoom()
        {
            if (MainContent.Content is UIElement element)
            {
                element.RenderTransformOrigin =
                    new System.Windows.Point(0, 0);
                element.RenderTransform =
                    new ScaleTransform(_currentZoom, _currentZoom);
            }
            TxtStatusRight.Text =
                "SQLitePilot  v1.0.0   Zoom: " +
                (int)(_currentZoom * 100) + "%";
        }

        // ════════════════════════════════════════════════════════
        //  EDIT MENU
        // ════════════════════════════════════════════════════════

        private void Edit_Copy_Click(object sender,
            RoutedEventArgs e)
        {
            if (_currentPage is DatabaseExplorer ex &&
                !string.IsNullOrEmpty(
                    ex.TxtQueryInput.SelectedText))
                Clipboard.SetText(ex.TxtQueryInput.SelectedText);
        }

        private void Edit_Cut_Click(object sender,
            RoutedEventArgs e)
        {
            if (_currentPage is DatabaseExplorer ex &&
                !string.IsNullOrEmpty(
                    ex.TxtQueryInput.SelectedText))
            {
                Clipboard.SetText(ex.TxtQueryInput.SelectedText);
                ex.TxtQueryInput.SelectedText = string.Empty;
            }
        }

        private void Edit_Paste_Click(object sender,
            RoutedEventArgs e)
        {
            if (_currentPage is DatabaseExplorer ex &&
                Clipboard.ContainsText())
                ex.TxtQueryInput.SelectedText =
                    Clipboard.GetText();
        }

        private void Edit_SelectAll_Click(object sender,
            RoutedEventArgs e)
        {
            if (_currentPage is DatabaseExplorer ex)
                ex.TxtQueryInput.SelectAll();
        }

        private void Edit_Font_Click(object sender,
            RoutedEventArgs e)
        {
            if (!(sender is MenuItem mi) ||
                !(mi.Tag is string fontName)) return;
            _currentFont = fontName;
            ApplyFontSettings();
            if (mi.Parent is ItemsControl parent)
                foreach (MenuItem sibling in parent.Items)
                    sibling.IsChecked = (sibling == mi);
        }

        private void Edit_FontSize_Click(object sender,
            RoutedEventArgs e)
        {
            if (!(sender is MenuItem mi)) return;
            if (!double.TryParse(
                mi.Tag?.ToString(), out double size)) return;
            _currentFontSize = size;
            ApplyFontSettings();
            if (mi.Parent is ItemsControl parent)
                foreach (MenuItem sibling in parent.Items)
                    sibling.IsChecked = (sibling == mi);
        }

        private void ApplyFontSettings()
        {
            if (!(_currentPage is DatabaseExplorer ex)) return;
            var ff = new FontFamily(_currentFont);
            ex.TxtQueryInput.FontFamily = ff;
            ex.TxtQueryInput.FontSize = _currentFontSize;
            ex.DataGridMain.FontFamily = ff;
            ex.DataGridMain.FontSize = _currentFontSize;
        }

        // ════════════════════════════════════════════════════════
        //  AI MENU
        // ════════════════════════════════════════════════════════

        private void Ai_GenerateQuery_Click(object sender,
            RoutedEventArgs e)
        {
            if (!(_currentPage is DatabaseExplorer ex)) return;
            ex.TxtQueryInput.Text =
                "-- AI Generated Query\r\nSELECT * FROM ";
            ex.TxtQueryInput.Focus();
            ex.TxtQueryInput.CaretIndex =
                ex.TxtQueryInput.Text.Length;
        }

        private void Ai_ExplainSchema_Click(object sender,
            RoutedEventArgs e)
        {
            MessageBox.Show(
                "Select a table in the explorer first.",
                "Explain Schema",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void Ai_OptimizeQuery_Click(object sender,
            RoutedEventArgs e)
        {
            if (!(_currentPage is DatabaseExplorer ex)) return;
            if (string.IsNullOrWhiteSpace(ex.TxtQueryInput.Text))
            {
                MessageBox.Show("No query to optimize.",
                    "Optimize Query",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }
            MessageBox.Show(
                "AI optimization is not yet connected to a model.",
                "Optimize Query",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void Ai_Settings_Click(object sender,
            RoutedEventArgs e)
        {
            MessageBox.Show(
                "AI Settings\n\nConfigure your API key, " +
                "model, and temperature here.",
                "AI Settings",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void NewConversation_Click(object sender,
            RoutedEventArgs e)
        {
            if (!_aiPanelOpen) ToggleAiPanel();
            AiPanel.BtnClearChat_Click(
                null, new RoutedEventArgs());
        }

        // ════════════════════════════════════════════════════════
        //  ER DIAGRAM MENU
        // ════════════════════════════════════════════════════════

        private void ErDiagram_Create_Click(object sender,
            RoutedEventArgs e)
        {
            var erView = new ERDiagramView();
            erView.BackRequested += (s, args) =>
                NavigateTo(_previousPage ?? _databasesPanel);
            _previousPage = _currentPage;
            NavigateTo(erView);
        }

        private void ErDiagram_History_Click(object sender,
            RoutedEventArgs e)
        {
            var erView = new ERDiagramHistory();
            erView.BackRequested += (s, args) =>
                NavigateTo(_previousPage ?? _databasesPanel);
            _previousPage = _currentPage;
            NavigateTo(erView);
        }

        // ════════════════════════════════════════════════════════
        //  HELP MENU
        // ════════════════════════════════════════════════════════

        private void Help_Docs_Click(object sender,
            RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(
                    "https://github.com/sqlitepilot/docs");
            }
            catch
            {
                MessageBox.Show("Could not open URL.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Help_Updates_Click(object sender,
            RoutedEventArgs e)
        {
            MessageBox.Show(
                "You are running the latest version.\n\n" +
                "SQLitePilot v1.0.0",
                "Check for Updates",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void Help_About_Click(object sender,
            RoutedEventArgs e)
        {
            MessageBox.Show(
                "SQLitePilot  v1.0.0\n" +
                "AI-Powered SQLite Database Manager",
                "About",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        // ════════════════════════════════════════════════════════
        //  SETTINGS
        // ════════════════════════════════════════════════════════

        private void BtnSettings_Click(object sender,
            RoutedEventArgs e)
        {
            MessageBox.Show(
                "Settings\n\nConfigure themes, shortcuts, " +
                "and integrations here.",
                "Settings",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        // ════════════════════════════════════════════════════════
        //  AI PANEL TOGGLE
        // ════════════════════════════════════════════════════════

        private void OpenAIPanel_Click(object sender,
            RoutedEventArgs e)
            => ToggleAiPanel();

        private void ToggleAiPanel()
        {
            if (_aiPanelOpen) CloseAiPanel();
            else OpenAiPanel();
        }

        private void OpenAiPanel()
        {
            AiPanel.Visibility = Visibility.Visible;
            AiSplitter.Visibility = Visibility.Visible;

            SplitterColumn.Width = new GridLength(5);
            AiPanelColumn.Width =
                new GridLength(AiPanelDefaultWidth);
            AiPanelColumn.MinWidth = 260;
            AiPanelColumn.MaxWidth = 560;

            _aiPanelOpen = true;
        }

        private void CloseAiPanel()
        {
            AiPanel.Visibility = Visibility.Collapsed;
            AiSplitter.Visibility = Visibility.Collapsed;

            SplitterColumn.Width = new GridLength(0);
            AiPanelColumn.Width = new GridLength(0);
            AiPanelColumn.MinWidth = 0;

            _aiPanelOpen = false;
        }

        // ════════════════════════════════════════════════════════
        //  KEYBOARD SHORTCUTS
        // ════════════════════════════════════════════════════════

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;

            if (ctrl && e.Key == Key.W)
            {
                ToggleAiPanel();
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.N)
            {
                File_NewDatabase_Click(
                    this, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.O)
            {
                File_OpenDatabase_Click(
                    this, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                View_Refresh_Click(
                    this, new RoutedEventArgs());
                e.Handled = true;
            }
        }

        // ════════════════════════════════════════════════════════
        //  LIFECYCLE
        // ════════════════════════════════════════════════════════

        protected override void OnClosing(
            System.ComponentModel.CancelEventArgs e)
        {
            AppDatabase.SaveState(PersistenceFile);
            base.OnClosing(e);
        }

        // ════════════════════════════════════════════════════════
        //  HELPERS
        // ════════════════════════════════════════════════════════

        private void EnsureExplorerThen(
            Action<DatabaseExplorer> action)
        {
            if (_explorerPage == null)
                _explorerPage = new DatabaseExplorer();
            action(_explorerPage);
        }
    }
}