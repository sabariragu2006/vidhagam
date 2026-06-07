using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DatabaseManager.Pages
{
    public partial class ERDiagramHistory : UserControl
    {
        public event EventHandler BackRequested;

        private List<ExportEntry> _allEntries = new List<ExportEntry>();
        private List<ExportEntry> _filtered = new List<ExportEntry>();
        private ExportEntry _modalEntry;

        private readonly DispatcherTimer _confirmTimer;
        private readonly DispatcherTimer _searchDebounce;

        public static string ExportFolder
        {
            get
            {
                var path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "DatabaseManager", "ER Exports");
                try { Directory.CreateDirectory(path); } catch { }
                return path;
            }
        }

        public ERDiagramHistory()
        {
            InitializeComponent();

            _confirmTimer = new DispatcherTimer
            { Interval = TimeSpan.FromSeconds(2) };
            _confirmTimer.Tick += (s, e) =>
            {
                TxtStatus.Text = "History";
                _confirmTimer.Stop();
            };

            _searchDebounce = new DispatcherTimer
            { Interval = TimeSpan.FromMilliseconds(200) };
            _searchDebounce.Tick += (s, e) =>
            {
                _searchDebounce.Stop();
                ApplyFilter();
            };

            Loaded += (s, e) => LoadHistory();
        }

        // ── Load ─────────────────────────────────────────────

        private void LoadHistory()
        {
            _allEntries.Clear();

            if (Directory.Exists(ExportFolder))
            {
                foreach (var file in Directory.GetFiles(ExportFolder, "*.png"))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        _allEntries.Add(new ExportEntry
                        {
                            FilePath = file,
                            FileName = fi.Name,
                            CreatedAt = fi.CreationTime,
                            FileSize = fi.Length
                        });
                    }
                    catch { }
                }
                _allEntries = _allEntries
                    .OrderByDescending(e => e.CreatedAt)
                    .ToList();
            }

            ApplyFilter();
            SetStatus($"✔ Loaded — {_allEntries.Count} export{(_allEntries.Count != 1 ? "s" : "")}");
        }

        // ── Filter ───────────────────────────────────────────

        private void ApplyFilter()
        {
            string q = TxtSearch.Text?.Trim().ToLowerInvariant() ?? "";
            _filtered = string.IsNullOrEmpty(q)
                ? new List<ExportEntry>(_allEntries)
                : _allEntries
                    .Where(e => e.FileName.ToLowerInvariant().Contains(q))
                    .ToList();

            RenderList();
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            TxtSearchHint.Visibility = string.IsNullOrEmpty(TxtSearch.Text)
                ? Visibility.Visible : Visibility.Collapsed;
            _searchDebounce.Stop();
            _searchDebounce.Start();
        }

        // ── Render ───────────────────────────────────────────

        private void RenderList()
        {
            ContentPanel.Children.Clear();

            PanelEmpty.Visibility = _filtered.Count == 0
                ? Visibility.Visible : Visibility.Collapsed;

            TxtCount.Text = _filtered.Count == _allEntries.Count
                ? $"{_allEntries.Count} export{(_allEntries.Count != 1 ? "s" : "")}"
                : $"{_filtered.Count} of {_allEntries.Count}";

            TxtStatusBar.Text = $"{_filtered.Count} export{(_filtered.Count != 1 ? "s" : "")} shown";
            TxtStatusRight.Text = ExportFolder;

            foreach (var entry in _filtered)
                ContentPanel.Children.Add(BuildCard(entry));
        }

        // ── Card ─────────────────────────────────────────────

        private UIElement BuildCard(ExportEntry entry)
        {
            var card = new Border
            {
                Style = (Style)FindResource("CardBorder")
            };

            // Hover effect via code
            card.MouseEnter += (s, e) =>
            {
                card.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x7A, 0xCC));
                card.Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2E));
            };
            card.MouseLeave += (s, e) =>
            {
                card.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46));
                card.Background = new SolidColorBrush(Color.FromRgb(0x25, 0x25, 0x26));
            };

            var outer = new Grid { Margin = new Thickness(12, 10, 12, 10) };
            outer.ColumnDefinitions.Add(new ColumnDefinition
            { Width = new GridLength(44) });
            outer.ColumnDefinitions.Add(new ColumnDefinition
            { Width = new GridLength(1, GridUnitType.Star) });
            outer.ColumnDefinitions.Add(new ColumnDefinition
            { Width = GridLength.Auto });

            // Thumbnail
            var thumbBorder = new Border
            {
                Width = 44,
                Height = 36,
                Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                ClipToBounds = true
            };
            try
            {
                var thumb = new Image
                {
                    Source = LoadBitmapThumbnail(entry.FilePath, 88),
                    Stretch = Stretch.UniformToFill,
                };
                thumbBorder.Child = thumb;
            }
            catch
            {
                thumbBorder.Child = new TextBlock
                {
                    Text = "🖼",
                    FontSize = 18,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            Grid.SetColumn(thumbBorder, 0);

            // Info
            var info = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 8, 0)
            };
            info.Children.Add(new TextBlock
            {
                Text = Path.GetFileNameWithoutExtension(entry.FileName),
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            info.Children.Add(new TextBlock
            {
                Text = $"{entry.CreatedAt:MMM dd, yyyy  •  HH:mm}  •  {FormatSize(entry.FileSize)}",
                Foreground = new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(info, 1);

            // Actions
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var btnPreview = new Button
            {
                Style = (Style)FindResource("IconBtn"),
                Content = "🔍",
                ToolTip = "Preview"
            };
            btnPreview.Click += (s, e) =>
            {
                e.Handled = true;
                OpenModal(entry);
            };

            var btnExplorer = new Button
            {
                Style = (Style)FindResource("IconBtn"),
                Content = "📂",
                ToolTip = "Show in Explorer",
                Margin = new Thickness(4, 0, 0, 0)
            };
            btnExplorer.Click += (s, e) =>
            {
                e.Handled = true;
                OpenInExplorer(entry.FilePath);
            };

            var btnDelete = new Button
            {
                Style = (Style)FindResource("DangerIconBtn"),
                Content = "🗑",
                ToolTip = "Delete",
                Margin = new Thickness(4, 0, 0, 0)
            };
            btnDelete.Click += (s, e) =>
            {
                e.Handled = true;
                DeleteEntry(entry);
            };

            actions.Children.Add(btnPreview);
            actions.Children.Add(btnExplorer);
            actions.Children.Add(btnDelete);
            Grid.SetColumn(actions, 2);

            outer.Children.Add(thumbBorder);
            outer.Children.Add(info);
            outer.Children.Add(actions);
            card.Child = outer;

            // Click card → open modal
            card.MouseLeftButtonUp += (s, e) => OpenModal(entry);
            return card;
        }

        // ── Modal ────────────────────────────────────────────

        private void OpenModal(ExportEntry entry)
        {
            _modalEntry = entry;

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(entry.FilePath);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                ImgPreview.Source = bmp;
            }
            catch
            {
                ImgPreview.Source = null;
            }

            TxtModalTitle.Text =
                Path.GetFileNameWithoutExtension(entry.FileName);
            TxtModalMeta.Text =
                $"{entry.CreatedAt:MMM dd, yyyy  HH:mm}  •  {FormatSize(entry.FileSize)}  •  {entry.FilePath}";

            ModalOverlay.Visibility = Visibility.Visible;
        }

        private void CloseModal()
        {
            ModalOverlay.Visibility = Visibility.Collapsed;
            ImgPreview.Source = null;
            _modalEntry = null;
        }

        private void BtnModalClose_Click(object sender, RoutedEventArgs e)
            => CloseModal();

        private void ModalBackdrop_Click(object sender, MouseButtonEventArgs e)
            => CloseModal();

        private void BtnModalOpenExplorer_Click(object sender, RoutedEventArgs e)
        {
            if (_modalEntry != null) OpenInExplorer(_modalEntry.FilePath);
        }

        private void BtnModalDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_modalEntry == null) return;
            var entry = _modalEntry;
            CloseModal();
            DeleteEntry(entry);
        }

        // ── Toolbar buttons ──────────────────────────────────

        private void BtnBack_Click(object sender, RoutedEventArgs e)
            => BackRequested?.Invoke(this, EventArgs.Empty);

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadHistory();
            SetStatus("✔ Refreshed");
        }

        private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(ExportFolder);
                Process.Start("explorer.exe", ExportFolder);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open folder: " + ex.Message);
            }
        }

        // ── Helpers ──────────────────────────────────────────

        private void DeleteEntry(ExportEntry entry)
        {
            if (MessageBox.Show(
                    $"Delete \"{entry.FileName}\"?", "Confirm Delete",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning)
                != MessageBoxResult.Yes) return;

            try
            {
                if (File.Exists(entry.FilePath))
                    File.Delete(entry.FilePath);
                LoadHistory();
                SetStatus("✔ Deleted");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error: " + ex.Message);
            }
        }

        private static void OpenInExplorer(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                    Process.Start("explorer.exe", $"/select,\"{filePath}\"");
                else if (Directory.Exists(Path.GetDirectoryName(filePath)))
                    Process.Start("explorer.exe", Path.GetDirectoryName(filePath));
            }
            catch { }
        }

        private void SetStatus(string msg)
        {
            TxtStatus.Text = msg;
            _confirmTimer.Stop();
            _confirmTimer.Start();
        }

        private static BitmapSource LoadBitmapThumbnail(string path, int decodeWidth)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path);
            bmp.DecodePixelWidth = decodeWidth;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
            return $"{bytes / (1024.0 * 1024):0.00} MB";
        }

        // ── Model ────────────────────────────────────────────

        private class ExportEntry
        {
            public string FilePath { get; set; }
            public string FileName { get; set; }
            public DateTime CreatedAt { get; set; }
            public long FileSize { get; set; }
        }
    }
}