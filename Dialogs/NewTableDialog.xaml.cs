using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace DatabaseManager.Dialogs
{
    public partial class NewTableDialog : Window
    {
        public string GeneratedSql { get; private set; }
        public ObservableCollection<ColumnDef> Columns { get; set; }

        public NewTableDialog()
        {
            InitializeComponent();
            Columns = new ObservableCollection<ColumnDef>();
            DgColumns.ItemsSource = Columns;

            // Add one default column (id)
            Columns.Add(new ColumnDef { Name = "id", Type = "INTEGER", IsPk = true, IsNotNull = true });
        }

        private void BtnAddColumn_Click(object sender, RoutedEventArgs e)
        {
            Columns.Add(new ColumnDef { Name = "new_column", Type = "TEXT", IsPk = false, IsNotNull = false });
        }

        private void BtnRemoveColumn_Click(object sender, RoutedEventArgs e)
        {
            if (DgColumns.SelectedItem is ColumnDef col)
            {
                Columns.Remove(col);
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void BtnCreate_Click(object sender, RoutedEventArgs e)
        {
            string tableName = TxtTableName.Text.Trim();
            if (string.IsNullOrEmpty(tableName))
            {
                MessageBox.Show("Please enter a table name.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (Columns.Count == 0)
            {
                MessageBox.Show("Please add at least one column.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Generate SQL
            string colsSql = string.Join(",\n    ", Columns.Select(c => c.ToSql()));
            GeneratedSql = $"CREATE TABLE [{tableName}] (\n    {colsSql}\n);";

            DialogResult = true;
            Close();
        }
    }

    public class ColumnDef
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public bool IsPk { get; set; }
        public bool IsNotNull { get; set; }

        public string ToSql()
        {
            string sql = $"[{Name}] {Type}";
            if (IsPk) sql += " PRIMARY KEY";
            if (IsNotNull) sql += " NOT NULL";
            return sql;
        }
    }
} 