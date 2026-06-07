using DatabaseManager.Core;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DatabaseManager.Pages
{
    public partial class ERDiagramView : UserControl
    {
        // ── State ─────────────────────────────────────────────
        private DbSession _selectedSession;
        public event EventHandler BackRequested;
        private readonly DispatcherTimer _copyConfirmTimer;

        // ── Layout constants ──────────────────────────────────
        private const double TableWidth = 200;
        private const double HeaderHeight = 36;
        private const double RowHeight = 24;
        private const double ColGap = 60;
        private const double RowGap = 40;
        private const double CanvasPadding = 40;

        // ── Colors ────────────────────────────────────────────
        private static readonly Color HeaderBg = Color.FromRgb(0x00, 0x7A, 0xCC);
        private static readonly Color HeaderText = Colors.White;
        private static readonly Color PkRowBg = Color.FromRgb(0x1E, 0x3A, 0x2A);
        private static readonly Color PkText = Color.FromRgb(0xFF, 0xC6, 0x6D);
        private static readonly Color FkRowBg = Color.FromRgb(0x1A, 0x2E, 0x3A);
        private static readonly Color FkText = Color.FromRgb(0x4E, 0xC9, 0xB0);
        private static readonly Color NormalRowBg = Color.FromRgb(0x2D, 0x2D, 0x30);
        private static readonly Color NormalRowBg2 = Color.FromRgb(0x25, 0x25, 0x26);
        private static readonly Color NormalText = Color.FromRgb(0xCC, 0xCC, 0xCC);
        private static readonly Color TypeText = Color.FromRgb(0x77, 0x77, 0x77);
        private static readonly Color BorderCol = Color.FromRgb(0x3F, 0x3F, 0x46);
        private static readonly Color RelationLine = Color.FromRgb(0xF1, 0xA2, 0x3A);
        private static readonly Color CanvasBg = Color.FromRgb(0x1A, 0x1A, 0x1C);

        // ── Table position map (for drawing relations) ────────
        private readonly Dictionary<string, Rect> _tableBounds
            = new Dictionary<string, Rect>();

        // ─────────────────────────────────────────────────────
        //  Constructor
        // ─────────────────────────────────────────────────────

        public ERDiagramView()
        {
            InitializeComponent();
            _copyConfirmTimer = new DispatcherTimer
            { Interval = TimeSpan.FromSeconds(2) };
            _copyConfirmTimer.Tick += (s, e) =>
            {
                TxtCopyConfirm.Text = "";
                _copyConfirmTimer.Stop();
            };

            Loaded += ERDiagramView_Loaded;
            AppDatabase.SessionAdded += OnSessionAdded;
            AppDatabase.SessionRemoved += OnSessionRemoved;
            AppDatabase.SessionsChanged += OnSessionsChanged;
        }

        // ─────────────────────────────────────────────────────
        //  AppDatabase event handlers
        // ─────────────────────────────────────────────────────

        private void ERDiagramView_Loaded(object sender, RoutedEventArgs e)
            => RefreshSidebar();

        private void OnSessionAdded(DbSession session)
            => Dispatcher.BeginInvoke(new Action(RefreshSidebar));

        private void OnSessionRemoved(DbSession session)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_selectedSession?.FilePath == session.FilePath)
                {
                    _selectedSession = null;
                    ShowEmptyState();
                    TxtStatus.Text = "Select a database and click Generate.";
                }
                RefreshSidebar();
            }));
        }

        private void OnSessionsChanged()
            => Dispatcher.BeginInvoke(new Action(RefreshSidebar));

        // ─────────────────────────────────────────────────────
        //  Sidebar
        // ─────────────────────────────────────────────────────

        private void RefreshSidebar()
        {
            DbTree.Items.Clear();
            foreach (var session in AppDatabase.OpenSessions)
            {
                var dbNode = new TreeViewItem
                {
                    Header = BuildDbHeader(session),
                    Tag = session,
                    IsExpanded = true
                };

                if (session.IsConnected)
                {
                    foreach (var tbl in session.Tables)
                        dbNode.Items.Add(new TreeViewItem
                        { Header = BuildTableHeader(tbl), Tag = tbl });
                }
                else
                {
                    dbNode.Items.Add(new TreeViewItem
                    {
                        Header = new TextBlock
                        {
                            Text = "Not connected",
                            Foreground = new SolidColorBrush(Color.FromRgb(0xF1, 0x4C, 0x4C)),
                            FontSize = 11,
                            FontFamily = new FontFamily("Segoe UI"),
                            FontStyle = FontStyles.Italic
                        }
                    });
                }
                DbTree.Items.Add(dbNode);
            }

            int count = AppDatabase.OpenSessions.Count;
            TxtStatusLeft.Text =
                $"ER Diagram — {count} database{(count != 1 ? "s" : "")} open";
        }

        private static UIElement BuildDbHeader(DbSession session)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                Text = "🗄",
                FontSize = 13,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = session.FileName,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC6, 0x6D)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            int tc = session.IsConnected ? session.Tables.Count : 0;
            sp.Children.Add(new TextBlock
            {
                Text = $" ({tc})",
                Foreground = new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            });
            return sp;
        }

        private static UIElement BuildTableHeader(TableInfo tbl)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                Text = "📋",
                FontSize = 12,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = tbl.Name,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = $" {tbl.ColumnCount} cols",
                Foreground = new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center
            });
            return sp;
        }

        // ─────────────────────────────────────────────────────
        //  Tree selection
        // ─────────────────────────────────────────────────────

        private void DbTree_SelectedItemChanged(object sender,
            RoutedPropertyChangedEventArgs<object> e)
        {
            var node = DbTree.SelectedItem as TreeViewItem;
            if (node == null) return;

            if (node.Tag is DbSession session)
            {
                _selectedSession = session;
                TxtStatus.Text = session.FileName;
                TxtStatusLeft.Text = $"ER Diagram — {session.FileName}";
                ShowPropertiesForSession(session);
            }
            else if (node.Tag is TableInfo tbl)
            {
                var parentNode = node.Parent as TreeViewItem;
                if (parentNode != null && parentNode.Tag is DbSession parentSession)
                {
                    _selectedSession = parentSession;
                    TxtStatus.Text = parentSession.FileName;
                }
                ShowProperties(tbl);
            }
        }

        // ─────────────────────────────────────────────────────
        //  Toolbar buttons
        // ─────────────────────────────────────────────────────

        private void BtnExpandAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (TreeViewItem item in DbTree.Items) item.IsExpanded = true;
        }

        private void BtnCollapseAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (TreeViewItem item in DbTree.Items) item.IsExpanded = false;
        }

        private void BtnBack_Click(object sender, RoutedEventArgs e)
            => BackRequested?.Invoke(this, EventArgs.Empty);

        private void BtnGenerate_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedSession == null || !_selectedSession.IsConnected)
            {
                var fallback = AppDatabase.OpenSessions
                    .FirstOrDefault(s => s.IsConnected);
                if (fallback == null)
                {
                    MessageBox.Show(
                        "Please select a connected database from the sidebar first.",
                        "ER Diagram", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _selectedSession = fallback;
            }

            try { BuildVisualDiagram(); }
            catch (Exception ex)
            {
                MessageBox.Show("Error: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnClearDiagram_Click(object sender, RoutedEventArgs e)
        {
            DiagramCanvas.Children.Clear();
            _tableBounds.Clear();
            ShowEmptyState();
            TxtStatusRight.Text = "0 tables";
            TxtStatus.Text = "Select a database and click Generate.";
        }

        // ─────────────────────────────────────────────────────
        //  EXPORT PNG
        // ─────────────────────────────────────────────────────

        private void BtnExportPng_Click(object sender, RoutedEventArgs e)
        {
            if (DiagramCanvas.Children.Count == 0)
            {
                MessageBox.Show("Generate a diagram first.", "Export PNG",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // ✅ Build a default filename
            string baseName = _selectedSession != null
                ? System.IO.Path.GetFileNameWithoutExtension(_selectedSession.FilePath) + "_er_diagram"
                : "er_diagram";

            var dlg = new SaveFileDialog
            {
                Title = "Export ER Diagram as PNG",
                Filter = "PNG Image (*.png)|*.png",
                DefaultExt = ".png",
                OverwritePrompt = true,
                FileName = baseName,
                // ✅ Default the dialog to the history export folder
                InitialDirectory = ERDiagramHistory.ExportFolder
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                DiagramCanvas.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                DiagramCanvas.Arrange(new Rect(DiagramCanvas.DesiredSize));
                DiagramCanvas.UpdateLayout();

                double canvasW = DiagramCanvas.Width;
                double canvasH = DiagramCanvas.Height;
                const double dpi = 192;
                double scale = dpi / 96.0;

                var rtb = new RenderTargetBitmap(
                    (int)(canvasW * scale),
                    (int)(canvasH * scale),
                    dpi, dpi,
                    PixelFormats.Pbgra32);
                rtb.Render(DiagramCanvas);

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(rtb));

                // ✅ Save to user-chosen path (which defaults to ExportFolder)
                using (var fs = new FileStream(dlg.FileName, FileMode.Create))
                    encoder.Save(fs);

                // ✅ Also copy to ExportFolder if user saved elsewhere
                string exportFolder = ERDiagramHistory.ExportFolder;
                string historyPath = System.IO.Path.Combine(
                    exportFolder,
                    System.IO.Path.GetFileName(dlg.FileName));

                if (!string.Equals(dlg.FileName, historyPath,
                        StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(dlg.FileName, historyPath, overwrite: true);
                }

                TxtCopyConfirm.Text = "✔ Saved!";
                _copyConfirmTimer.Stop();
                _copyConfirmTimer.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Export error: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }        //  BUILD VISUAL ER DIAGRAM
        // ─────────────────────────────────────────────────────

        private void BuildVisualDiagram()
        {
            if (_selectedSession == null || !_selectedSession.IsConnected) return;

            var tables = _selectedSession.Tables;
            if (tables.Count == 0)
            {
                MessageBox.Show("No tables found.", "ER Diagram",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            DiagramCanvas.Children.Clear();
            _tableBounds.Clear();

            // ── Layout: arrange tables in a grid ──────────────
            int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(tables.Count)));
            double x = CanvasPadding;
            double y = CanvasPadding;
            double maxRowH = 0;

            for (int i = 0; i < tables.Count; i++)
            {
                var tbl = tables[i];
                double tblH = HeaderHeight + tbl.ColumnCount * RowHeight + 2;

                DrawTable(tbl, x, y);
                _tableBounds[tbl.Name] = new Rect(x, y, TableWidth, tblH);
                maxRowH = Math.Max(maxRowH, tblH);

                if ((i + 1) % cols == 0)
                {
                    x = CanvasPadding;
                    y += maxRowH + RowGap;
                    maxRowH = 0;
                }
                else
                {
                    x += TableWidth + ColGap;
                }
            }

            // ── Compute canvas size ───────────────────────────
            double totalW = cols * TableWidth + (cols - 1) * ColGap + CanvasPadding * 2;
            int rows = (int)Math.Ceiling((double)tables.Count / cols);
            double avgH = tables.Average(t =>
                HeaderHeight + t.ColumnCount * RowHeight + 2);
            double totalH = rows * avgH + (rows - 1) * RowGap + CanvasPadding * 2;

            DiagramCanvas.Width = Math.Max(totalW, 600);
            DiagramCanvas.Height = Math.Max(totalH, 400);

            // ── Draw FK relations AFTER all tables placed ─────
            DrawRelations();

            // ── Show canvas ───────────────────────────────────
            PanelEmptyState.Visibility = Visibility.Collapsed;
            DiagramScroll.Visibility = Visibility.Visible;

            TxtStatus.Text = $"{_selectedSession.FileName} — {tables.Count} tables";
            TxtStatusLeft.Text = $"ER Diagram — {_selectedSession.FileName}";
            TxtStatusRight.Text =
                $"{tables.Count} table{(tables.Count != 1 ? "s" : "")}";
        }

        // ─────────────────────────────────────────────────────
        //  Draw a single table card
        // ─────────────────────────────────────────────────────

        private void DrawTable(TableInfo tbl, double x, double y)
        {
            double tblH = HeaderHeight + tbl.ColumnCount * RowHeight + 2;

            // ── Outer shadow / glow effect ────────────────────
            var shadow = new Rectangle
            {
                Width = TableWidth + 4,
                Height = tblH + 4,
                RadiusX = 8,
                RadiusY = 8,
                Fill = new SolidColorBrush(Color.FromArgb(60, 0, 122, 204)),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(shadow, x - 2);
            Canvas.SetTop(shadow, y - 2);
            DiagramCanvas.Children.Add(shadow);

            // ── Header ────────────────────────────────────────
            var header = new Border
            {
                Width = TableWidth,
                Height = HeaderHeight,
                Background = new SolidColorBrush(HeaderBg),
                CornerRadius = new CornerRadius(6, 6, 0, 0)
            };
            var headerContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 6, 0)
            };
            headerContent.Children.Add(new TextBlock
            {
                Text = "🗃",
                FontSize = 13,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            headerContent.Children.Add(new TextBlock
            {
                Text = tbl.Name,
                Foreground = new SolidColorBrush(HeaderText),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = TableWidth - 50
            });
            header.Child = headerContent;
            Canvas.SetLeft(header, x);
            Canvas.SetTop(header, y);
            DiagramCanvas.Children.Add(header);

            // ── Column rows ───────────────────────────────────
            // Try to get detailed columns from AppDatabase; fall back to summary
            var detailCols = TryGetDetailedColumns(tbl.Name);

            double rowY = y + HeaderHeight;

            if (detailCols != null && detailCols.Count > 0)
            {
                for (int i = 0; i < detailCols.Count; i++)
                {
                    var col = detailCols[i];
                    bool isPk = col.IsPk;
                    bool isFk = col.IsFk;
                    bool isAlt = i % 2 == 1;

                    Color bgColor = isPk ? PkRowBg
                                  : isFk ? FkRowBg
                                  : isAlt ? NormalRowBg2
                                  : NormalRowBg;

                    Color nameColor = isPk ? PkText
                                    : isFk ? FkText
                                    : NormalText;

                    var row = new Border
                    {
                        Width = TableWidth,
                        Height = RowHeight,
                        Background = new SolidColorBrush(bgColor),
                        BorderBrush = new SolidColorBrush(BorderCol),
                        BorderThickness = new Thickness(0, 0, 0, 0.5),
                        CornerRadius = i == detailCols.Count - 1
                            ? new CornerRadius(0, 0, 6, 6)
                            : new CornerRadius(0)
                    };

                    var rowContent = new Grid { Margin = new Thickness(8, 0, 6, 0) };
                    rowContent.ColumnDefinitions.Add(new ColumnDefinition
                    { Width = new GridLength(1, GridUnitType.Star) });
                    rowContent.ColumnDefinitions.Add(new ColumnDefinition
                    { Width = GridLength.Auto });

                    // Column name with icon prefix
                    string icon = isPk ? "🔑" : isFk ? "🔗" : "  ";
                    var nameBlock = new TextBlock
                    {
                        Text = $"{icon} {col.Name}",
                        Foreground = new SolidColorBrush(nameColor),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    Grid.SetColumn(nameBlock, 0);

                    // Type badge
                    var typeBadge = new Border
                    {
                        Background = new SolidColorBrush(
                            Color.FromArgb(80, 0x3F, 0x3F, 0x46)),
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(4, 1, 4, 1),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(4, 0, 0, 0)
                    };
                    typeBadge.Child = new TextBlock
                    {
                        Text = col.Type,
                        Foreground = new SolidColorBrush(TypeText),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 10
                    };
                    Grid.SetColumn(typeBadge, 1);

                    rowContent.Children.Add(nameBlock);
                    rowContent.Children.Add(typeBadge);
                    row.Child = rowContent;

                    Canvas.SetLeft(row, x);
                    Canvas.SetTop(row, rowY);
                    DiagramCanvas.Children.Add(row);
                    rowY += RowHeight;
                }
            }
            else
            {
                // Fallback: show summary text
                var summaryRow = new Border
                {
                    Width = TableWidth,
                    Height = Math.Max(RowHeight, tbl.ColumnCount * RowHeight),
                    Background = new SolidColorBrush(NormalRowBg),
                    CornerRadius = new CornerRadius(0, 0, 6, 6)
                };
                summaryRow.Child = new TextBlock
                {
                    Text = tbl.ColumnSummary,
                    Foreground = new SolidColorBrush(NormalText),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(8, 4, 8, 4)
                };
                Canvas.SetLeft(summaryRow, x);
                Canvas.SetTop(summaryRow, rowY);
                DiagramCanvas.Children.Add(summaryRow);
            }

            // ── Outer border ──────────────────────────────────
            var border = new Border
            {
                Width = TableWidth,
                Height = tblH,
                BorderBrush = new SolidColorBrush(BorderCol),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(border, x);
            Canvas.SetTop(border, y);
            DiagramCanvas.Children.Add(border);
        }

        // ─────────────────────────────────────────────────────
        //  Draw FK relationship arrows
        // ─────────────────────────────────────────────────────

        private void DrawRelations()
        {
            if (_selectedSession == null || !_selectedSession.IsConnected) return;

            foreach (var tbl in _selectedSession.Tables)
            {
                var cols = TryGetDetailedColumns(tbl.Name);
                if (cols == null) continue;

                foreach (var col in cols.Where(c => c.IsFk && !string.IsNullOrEmpty(c.FkTable)))
                {
                    if (!_tableBounds.ContainsKey(tbl.Name) ||
                        !_tableBounds.ContainsKey(col.FkTable)) continue;

                    DrawArrow(_tableBounds[tbl.Name], _tableBounds[col.FkTable],
                              tbl.Name, col.FkTable, col.Name);
                }
            }
        }

        private void DrawArrow(Rect from, Rect to,
            string fromTable, string toTable, string colName)
        {
            // Connect right or left edge depending on relative position
            double x1, y1, x2, y2;
            bool fromRight = to.X > from.X;

            x1 = fromRight ? from.Right : from.Left;
            y1 = from.Top + HeaderHeight / 2;
            x2 = fromRight ? to.Left : to.Right;
            y2 = to.Top + HeaderHeight / 2;

            double midX = (x1 + x2) / 2;

            // Bezier path for a curved relation line
            var path = new System.Windows.Shapes.Path
            {
                Stroke = new SolidColorBrush(RelationLine),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 4, 2 },
                Fill = Brushes.Transparent
            };

            var geom = new PathGeometry();
            var fig = new PathFigure
            { StartPoint = new Point(x1, y1), IsClosed = false };

            fig.Segments.Add(new BezierSegment(
                new Point(midX, y1),
                new Point(midX, y2),
                new Point(x2, y2),
                true));

            geom.Figures.Add(fig);
            path.Data = geom;

            // Arrowhead
            double angle = Math.Atan2(y2 - y1, x2 - x1) * 180 / Math.PI;
            var arrowHead = new Polygon
            {
                Fill = new SolidColorBrush(RelationLine),
                Points = new PointCollection
                {
                    new Point(0, 0),
                    new Point(-10, -4),
                    new Point(-10, 4)
                },
                RenderTransform = new RotateTransform(angle),
                RenderTransformOrigin = new Point(0, 0)
            };
            Canvas.SetLeft(arrowHead, x2);
            Canvas.SetTop(arrowHead, y2);

            // Relation label
            var label = new TextBlock
            {
                Text = colName,
                Foreground = new SolidColorBrush(RelationLine),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9,
                Background = new SolidColorBrush(CanvasBg),
                Padding = new Thickness(2, 0, 2, 0)
            };
            Canvas.SetLeft(label, midX - 20);
            Canvas.SetTop(label, Math.Min(y1, y2) - 14);

            // Z-order: lines behind tables
            DiagramCanvas.Children.Insert(0, path);
            DiagramCanvas.Children.Insert(0, arrowHead);
            DiagramCanvas.Children.Add(label);
        }

        // ─────────────────────────────────────────────────────
        //  Get detailed column info from the active session
        // ─────────────────────────────────────────────────────

        private List<ColumnDetail> TryGetDetailedColumns(string tableName)
        {
            try
            {
                if (_selectedSession == null || !_selectedSession.IsConnected)
                    return null;

                var result = new List<ColumnDetail>();
                var fkSet = new HashSet<string>();

                // Get FK columns first
                using (var cmd = _selectedSession.Connection.CreateCommand())
                {
                    cmd.CommandText = $"PRAGMA foreign_key_list([{tableName}]);";
                    using (var rdr = cmd.ExecuteReader())
                    {
                        while (rdr.Read())
                        {
                            string fromCol = rdr["from"].ToString();
                            string toTable = rdr["table"].ToString();
                            fkSet.Add(fromCol + ":::" + toTable);
                        }
                    }
                }

                using (var cmd = _selectedSession.Connection.CreateCommand())
                {
                    cmd.CommandText = $"PRAGMA table_info([{tableName}]);";
                    using (var rdr = cmd.ExecuteReader())
                    {
                        while (rdr.Read())
                        {
                            string name = rdr["name"].ToString();
                            bool isPk = Convert.ToInt32(rdr["pk"]) > 0;

                            string fkTable = null;
                            foreach (var entry in fkSet)
                            {
                                if (entry.StartsWith(name + ":::"))
                                {
                                    fkTable = entry.Substring(name.Length + 3);
                                    break;
                                }
                            }

                            result.Add(new ColumnDetail
                            {
                                Name = name,
                                Type = rdr["type"].ToString(),
                                IsPk = isPk,
                                IsFk = fkTable != null,
                                FkTable = fkTable
                            });
                        }
                    }
                }

                return result;
            }
            catch { return null; }
        }

        // ─────────────────────────────────────────────────────
        //  Properties panel
        // ─────────────────────────────────────────────────────

        private void ShowEmptyState()
        {
            PanelEmptyState.Visibility = Visibility.Visible;
            DiagramScroll.Visibility = Visibility.Collapsed;
        }

        private void ShowPropertiesForSession(DbSession session)
        {
            PanelProperties.Children.Clear();
            AddPropLabel("Database", session.FileName, "#FFC66D");
            AddPropLabel("Tables",
                session.IsConnected ? session.Tables.Count.ToString() : "—", null);
            AddPropLabel("Status",
                session.IsConnected ? "Connected" : "Disconnected",
                session.IsConnected ? "#4EC94E" : "#F14C4C");
        }

        private void ShowProperties(TableInfo tbl)
        {
            PanelProperties.Children.Clear();
            AddPropLabel("Table", tbl.Name, "#007ACC");
            AddPropLabel("Columns", tbl.ColumnCount.ToString(), null);
            AddPropLabel("Rows", tbl.RowCount >= 0 ? tbl.RowCount.ToString() : "—", null);
            AddPropLabel("Indexes", tbl.IndexCount.ToString(), null);

            PanelProperties.Children.Add(new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Margin = new Thickness(0, 8, 0, 8)
            });
            PanelProperties.Children.Add(new TextBlock
            {
                Text = "COLUMN SUMMARY",
                Foreground = new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77)),
                FontSize = 9,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI"),
                Margin = new Thickness(0, 0, 0, 6)
            });
            PanelProperties.Children.Add(new TextBlock
            {
                Text = tbl.ColumnSummary,
                Foreground = Brushes.White,
                FontSize = 11,
                FontFamily = new FontFamily("Segoe UI"),
                TextWrapping = TextWrapping.Wrap
            });
        }

        private void AddPropLabel(string key, string value, string valueColor)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 3, 0, 3)
            };
            row.Children.Add(new TextBlock
            {
                Text = key + ": ",
                Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
                FontSize = 11,
                FontFamily = new FontFamily("Segoe UI")
            });
            var vc = valueColor != null
                ? (Color)ColorConverter.ConvertFromString(valueColor)
                : Colors.White;
            row.Children.Add(new TextBlock
            {
                Text = value,
                Foreground = new SolidColorBrush(vc),
                FontSize = 11,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold
            });
            PanelProperties.Children.Add(row);
        }

        // ─────────────────────────────────────────────────────
        //  Inner model
        // ─────────────────────────────────────────────────────

        private class ColumnDetail
        {
            public string Name { get; set; }
            public string Type { get; set; }
            public bool IsPk { get; set; }
            public bool IsFk { get; set; }
            public string FkTable { get; set; }
        }
    }
} 