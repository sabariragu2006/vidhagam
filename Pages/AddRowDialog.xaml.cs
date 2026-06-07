using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DatabaseManager.Pages
{
    public partial class AddRowDialog : Window
    {
        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();
        private readonly List<DatabaseExplorer.ColumnMeta> _columns;

        public AddRowDialog(string tableName, List<DatabaseExplorer.ColumnMeta> columns)
        {
            InitializeComponent();
            _columns = columns;
            TxtTableName.Text = tableName;
            BuildInputs(); // ✅ Call with no arguments
        }

        // ✅ FIXED: Removed parameter, use _columns field instead
        public void BuildInputs()
        {
            PanelInputs.Children.Clear();

            foreach (var col in _columns) // ✅ Use _columns field
            {
                // Label
                var label = new TextBlock
                {
                    Text = col.Name, // ✅ Use col.Name
                    Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
                    FontSize = 11,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 0, 4)
                };

                // Input
                var input = new TextBox
                {
                    Tag = col.Name, // ✅ Store column name as Tag
                    Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x30)),
                    Foreground = Brushes.White,
                    CaretBrush = Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 7, 10, 7),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 12,
                    Height = 34,
                    Margin = new Thickness(0, 0, 0, 14)
                };

                PanelInputs.Children.Add(label);
                PanelInputs.Children.Add(input);
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            // Collect values from inputs
            // Since we're using StackPanel with alternating TextBlock/TextBox:
            for (int i = 0; i < PanelInputs.Children.Count; i += 2)
            {
                if (i + 1 < PanelInputs.Children.Count &&
                    PanelInputs.Children[i] is TextBlock label &&
                    PanelInputs.Children[i + 1] is TextBox input)
                {
                    string columnName = label.Text;
                    Values[columnName] = input.Text;
                }
            }

            DialogResult = true;
            Close();
        }
    }
} 