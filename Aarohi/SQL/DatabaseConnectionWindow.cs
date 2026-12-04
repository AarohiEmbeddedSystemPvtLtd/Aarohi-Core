using System;
using System.Data.Common;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Aarohi.Classes;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;
using Npgsql;

namespace Aarohi.SQL;

public sealed class DatabaseConnectionWindow : Window
{
    private readonly ComboBox _engine = new();
    private readonly TextBox _host = new(), _database = new(), _port = new(), _user = new();
    private readonly PasswordBox _password = new();
    private readonly CheckBox _windowsAuth = new() { Content = "Use Windows authentication" };
    private readonly CheckBox _trustCertificate = new() { Content = "Trust SQL Server certificate" };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly Button _connect = new() { Content = "Connect", IsEnabled = false, MinWidth = 88 };
    private readonly StackPanel _form = new(), _fields = new(), _serverFields = new();
    private readonly FrameworkElement _hostRow, _portRow, _userRow, _passwordRow;
    private readonly TextBlock _databaseLabel = new();
    private readonly Button _browse = new() { Content = "Browse…", HorizontalAlignment = HorizontalAlignment.Left };
    private (SqlType Engine, string ConnectionString)? _tested;

    public SqlType SelectedEngine => ((EngineOption)_engine.SelectedItem).Engine;
    public string? ConnectionString { get; private set; }

    public DatabaseConnectionWindow(SqlType initialEngine = SqlType.Sqlite, string? message = null,
        bool sqlServerOnly = false, string? initialConnectionString = null, bool allowCreate = false)
    {
        Title = "Database Connection";
        Width = 540;
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        bool themed = ApplyStyle(this, "Window");
        var frame = new Border { Child = _form };
        ApplyStyle(frame, "Frame");
        Content = new ScrollViewer { Content = frame, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var header = new DockPanel { LastChildFill = true, Margin = new Thickness(24, 20, 24, 16) };
        if (themed)
        {
            var close = new Button { Content = "×", Width = 36, MinWidth = 36, FontSize = 19, Padding = new Thickness(0) };
            close.Click += (_, _) => DialogResult = false;
            AutomationProperties.SetName(close, "Close");
            ApplyStyle(close, "Button");
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.MouseLeftButtonDown += (_, args) =>
            {
                if (args.ButtonState == MouseButtonState.Pressed)
                    DragMove();
            };
        }
        var heading = new TextBlock { Text = "Database connection", FontSize = 24, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        ApplyStyle(heading, "Title");
        header.Children.Add(heading);
        _form.Children.Add(header);
        var body = new Border { Child = _fields, Padding = new Thickness(18), Margin = new Thickness(24, 0, 24, 0) };
        ApplyStyle(body, "Body");
        _form.Children.Add(body);
        EngineOption[] engines = sqlServerOnly
            ? new[] { new EngineOption(SqlType.SqlServer, "SQL Server") }
            : new[]
            {
                new EngineOption(SqlType.Sqlite, "SQLite"),
                new EngineOption(SqlType.SqlServer, "SQL Server"),
                new EngineOption(SqlType.PostgreSql, "PostgreSQL"),
                new EngineOption(SqlType.MySql, "MySQL")
            };
        _engine.ItemsSource = engines;
        _fields.Children.Add(Row("Database engine", _engine));
        _hostRow = Row("Server or host", _host);
        _portRow = Row("Port (optional)", _port);
        _serverFields.Children.Add(_hostRow);
        _serverFields.Children.Add(_portRow);
        _fields.Children.Add(_serverFields);
        var databaseRow = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
        ApplyStyle(_databaseLabel, "FieldText");
        databaseRow.Children.Add(_databaseLabel);
        var pathRow = new DockPanel { LastChildFill = true };
        _browse.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(_browse, Dock.Right);
        pathRow.Children.Add(_browse);
        pathRow.Children.Add(_database);
        databaseRow.Children.Add(pathRow);
        _browse.Click += (_, _) =>
        {
            var picker = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "SQLite databases (*.db;*.sqlite;*.sqlite3)|*.db;*.sqlite;*.sqlite3|All files (*.*)|*.*",
                DefaultExt = ".db",
                OverwritePrompt = false,
                Title = "Select a SQLite database location"
            };
            if (picker.ShowDialog(this) == true)
                _database.Text = picker.FileName;
        };
        _fields.Children.Add(databaseRow);
        _fields.Children.Add(_windowsAuth);
        _userRow = Row("User name", _user);
        _passwordRow = Row("Password", _password);
        _fields.Children.Add(_userRow);
        _fields.Children.Add(_passwordRow);
        _fields.Children.Add(_trustCertificate);
        _status.Margin = new Thickness(24, 12, 24, 0);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        ApplyStyle(_status, "Status");
        _form.Children.Add(_status);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(24, 16, 24, 20)
        };
        var test = new Button { Content = "Test Connection", MinWidth = 112, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 72, Margin = new Thickness(8, 0, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(test);
        buttons.Children.Add(_connect);
        _form.Children.Add(buttons);
        foreach (var input in new[] { _host, _database, _port, _user })
            ApplyStyle(input, "TextBox");
        ApplyStyle(_password, "PasswordBox");
        ApplyStyle(_engine, "ComboBox");
        ApplyStyle(_windowsAuth, "CheckBox");
        ApplyStyle(_trustCertificate, "CheckBox");
        ApplyStyle(_browse, "Button");
        ApplyStyle(test, "Button");
        ApplyStyle(cancel, "Button");
        ApplyStyle(_connect, "PrimaryButton");
        cancel.Margin = new Thickness(0, 0, 8, 0);

        _engine.SelectionChanged += (_, _) => RefreshFields();
        _windowsAuth.Checked += (_, _) => RefreshFields();
        _windowsAuth.Unchecked += (_, _) => RefreshFields();
        _trustCertificate.Checked += (_, _) => Invalidate();
        _trustCertificate.Unchecked += (_, _) => Invalidate();
        foreach (TextBox input in new[] { _host, _database, _port, _user })
            input.TextChanged += (_, _) => Invalidate();
        _password.PasswordChanged += (_, _) => Invalidate();
        int selectedIndex = Array.FindIndex(engines, option => option.Engine == initialEngine);
        _engine.SelectedIndex = Math.Max(0, selectedIndex);
        _windowsAuth.IsChecked = true;
        if (!string.IsNullOrWhiteSpace(initialConnectionString))
        {
            LoadConnection(initialEngine, initialConnectionString);
        }
        ShowStatus(message, "Error");

        test.Click += async (_, _) =>
        {
            Invalidate();
            ShowStatus("Testing connection…", "Status");
            _fields.IsEnabled = test.IsEnabled = false;
            try
            {
                SqlType engine = SelectedEngine;
                string connectionString = BuildConnectionString(engine);
                bool exists = await System.Threading.Tasks.Task.Run(() => TestTarget(engine, connectionString, allowCreate));
                _tested = (engine, connectionString);
                ShowStatus(exists ? "Connection test passed." : "The database does not exist. Connect will create it.",
                    exists ? "Success" : "Status");
                _connect.IsEnabled = true;
            }
            catch (Exception ex)
            {
                ShowStatus(ex.Message, "Error");
            }
            finally
            {
                _fields.IsEnabled = test.IsEnabled = true;
            }
        };
        _connect.Click += (_, _) =>
        {
            if (_tested is { } tested && tested.Engine == SelectedEngine)
            {
                ConnectionString = tested.ConnectionString;
                DialogResult = true;
            }
        };
    }

    private static bool TestTarget(SqlType engine, string connectionString, bool allowCreate)
    {
        string database = DatabaseConnectionTarget.GetDatabase(engine, connectionString);
        if (allowCreate && engine == SqlType.Sqlite && !File.Exists(database))
        {
            if (!Directory.Exists(Path.GetDirectoryName(database)))
                throw new InvalidOperationException("Select a database file in an existing folder.");
            return false;
        }

        using DbConnection connection = CreateConnection(engine, connectionString, testOnly: true);
        try
        {
            connection.Open();
            return true;
        }
        catch (DbException) when (allowCreate && engine != SqlType.Sqlite)
        {
            using DbConnection catalog = DatabaseConnectionTarget.OpenCatalog(engine, connectionString);
            catalog.Open();
            if (DatabaseConnectionTarget.Exists(catalog, engine, database))
                throw;
            return false;
        }
    }

    private void LoadConnection(SqlType engine, string connectionString)
    {
        _database.Text = DatabaseConnectionTarget.GetDatabase(engine, connectionString);
        switch (engine)
        {
            case SqlType.SqlServer:
                var sql = new SqlConnectionStringBuilder(connectionString);
                _host.Text = sql.DataSource;
                _windowsAuth.IsChecked = sql.IntegratedSecurity;
                _user.Text = sql.UserID;
                _password.Password = sql.Password;
                _trustCertificate.IsChecked = sql.TrustServerCertificate;
                break;
            case SqlType.PostgreSql:
                var postgres = new NpgsqlConnectionStringBuilder(connectionString);
                _host.Text = postgres.Host;
                _port.Text = postgres.Port.ToString();
                _user.Text = postgres.Username;
                _password.Password = postgres.Password ?? "";
                break;
            case SqlType.MySql:
                var mysql = new DbConnectionStringBuilder { ConnectionString = connectionString };
                _host.Text = Convert.ToString(mysql["Server"]);
                _port.Text = Convert.ToString(mysql["Port"]);
                _user.Text = Convert.ToString(mysql["User ID"]);
                _password.Password = Convert.ToString(mysql["Password"]) ?? "";
                break;
        }
    }

    public static DbConnection CreateConnection(SqlType engine, string connectionString, bool testOnly = false) => engine switch
    {
        SqlType.SqlServer => new SqlConnection(connectionString),
        SqlType.Sqlite when testOnly => new SqliteConnection(new SqliteConnectionStringBuilder(connectionString)
        {
            Mode = SqliteOpenMode.ReadOnly
        }.ConnectionString),
        SqlType.Sqlite => new SqliteConnection(connectionString),
        SqlType.PostgreSql => new NpgsqlConnection(connectionString),
        SqlType.MySql => CreateMySqlConnection(connectionString),
        _ => throw new ArgumentOutOfRangeException(nameof(engine))
    };

    private static DbConnection CreateMySqlConnection(string connectionString)
    {
        Type? connector = Type.GetType("MySqlConnector.MySqlConnection, MySqlConnector");
        if (connector == null)
            throw new InvalidOperationException("The MySQL driver is unavailable. Install MySqlConnector in the host application.");
        return (DbConnection)Activator.CreateInstance(connector, connectionString)!;
    }

    private string BuildConnectionString(SqlType engine)
    {
        string database = Required(_database.Text, engine == SqlType.Sqlite ? "Database file" : "Database name");
        if (engine == SqlType.Sqlite)
        {
            if (!Path.IsPathFullyQualified(database))
                throw new InvalidOperationException("Enter a full database file path.");
            return new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(database) }.ConnectionString;
        }

        string host = Required(_host.Text, "Server or host");
        bool integrated = engine == SqlType.SqlServer && _windowsAuth.IsChecked == true;
        string user = integrated ? "" : Required(_user.Text, "User name");
        if (engine == SqlType.SqlServer)
            return new SqlConnectionStringBuilder
            {
                DataSource = host, InitialCatalog = database, IntegratedSecurity = integrated, UserID = user,
                Password = integrated ? "" : _password.Password, ConnectTimeout = 5,
                TrustServerCertificate = _trustCertificate.IsChecked == true
            }.ConnectionString;

        int port = ReadPort(engine == SqlType.PostgreSql ? 5432 : 3306);
        if (engine == SqlType.PostgreSql)
            return new NpgsqlConnectionStringBuilder
            {
                Host = host, Port = port, Database = database, Username = user, Password = _password.Password, Timeout = 5
            }.ConnectionString;

        return new DbConnectionStringBuilder
        {
            ["Server"] = host, ["Port"] = port, ["Database"] = database,
            ["User ID"] = user, ["Password"] = _password.Password, ["Connection Timeout"] = 5
        }.ConnectionString;
    }

    private int ReadPort(int defaultPort)
    {
        if (string.IsNullOrWhiteSpace(_port.Text))
            return defaultPort;
        if (int.TryParse(_port.Text, out int port) && port is > 0 and <= 65535)
            return port;
        throw new InvalidOperationException("Enter a port from 1 to 65535.");
    }

    private void RefreshFields()
    {
        Invalidate();
        SqlType engine = SelectedEngine;
        bool sqlite = engine == SqlType.Sqlite;
        bool sqlServer = engine == SqlType.SqlServer;
        bool credentials = !sqlite && (!sqlServer || _windowsAuth.IsChecked != true);
        _databaseLabel.Text = sqlite ? "Database file" : "Database name";
        _browse.Visibility = Visible(sqlite);
        _serverFields.Visibility = Visible(!sqlite);
        _portRow.Visibility = Visible(!sqlServer);
        _userRow.Visibility = _passwordRow.Visibility = Visible(credentials);
        _trustCertificate.Visibility = _windowsAuth.Visibility = Visible(sqlServer);
    }

    private void Invalidate()
    {
        _tested = null;
        _connect.IsEnabled = false;
        ShowStatus(null, "Status");
    }

    private void ShowStatus(string? message, string style)
    {
        _status.Text = message ?? "";
        _status.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
        ApplyStyle(_status, style);
    }

    private static bool ApplyStyle(FrameworkElement element, string name)
    {
        string key = "DatabaseConnection." + name;
        if (Application.Current?.TryFindResource(key) is not System.Windows.Style)
            return false;
        element.SetResourceReference(FrameworkElement.StyleProperty, key);
        return true;
    }

    private static Visibility Visible(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private sealed record EngineOption(SqlType Engine, string Label)
    {
        public override string ToString() => Label;
    }

    private static string Required(string value, string label) => !string.IsNullOrWhiteSpace(value)
        ? value.Trim() : throw new InvalidOperationException($"{label} is required.");

    private static StackPanel Row(string label, FrameworkElement input)
    {
        var row = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
        var fieldLabel = new Label { Content = label, Target = input, Padding = new Thickness(0, 0, 0, 4) };
        ApplyStyle(fieldLabel, "Label");
        row.Children.Add(fieldLabel);
        row.Children.Add(input);
        return row;
    }
}
