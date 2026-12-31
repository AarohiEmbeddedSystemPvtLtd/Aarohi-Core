using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using Aarohi.Classes;
using Aarohi.SQL;
using AarohiWpfControls.Filters;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using WpfExtendedDataGrid = Aarohi.Wpf.Controls.Lib.Controls.DataGridView.ExtendedDataGrid;
using WpfExtendedDataGridView = Aarohi.Wpf.Controls.Lib.Controls.DataGridView.ExtendedDataGridView;
using WpfExtendedTextBox = AarohiWpfControls.Controls.TextBox.ExtendedTextBox;
using WinFormsExtendedDataGridView = Aarohi.Classes.ExtendedDataGridView;
using WinFormsExtendedDropDownList = Aarohi.Classes.ExtendedDropDownList;
using WinFormsExtendedTextBox = Aarohi.Classes.ExtendedTextBox;

namespace Aarohi.Wpf.Controls.TestHarness;

public enum SampleStatus
{
    Pending,
    Approved,
    Rejected,
    Archived
}

public sealed record HarnessDataContext(
    DataTable Table,
    string? SelectedColumnName,
    bool UseDataTypeFilter);

public sealed record ControlTestEntry(
    string DisplayName,
    Func<HarnessDataContext, UIElement> CreateView);

public partial class MainWindow : Window
{
    private readonly List<ControlTestEntry> _controls = new();
    private DataTable _activeTable = new();
    private bool _isInitializing = true;
    private bool _isUpdatingTables;

    public MainWindow()
    {
        InitializeComponent();
        InitializeDataSourceDefaults();
        RegisterControls();

        ControlListBox.ItemsSource = _controls;
        LoadSampleData();
        _isInitializing = false;

        if (_controls.Count > 0)
        {
            ControlListBox.SelectedIndex = 0;
        }
    }

    private void InitializeDataSourceDefaults()
    {
        SqlTypeComboBox.ItemsSource = new[]
        {
            SqlType.SqlServer,
            SqlType.Sqlite,
            SqlType.MySql,
            SqlType.PostgreSql
        };
        SqlTypeComboBox.SelectedItem = SqlType.SqlServer;

        if (DatabaseConfigurationManager.Exists)
        {
            try
            {
                DatabaseConfiguration config = DatabaseConfigurationManager.Load();
                SqlTypeComboBox.SelectedItem = config.SqlType;
                ConnectionStringTextBox.Text = config.ConnectionString;
            }
            catch
            {
                // Ignore invalid/unreadable local config in test harness.
            }
        }
    }

    /// <summary>
    /// Register any WPF (Aarohi.Wpf.Controls.Lib) or Core/WinForms (Aarohi) controls here for testing.
    /// </summary>
    private void RegisterControls()
    {
        _controls.Add(new ControlTestEntry("[WPF] ExtendedDataGridView", ctx =>
        {
            var grid = new WpfExtendedDataGridView
            {
                AutoGenerateColumns = true,
                UseDataTypeFilter = ctx.UseDataTypeFilter,
                ItemsSource = ctx.Table.DefaultView
            };
            return grid;
        }));

        _controls.Add(new ControlTestEntry("[WPF] ExtendedDataGrid", ctx =>
        {
            var grid = new WpfExtendedDataGrid();
            grid.SetDataSource(ctx.Table);
            return grid;
        }));

        _controls.Add(new ControlTestEntry("[WPF] ExtendedTextBox", ctx =>
        {
            string sampleText = GetFirstRowValue(ctx.Table, ctx.SelectedColumnName);
            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(new TextBlock
            {
                Text = $"Column '{ctx.SelectedColumnName ?? "(none)"}' first row value:",
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            });
            panel.Children.Add(new WpfExtendedTextBox
            {
                Width = 340,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                LeftText = sampleText
            });
            return panel;
        }));

        _controls.Add(new ControlTestEntry("[WPF] DateFilterControl", _ =>
            new DateFilterControl
            {
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(12)
            }));

        _controls.Add(new ControlTestEntry("[Core/WinForms] ExtendedDataGridView", ctx =>
        {
            var wfGrid = new WinFormsExtendedDataGridView(ctx.Table)
            {
                Dock = System.Windows.Forms.DockStyle.Fill
            };
            return HostWinForms(wfGrid);
        }));

        _controls.Add(new ControlTestEntry("[Core/WinForms] ExtendedDropDownList", ctx =>
        {
            var ddl = new WinFormsExtendedDropDownList
            {
                Width = 280,
                Height = 32
            };
            foreach (string val in GetDistinctColumnValues(ctx.Table, ctx.SelectedColumnName, 100))
            {
                ddl.Items.Add(val);
            }
            return HostWinForms(ddl);
        }));

        _controls.Add(new ControlTestEntry("[Core/WinForms] ExtendedTextBox", ctx =>
        {
            var tb = new WinFormsExtendedTextBox
            {
                Width = 320,
                Text = GetFirstRowValue(ctx.Table, ctx.SelectedColumnName)
            };
            return HostWinForms(tb);
        }));
    }

    private static UIElement HostWinForms(System.Windows.Forms.Control control)
    {
        return new WindowsFormsHost { Child = control };
    }

    private void LoadSampleData()
    {
        _activeTable = CreateSampleTable();
        RefreshColumnSelector();
        DataStatusText.Text = $"Sample Data ({_activeTable.Rows.Count} rows, {_activeTable.Columns.Count} columns)";
        RenderSelectedControl();
    }

    private void RefreshColumnSelector()
    {
        var colNames = _activeTable.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();
        ColumnSelectorComboBox.ItemsSource = colNames;
        if (colNames.Count > 0)
        {
            ColumnSelectorComboBox.SelectedIndex = Math.Min(1, colNames.Count - 1);
        }
    }

    private void RenderSelectedControl()
    {
        if (_isInitializing || ControlListBox.SelectedItem is not ControlTestEntry entry)
        {
            return;
        }

        if (ControlHost.Content is WindowsFormsHost oldHost)
        {
            oldHost.Dispose();
        }

        var ctx = new HarnessDataContext(
            _activeTable,
            ColumnSelectorComboBox.SelectedItem as string,
            UseDataTypeFilterCheckBox.IsChecked == true);

        try
        {
            ControlHost.Content = entry.CreateView(ctx);
        }
        catch (Exception ex)
        {
            ControlHost.Content = new TextBlock
            {
                Text = $"Failed to load '{entry.DisplayName}':\n{ex.Message}",
                TextWrapping = TextWrapping.Wrap,
                Foreground = System.Windows.Media.Brushes.Crimson,
                Margin = new Thickness(12)
            };
        }
    }

    private void ControlListBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => RenderSelectedControl();
    private void ColumnSelectorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => RenderSelectedControl();
    private void HarnessOption_Changed(object sender, RoutedEventArgs e) => RenderSelectedControl();
    private void UseSampleData_Click(object sender, RoutedEventArgs e) => LoadSampleData();

    private void ConnectDb_Click(object sender, RoutedEventArgs e)
    {
        var initialEngine = SqlTypeComboBox.SelectedItem is SqlType st ? st : SqlType.SqlServer;
        string? initialConnStr = string.IsNullOrWhiteSpace(ConnectionStringTextBox.Text)
            ? null
            : ConnectionStringTextBox.Text.Trim();

        var dlg = new DatabaseConnectionWindow(
            initialEngine: initialEngine,
            initialConnectionString: initialConnStr)
        {
            Owner = this
        };

        if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.ConnectionString))
        {
            return;
        }

        SqlTypeComboBox.SelectedItem = dlg.SelectedEngine;
        ConnectionStringTextBox.Text = dlg.ConnectionString;

        PopulateTableNamesAndLoadFirst(dlg.SelectedEngine, dlg.ConnectionString);
    }

    private void TableNameComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingTables || TableNameComboBox.SelectedItem is not string selectedTable || string.IsNullOrWhiteSpace(selectedTable))
        {
            return;
        }

        LoadSelectedTable(selectedTable);
    }

    private void PopulateTableNamesAndLoadFirst(SqlType sqlType, string connectionString)
    {
        try
        {
            List<string> tables = LoadTableNamesFromDatabase(sqlType, connectionString);
            _isUpdatingTables = true;
            try
            {
                TableNameComboBox.ItemsSource = tables;
                if (tables.Count > 0)
                {
                    TableNameComboBox.SelectedIndex = 0;
                }
                else
                {
                    TableNameComboBox.Text = string.Empty;
                }
            }
            finally
            {
                _isUpdatingTables = false;
            }

            if (tables.Count > 0)
            {
                LoadSelectedTable(tables[0]);
            }
            else
            {
                DataStatusText.Text = $"Connected ({sqlType}), but no user tables were found.";
            }
        }
        catch (Exception ex)
        {
            DataStatusText.Text = $"Connected ({sqlType}), failed to list tables: {ex.Message}";
        }
    }

    private void LoadTable_Click(object sender, RoutedEventArgs e)
    {
        string? tableName = !string.IsNullOrWhiteSpace(TableNameComboBox.Text)
            ? TableNameComboBox.Text.Trim()
            : TableNameComboBox.SelectedItem as string;

        if (string.IsNullOrWhiteSpace(tableName))
        {
            DataStatusText.Text = "Select or enter a Table Name.";
            return;
        }

        LoadSelectedTable(tableName);
    }

    private void LoadSelectedTable(string tableName)
    {
        string connStr = ConnectionStringTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(connStr) || string.IsNullOrWhiteSpace(tableName))
        {
            DataStatusText.Text = "Enter both Connection String and Table Name.";
            return;
        }

        var sqlType = SqlTypeComboBox.SelectedItem is SqlType st ? st : SqlType.SqlServer;
        try
        {
            _activeTable = LoadTableFromDatabase(sqlType, connStr, tableName);
            RefreshColumnSelector();
            DataStatusText.Text = $"Loaded '{tableName}' ({_activeTable.Rows.Count} rows, {_activeTable.Columns.Count} columns)";
            RenderSelectedControl();
        }
        catch (Exception ex)
        {
            DataStatusText.Text = $"Error: {ex.Message}";
        }
    }

    private static DbConnection OpenDbConnection(SqlType sqlType, string connectionString)
    {
        DbConnection conn = sqlType switch
        {
            SqlType.SqlServer => new SqlConnection(connectionString),
            SqlType.Sqlite => new SqliteConnection(connectionString),
            SqlType.MySql => new MySqlConnection(connectionString),
            SqlType.PostgreSql => new NpgsqlConnection(connectionString),
            _ => throw new NotSupportedException($"Unsupported SqlType: {sqlType}")
        };
        conn.Open();
        return conn;
    }

    private static List<string> LoadTableNamesFromDatabase(SqlType sqlType, string connectionString)
    {
        string query = sqlType switch
        {
            SqlType.SqlServer => "SELECT TABLE_SCHEMA + '.' + TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE' ORDER BY TABLE_SCHEMA, TABLE_NAME",
            SqlType.Sqlite => "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name",
            SqlType.MySql => "SELECT TABLE_NAME FROM information_schema.tables WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE' ORDER BY TABLE_NAME",
            SqlType.PostgreSql => "SELECT table_schema || '.' || table_name FROM information_schema.tables WHERE table_type = 'BASE TABLE' AND table_schema NOT IN ('pg_catalog', 'information_schema') ORDER BY table_schema, table_name",
            _ => throw new NotSupportedException($"Unsupported SqlType: {sqlType}")
        };

        using DbConnection conn = OpenDbConnection(sqlType, connectionString);
        using DbCommand cmd = conn.CreateCommand();
        cmd.CommandText = query;
        using DbDataReader reader = cmd.ExecuteReader();

        var tables = new List<string>();
        while (reader.Read())
        {
            if (!reader.IsDBNull(0))
            {
                string? name = reader.GetValue(0)?.ToString();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    tables.Add(name);
                }
            }
        }
        return tables;
    }

    private static DataTable LoadTableFromDatabase(SqlType sqlType, string connectionString, string tableName)
    {
        string query = sqlType switch
        {
            SqlType.SqlServer => $"SELECT TOP 500 * FROM {QuoteIdentifier(tableName, '[', ']')}",
            SqlType.MySql => $"SELECT * FROM {QuoteIdentifier(tableName, '`', '`')} LIMIT 500",
            _ => $"SELECT * FROM {QuoteIdentifier(tableName, '"', '"')} LIMIT 500"
        };

        using DbConnection conn = OpenDbConnection(sqlType, connectionString);
        using DbCommand cmd = conn.CreateCommand();
        cmd.CommandText = query;
        using DbDataReader reader = cmd.ExecuteReader();

        var table = new DataTable(tableName);
        table.Load(reader);
        return table;
    }

    private static string QuoteIdentifier(string identifier, char open, char close)
    {
        var parts = identifier.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(".", parts.Select(p => $"{open}{p.Replace(close.ToString(), $"{close}{close}")}{close}"));
    }

    private static string GetFirstRowValue(DataTable table, string? columnName)
    {
        if (string.IsNullOrWhiteSpace(columnName) || !table.Columns.Contains(columnName) || table.Rows.Count == 0)
        {
            return string.Empty;
        }

        object? val = table.Rows[0][columnName];
        return val is null or DBNull ? string.Empty : val.ToString() ?? string.Empty;
    }

    private static IEnumerable<string> GetDistinctColumnValues(DataTable table, string? columnName, int maxItems)
    {
        if (string.IsNullOrWhiteSpace(columnName) || !table.Columns.Contains(columnName))
        {
            return Array.Empty<string>();
        }

        return table.Rows.Cast<DataRow>()
            .Select(r => r[columnName]?.ToString())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(maxItems)!;
    }

    private static DataTable CreateSampleTable()
    {
        var table = new DataTable("SampleItems");
        table.Columns.Add("Id", typeof(int));
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("Amount", typeof(decimal));
        table.Columns.Add("CreatedDate", typeof(DateTime));
        table.Columns.Add("Duration", typeof(TimeSpan));
        table.Columns.Add("IsActive", typeof(bool));
        table.Columns.Add("Status", typeof(SampleStatus));

        table.Rows.Add(1, "Alpha Sensor", 120.50m, new DateTime(2026, 12, 1), TimeSpan.FromMinutes(15), true, SampleStatus.Approved);
        table.Rows.Add(2, "Beta Relay", 45.00m, new DateTime(2026, 12, 10), TimeSpan.FromMinutes(45), false, SampleStatus.Pending);
        table.Rows.Add(3, "Gamma Valve", 980.25m, new DateTime(2026, 12, 15), TimeSpan.FromHours(1.5), true, SampleStatus.Approved);
        table.Rows.Add(4, "Delta Controller", 310.75m, new DateTime(2026, 12, 20), TimeSpan.FromMinutes(30), false, SampleStatus.Rejected);
        table.Rows.Add(5, "Epsilon Meter", 550.00m, new DateTime(2026, 12, 28), TimeSpan.FromHours(2), true, SampleStatus.Archived);

        return table;
    }
}
