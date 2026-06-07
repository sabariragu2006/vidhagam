// ============================================================
//  Sidebar.xaml.cs
//  Code-behind for the DatabaseManager sidebar navigation control.
//  Target Framework: .NET Framework 4.7.2
//
//  Key changes from .NET 8 version:
//    - Replaced Action<string>? (nullable) with plain Action<string>
//      and added null-guard helper for safe invocation.
//    - Replaced C# 8+ switch expression with classic switch statement
//      (switch expressions require C# 8 / .NET Core 3+).
//    - Replaced 'is not null' pattern with != null  (C# 6 compatible).
//    - Removed target-typed new() expressions; explicit types used.
// ============================================================

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DatabaseManager.Controls
{
    public partial class Sidebar : UserControl
    {
        // ────────────────────────────────────────────────────────
        //  PUBLIC EVENT
        //  The host window subscribes to this and reacts by
        //  showing the appropriate page / view.
        //  Parameter: page-name string (see Pages class below).
        // ────────────────────────────────────────────────────────

        /// <summary>
        /// Raised whenever the user clicks a navigation item.
        /// The string argument is a page-name identifier.
        /// </summary>
        public event Action<string> NavigationRequested;

        // ────────────────────────────────────────────────────────
        //  PAGE NAME CONSTANTS
        //  Centralised strings prevent typos across the codebase.
        // ────────────────────────────────────────────────────────
        public static class Pages
        {
            public const string Dashboard = "Dashboard";
            public const string DatabaseExplorer = "DatabaseExplorer";
            public const string DataViewer = "DataViewer";
            public const string SqlWorkspace = "SqlWorkspace";
            public const string ErDiagram = "ErDiagram";
            public const string ImportExport = "ImportExport";
            public const string AiAssistant = "AiAssistant";
            public const string Settings = "Settings";
        }

        // ────────────────────────────────────────────────────────
        //  BRUSHES  (match XAML resource colour values)
        // ────────────────────────────────────────────────────────
        private static readonly SolidColorBrush SelectedBrush =
            new SolidColorBrush((Color)ColorConverter.ConvertFromString("#007ACC"));

        private static readonly SolidColorBrush TransparentBrush =
            new SolidColorBrush(Colors.Transparent);

        // Tracks the currently active button so it can be reset later.
        private Button _activeButton;

        // ────────────────────────────────────────────────────────
        //  CONSTRUCTOR
        // ────────────────────────────────────────────────────────
        public Sidebar()
        {
            InitializeComponent();

            // Highlight Dashboard as the default active item
            // once the visual tree is fully loaded.
            Loaded += Sidebar_Loaded;
        }

        private void Sidebar_Loaded(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnDashboard);
        }

        // ════════════════════════════════════════════════════════
        //  NAVIGATION BUTTON CLICK HANDLERS
        //  Each handler:
        //    1. Updates the selected visual state.
        //    2. Fires NavigationRequested with the page name.
        // ════════════════════════════════════════════════════════

        private void BtnDashboard_Click(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnDashboard);
            RaiseNavigationRequested(Pages.Dashboard);
        }

        private void BtnDatabaseExplorer_Click(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnDatabaseExplorer);
            RaiseNavigationRequested(Pages.DatabaseExplorer);
        }

        private void BtnDataViewer_Click(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnDataViewer);
            RaiseNavigationRequested(Pages.DataViewer);
        }

        private void BtnSqlWorkspace_Click(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnSqlWorkspace);
            RaiseNavigationRequested(Pages.SqlWorkspace);
        }

        private void BtnErDiagram_Click(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnErDiagram);
            RaiseNavigationRequested(Pages.ErDiagram);
        }

        private void BtnImportExport_Click(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnImportExport);
            RaiseNavigationRequested(Pages.ImportExport);
        }

        private void BtnAiAssistant_Click(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnAiAssistant);
            RaiseNavigationRequested(Pages.AiAssistant);
        }

        private void BtnSettings_Click(object sender, RoutedEventArgs e)
        {
            SetActiveButton(BtnSettings);
            RaiseNavigationRequested(Pages.Settings);
        }

        // ════════════════════════════════════════════════════════
        //  ACTIVE STATE MANAGEMENT
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Marks <paramref name="button"/> as the currently active
        /// navigation item by applying the selected background colour.
        /// All other buttons are returned to their default state first.
        /// </summary>
        /// <param name="button">The button to activate.</param>
        public void SetActiveButton(Button button)
        {
            ResetButtonStyles();
            button.Background = SelectedBrush;
            _activeButton = button;
        }

        /// <summary>
        /// Resets every navigation button to a transparent background,
        /// removing any previously applied selection highlight.
        /// </summary>
        public void ResetButtonStyles()
        {
            Button[] buttons = new Button[]
            {
                BtnDashboard,
                BtnDatabaseExplorer,
                BtnDataViewer,
                BtnSqlWorkspace,
                BtnErDiagram,
                BtnImportExport,
                BtnAiAssistant,
                BtnSettings
            };

            foreach (Button btn in buttons)
            {
                btn.Background = TransparentBrush;
            }

            _activeButton = null;
        }

        // ════════════════════════════════════════════════════════
        //  PUBLIC UTILITY
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Programmatically activates a navigation item by page name.
        /// Useful when the host window changes the view without a
        /// direct sidebar click (e.g. deep-link or keyboard shortcut).
        /// </summary>
        /// <param name="pageName">One of the <see cref="Pages"/> constants.</param>
        public void SetActivePage(string pageName)
        {
            Button target;

            switch (pageName)
            {
                case Pages.Dashboard: target = BtnDashboard; break;
                case Pages.DatabaseExplorer: target = BtnDatabaseExplorer; break;
                case Pages.DataViewer: target = BtnDataViewer; break;
                case Pages.SqlWorkspace: target = BtnSqlWorkspace; break;
                case Pages.ErDiagram: target = BtnErDiagram; break;
                case Pages.ImportExport: target = BtnImportExport; break;
                case Pages.AiAssistant: target = BtnAiAssistant; break;
                case Pages.Settings: target = BtnSettings; break;
                default: target = null; break;
            }

            if (target != null)
                SetActiveButton(target);
        }

        // ════════════════════════════════════════════════════════
        //  PRIVATE HELPERS
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// Null-safe wrapper around the NavigationRequested event.
        /// Captures a local copy of the delegate to avoid a race
        /// condition between the null check and the invocation.
        /// </summary>
        private void RaiseNavigationRequested(string pageName)
        {
            // Store in local variable first (thread-safety best practice).
            Action<string> handler = NavigationRequested;
            if (handler != null)
                handler(pageName);
        }
    }
}