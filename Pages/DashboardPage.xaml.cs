// ============================================================
//  DashboardView.xaml.cs
//  Code-behind for the SQLitePilot Dashboard page.
//  Target Framework: .NET Framework 4.7.2 / C# 7.3
// ============================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DatabaseManager.Pages
{
    public partial class DashboardPage : UserControl
    {
        // ────────────────────────────────────────────────────────
        //  SIMPLE DATA MODELS  (inline — no separate files needed)
        // ────────────────────────────────────────────────────────

        /// <summary>Represents a recently opened database entry.</summary>
        private class RecentDatabase
        {
            public string Name { get; set; }
            public string FilePath { get; set; }
            public string LastOpened { get; set; }
        }

        /// <summary>Represents a single activity log entry.</summary>
        private class ActivityEntry
        {
            public string Action { get; set; }
            public string Detail { get; set; }
            public string Time { get; set; }
        }

        // ────────────────────────────────────────────────────────
        //  FIELDS
        // ────────────────────────────────────────────────────────

        // Timer to keep the footer clock ticking
        private readonly DispatcherTimer _clockTimer;

        // ────────────────────────────────────────────────────────
        //  CONSTRUCTOR
        // ────────────────────────────────────────────────────────
        public DashboardPage()
        {
            InitializeComponent();

            // Load all dashboard sections with mock data
            LoadRecentDatabases();
            LoadStatistics();
            LoadRecentActivity();
            LoadSystemStatus();
            LoadShortcuts();
            LoadStorageInfo();

            // Start the live footer clock
            _clockTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _clockTimer.Tick += (s, e) => UpdateFooterClock();
            _clockTimer.Start();
            UpdateFooterClock();
        }

        // ════════════════════════════════════════════════════════
        //  QUICK ACTION BUTTON HANDLERS
        // ════════════════════════════════════════════════════════

        /// <summary>Opens an existing SQLite database file.</summary>
        private void OpenDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open SQLite Database",
                Filter = "SQLite Database (*.db;*.sqlite;*.sqlite3)|*.db;*.sqlite;*.sqlite3|All Files (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                // TODO: Pass dialog.FileName to the DatabaseExplorer page
                MessageBox.Show(
                    "Opening: " + dialog.FileName,
                    "Open Database",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        /// <summary>Creates a new empty SQLite database file.</summary>
        private void CreateDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Create New SQLite Database",
                Filter = "SQLite Database (*.db)|*.db",
                FileName = "NewDatabase.db",
                DefaultExt = ".db"
            };

            if (dialog.ShowDialog() == true)
            {
                // TODO: Call database service to create the file
                MessageBox.Show(
                    "Creating: " + dialog.FileName,
                    "Create Database",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        /// <summary>Imports a database from an external source (CSV, SQL dump, etc.).</summary>
        private void ImportDatabase_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import Database",
                Filter = "Supported Files (*.csv;*.sql;*.json)|*.csv;*.sql;*.json|All Files (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                // TODO: Route to the Import/Export page with the selected file
                MessageBox.Show(
                    "Importing: " + dialog.FileName,
                    "Import Database",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        /// <summary>Restores a database from a backup file.</summary>
        private void RestoreBackup_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Restore Backup",
                Filter = "Backup Files (*.bak;*.backup;*.db)|*.bak;*.backup;*.db|All Files (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                var result = MessageBox.Show(
                    "Restore backup from:\n" + dialog.FileName + "\n\nThis will overwrite the current database. Continue?",
                    "Restore Backup",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes)
                {
                    // TODO: Call backup service
                    MessageBox.Show("Backup restored successfully.",
                        "Restore Backup", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }

        // ════════════════════════════════════════════════════════
        //  DATA LOADING METHODS
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Loads mock recent database entries into the ListView.
        /// Replace the list contents with real data from your service layer.
        /// </summary>
        public void LoadRecentDatabases()
        {
            var items = new List<RecentDatabase>
            {
                new RecentDatabase
                {
                    Name       = "shop.db",
                    FilePath   = @"C:\Projects\Shop\",
                    LastOpened = "Today 09:14"
                },
                new RecentDatabase
                {
                    Name       = "inventory.db",
                    FilePath   = @"C:\Projects\Inventory\",
                    LastOpened = "Yesterday"
                },
                new RecentDatabase
                {
                    Name       = "customer.db",
                    FilePath   = @"D:\Databases\CRM\",
                    LastOpened = "2 days ago"
                },
                new RecentDatabase
                {
                    Name       = "analytics.db",
                    FilePath   = @"D:\Databases\Analytics\",
                    LastOpened = "Jun 28"
                },
                new RecentDatabase
                {
                    Name       = "archive.db",
                    FilePath   = @"E:\Archive\2024\",
                    LastOpened = "Jun 20"
                }
            };

            ListRecentDatabases.ItemsSource = items;
        }

        /// <summary>
        /// Populates the statistics tiles with mock data.
        /// Replace values by querying your database service.
        /// </summary>
        public void LoadStatistics()
        {
            TxtTotalDatabases.Text = "5";
            TxtTotalTables.Text = "34";
            TxtTotalRecords.Text = "12,847";
            TxtLastActive.Text = "shop.db";
        }

        /// <summary>
        /// Loads mock recent activity entries into the timeline ListView.
        /// Replace with real audit-log data from your service layer.
        /// </summary>
        public void LoadRecentActivity()
        {
            var items = new List<ActivityEntry>
            {
                new ActivityEntry
                {
                    Action = "Opened database",
                    Detail = "shop.db",
                    Time   = "09:14"
                },
                new ActivityEntry
                {
                    Action = "Executed query",
                    Detail = "SELECT * FROM orders",
                    Time   = "09:10"
                },
                new ActivityEntry
                {
                    Action = "Imported CSV",
                    Detail = "products_june.csv",
                    Time   = "Yesterday"
                },
                new ActivityEntry
                {
                    Action = "Exported data",
                    Detail = "customers → JSON",
                    Time   = "Yesterday"
                },
                new ActivityEntry
                {
                    Action = "Created backup",
                    Detail = "inventory.db.bak",
                    Time   = "Jun 28"
                }
            };

            ListRecentActivity.ItemsSource = items;
        }

        /// <summary>
        /// Builds the system status rows programmatically.
        /// Replace the 'isOnline' flags with real service health checks.
        /// </summary>
        public void LoadSystemStatus()
        {
            PanelSystemStatus.Children.Clear();

            AddStatusRow(PanelSystemStatus, "SQLite Engine", isOnline: true, detail: "v3.43.0");
            AddStatusRow(PanelSystemStatus, "AI Service", isOnline: true, detail: "Connected");
            AddStatusRow(PanelSystemStatus, "Backup Service", isOnline: false, detail: "Stopped");
        }

        // ════════════════════════════════════════════════════════
        //  PRIVATE BUILDER HELPERS
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Builds and appends a single status indicator row to a parent panel.
        /// </summary>
        private void AddStatusRow(StackPanel parent, string label,
                                   bool isOnline, string detail)
        {
            // Container row
            var row = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 8),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)),
                BorderThickness = new Thickness(1)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left: label + detail
            var labelStack = new StackPanel();
            labelStack.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = Brushes.White,
                FontSize = 12,
                FontFamily = new FontFamily("Segoe UI")
            });
            labelStack.Children.Add(new TextBlock
            {
                Text = detail,
                Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
                FontSize = 11,
                FontFamily = new FontFamily("Segoe UI")
            });

            Grid.SetColumn(labelStack, 0);
            grid.Children.Add(labelStack);

            // Right: coloured status badge
            var badge = new Border
            {
                Background = isOnline
                    ? new SolidColorBrush(Color.FromArgb(40, 0x4E, 0xC9, 0x4E))
                    : new SolidColorBrush(Color.FromArgb(40, 0xF1, 0x4C, 0x4C)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 3, 10, 3),
                VerticalAlignment = VerticalAlignment.Center
            };

            badge.Child = new TextBlock
            {
                Text = isOnline ? "Online" : "Offline",
                Foreground = isOnline
                    ? new SolidColorBrush(Color.FromRgb(0x4E, 0xC9, 0x4E))
                    : new SolidColorBrush(Color.FromRgb(0xF1, 0x4C, 0x4C)),
                FontSize = 11,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold
            };

            Grid.SetColumn(badge, 1);
            grid.Children.Add(badge);

            row.Child = grid;
            parent.Children.Add(row);
        }

        /// <summary>
        /// Builds the keyboard shortcuts section programmatically.
        /// </summary>
        private void LoadShortcuts()
        {
            PanelShortcuts.Children.Clear();

            var shortcuts = new List<Tuple<string, string>>
            {
                Tuple.Create("Ctrl + O", "Open Database"),
                Tuple.Create("Ctrl + N", "New Database"),
                Tuple.Create("F5",       "Execute Query"),
                Tuple.Create("Ctrl + S", "Save Query")
            };

            foreach (var sc in shortcuts)
            {
                AddShortcutRow(PanelShortcuts, sc.Item1, sc.Item2);
            }
        }

        /// <summary>Appends a single shortcut row to the given panel.</summary>
        private void AddShortcutRow(StackPanel parent, string keys, string description)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition
            { Width = new GridLength(1, GridUnitType.Star) });

            // Key badge
            var keyBadge = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(9, 3, 9, 3),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 80
            };

            keyBadge.Child = new TextBlock
            {
                Text = keys,
                Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0x7A, 0xCC)),
                FontSize = 11,
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Grid.SetColumn(keyBadge, 0);
            row.Children.Add(keyBadge);

            // Description
            var desc = new TextBlock
            {
                Text = description,
                Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
                FontSize = 12,
                FontFamily = new FontFamily("Segoe UI"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };

            Grid.SetColumn(desc, 1);
            row.Children.Add(desc);

            parent.Children.Add(row);
        }

        /// <summary>
        /// Builds the storage information section programmatically.
        /// Replace mock values with real disk/file queries.
        /// </summary>
        private void LoadStorageInfo()
        {
            PanelStorage.Children.Clear();

            AddStorageTile(PanelStorage, "Total Database Size", "248 MB", "&#x1F4BE;");
            AddStorageTile(PanelStorage, "Largest Database", "shop.db  ·  98 MB", "&#x1F4C8;");
            AddStorageTile(PanelStorage, "Backup Files", "7 backups", "&#x1F4CB;");
        }

        /// <summary>Appends a single storage info tile to the given panel.</summary>
        private void AddStorageTile(StackPanel parent,
                                     string label, string value, string icon)
        {
            var tile = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 10),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)),
                BorderThickness = new Thickness(1)
            };

            var sp = new StackPanel();

            sp.Children.Add(new TextBlock
            {
                Text = value,
                Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0x7A, 0xCC)),
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Segoe UI")
            });

            sp.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
                FontSize = 11,
                FontFamily = new FontFamily("Segoe UI"),
                Margin = new Thickness(0, 2, 0, 0)
            });

            tile.Child = sp;
            parent.Children.Add(tile);
        }

        // ════════════════════════════════════════════════════════
        //  FOOTER CLOCK
        // ════════════════════════════════════════════════════════

        /// <summary>Updates the footer timestamp on every timer tick.</summary>
        private void UpdateFooterClock()
        {
            TxtFooterTime.Text = DateTime.Now.ToString("dddd, MMMM dd yyyy   HH:mm:ss");
        }
    }
}