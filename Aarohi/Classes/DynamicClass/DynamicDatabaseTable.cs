using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Npgsql;
using MySqlConnector;

namespace Aarohi.Classes;

/// <summary>
/// Provides automated database provisioning and dynamic table synchronization via Reflection and DynamicClass.
/// Fully supports every SqlType (SqlServer, Sqlite, PostgreSql, MySql).
/// </summary>
public static class DynamicDatabaseTable
{
    private static readonly Regex ValidIdent = new Regex("^[A-Za-z0-9][A-Za-z0-9_]*$", RegexOptions.Compiled);

    /// <summary>
    /// Gets or sets the default SqlType used when not explicitly specified.
    /// </summary>
    public static SqlType DefaultSqlType { get; set; } = SqlType.SqlServer;

    /// <summary>
    /// Gets or sets the default schema name (defaults to "dbo" for SQL Server, "" for SQLite, "public" for PostgreSQL).
    /// </summary>
    public static string DefaultSchema { get; set; } = "dbo";

    /// <summary>
    /// Optional custom connection factory for custom connection pooling or unsupported drivers.
    /// </summary>
    public static Func<DbConnection>? ConnectionFactory { get; set; }

    /// <summary>
    /// Gets the most recently used connection string.
    /// </summary>
    public static string ConnectionString { get; private set; } = "";

    public static void EnsureIdent(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !ValidIdent.IsMatch(name))
            throw new ArgumentException($"Invalid SQL identifier: '{name}'");
    }

    /// <summary>
    /// Creates a newly initialized DbConnection instance for the given SqlType and connection string.
    /// </summary>
    public static DbConnection CreateConnection(SqlType sqlType, string connectionString)
    {
        if (ConnectionFactory != null)
            return ConnectionFactory();

        return sqlType switch
        {
            SqlType.SqlServer => new SqlConnection(connectionString),
            SqlType.Sqlite => new SqliteConnection(connectionString),
            SqlType.PostgreSql => new NpgsqlConnection(connectionString),
            SqlType.MySql => new MySqlConnection(connectionString),
            _ => throw new NotSupportedException($"Default connection factory for SqlType.{sqlType} is not registered. Set DynamicDatabaseTable.ConnectionFactory.")
        };
    }

    /// <summary>Unified provisioning. Existing databases can skip schema synchronization.
    /// Uses provider pooling and preserves existing schema and metadata behavior.</summary>
    public static bool EnsureDatabaseFast(
     SqlType sqlType,
     string databaseNameOrPath,
     string? connectionString = null,
     string? schema = null,
     Assembly? targetAssembly = null,
     string? targetNamespace = null,
     bool forceSyncTablesIfDbExists = false)
    {
        targetAssembly ??=
            Assembly.GetEntryAssembly() ??
            Assembly.GetCallingAssembly();

        bool result;

        var stopwatch =
            System.Diagnostics.Stopwatch.StartNew();

        switch (sqlType)
        {
            case SqlType.Sqlite:

                var (path, cs) = ResolveSqliteTarget(
                    databaseNameOrPath,
                    connectionString);

                var builder =
                    new SqliteConnectionStringBuilder(cs)
                    {
                        ForeignKeys = true
                    };

                if (!File.Exists(path))
                {
                    // Use original optimized SQLite creation.
                    result = EnsureSqliteDatabaseFast(
                        builder.ConnectionString,
                        targetAssembly,
                        targetNamespace,
                        forceSyncTablesIfDbExists);
                }
                else
                {
                    // Preserve durability for existing databases.
                    result = EnsureDatabase(
                        sqlType,
                        path,
                        builder.ConnectionString,
                        schema,
                        targetAssembly,
                        targetNamespace,
                        forceSyncTablesIfDbExists);
                }

                break;

            case SqlType.SqlServer:

            case SqlType.PostgreSql:

            case SqlType.MySql:

                result = EnsureDatabase(
                    sqlType,
                    databaseNameOrPath,
                    connectionString,
                    schema,
                    targetAssembly,
                    targetNamespace,
                    forceSyncTablesIfDbExists);

                break;

            default:

                throw new NotSupportedException(
                    $"Unsupported database engine: {sqlType}");
        }

        if (!result)
            return false;

        System.Diagnostics.Debug.WriteLine(
            $"{sqlType} database provisioning: " +
            $"{stopwatch.Elapsed.TotalSeconds:F2} seconds");

        ConnectExistingDatabase(
            sqlType,
            ConnectionString);

        stopwatch.Stop();

        System.Diagnostics.Debug.WriteLine(
            $"{sqlType} total initialization: " +
            $"{stopwatch.Elapsed.TotalSeconds:F2} seconds");

        return true;
    }

    public static void ConnectExistingDatabase(SqlType sqlType, string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Connection string is required.", nameof(connectionString));
        if (sqlType == SqlType.Sqlite)
            connectionString = new SqliteConnectionStringBuilder(connectionString)
            { Mode = SqliteOpenMode.ReadWrite, ForeignKeys = true }.ConnectionString;
        using (var cn = CreateConnection(sqlType, connectionString))
        {
            cn.Open();
            using var cmd = cn.CreateCommand();
            cmd.CommandText = "SELECT 1;";
            cmd.ExecuteScalar();
        }
        DefaultSqlType = sqlType;
        ConnectionString = connectionString;
        DynamicClass.ConfigureDefault(sqlType, () => CreateConnection(sqlType, connectionString));
    }

    #region EnsureDatabase

    /// <summary>
    /// Ensures that the target database exists across any SqlType.
    /// If the database is detected, creation is skipped unless forceSyncTablesIfDbExists is true.
    /// </summary>
    /// <param name="sqlType">The target SQL database engine.</param>
    /// <param name="databaseNameOrPath">Database name, SQLite file path, or connection string.</param>
    /// <param name="connectionString">Optional server or database connection string.</param>
    /// <param name="schema">Optional schema name override.</param>
    /// <param name="targetAssembly">Assembly containing table specification classes (defaults to calling assembly).</param>
    /// <param name="targetNamespace">Namespace containing table specification classes (optional; scans all nested Columns classes if omitted).</param>
    /// <param name="forceSyncTablesIfDbExists">When true, provisions/synchronizes tables even if the database already exists.</param>
    /// <returns>True when the operation succeeds.</returns>
    public static bool EnsureDatabase(
        SqlType sqlType,
        string databaseNameOrPath,
        string? connectionString = null,
        string? schema = null,
        Assembly? targetAssembly = null,
        string? targetNamespace = null,
        bool forceSyncTablesIfDbExists = false)
    {
        if (targetAssembly == null || targetAssembly == typeof(DynamicDatabaseTable).Assembly)
        {
            targetAssembly = Assembly.GetEntryAssembly() ?? Assembly.GetCallingAssembly();
        }

        return sqlType switch
        {
            SqlType.Sqlite => EnsureSqliteInternal(databaseNameOrPath, connectionString, targetAssembly, targetNamespace, forceSyncTablesIfDbExists),
            SqlType.SqlServer => EnsureSqlServerInternal(databaseNameOrPath, connectionString, schema, targetAssembly, targetNamespace, forceSyncTablesIfDbExists),
            SqlType.PostgreSql => EnsurePostgreSqlInternal(databaseNameOrPath, connectionString, schema, targetAssembly, targetNamespace, forceSyncTablesIfDbExists),
            SqlType.MySql => EnsureMySqlInternal(databaseNameOrPath, connectionString, targetAssembly, targetNamespace, forceSyncTablesIfDbExists),
            _ => throw new NotSupportedException($"SqlType '{sqlType}' is not supported by EnsureDatabase.")
        };
    }

    /// <summary>
    /// Convenience method for SQLite databases.
    /// </summary>
    public static bool EnsureSqliteDatabase(
        string databasePathOrName,
        Assembly? targetAssembly = null,
        string? targetNamespace = null,
        bool forceSyncTablesIfDbExists = false)
    {
        if (targetAssembly == null || targetAssembly == typeof(DynamicDatabaseTable).Assembly)
        {
            targetAssembly = Assembly.GetEntryAssembly() ?? Assembly.GetCallingAssembly();
        }
        return EnsureDatabase(SqlType.Sqlite, databasePathOrName, null, "dbo", targetAssembly, targetNamespace, forceSyncTablesIfDbExists);
    }

    /// <summary>
    /// Fast SQLite provisioning convenience method that enables WAL mode and temporarily disables
    /// synchronous disk flushes during initial schema and metadata creation.
    /// </summary>
    public static bool EnsureSqliteDatabaseFast(
        string databasePathOrName,
        Assembly? targetAssembly = null,
        string? targetNamespace = null,
        bool forceSyncTablesIfDbExists = false)
    {
        if (string.IsNullOrWhiteSpace(databasePathOrName))
        {
            throw new ArgumentException("Database path or name cannot be null or empty.", nameof(databasePathOrName));
        }

        if (targetAssembly == null || targetAssembly == typeof(DynamicDatabaseTable).Assembly)
        {
            targetAssembly = Assembly.GetEntryAssembly() ?? Assembly.GetCallingAssembly();
        }

        var (dbFilePath, targetConnectionString) = ResolveSqliteTarget(databasePathOrName, null);
        bool wasExisting = File.Exists(dbFilePath);

        if (wasExisting && !forceSyncTablesIfDbExists)
        {
            return EnsureSqliteInternal(databasePathOrName, null, targetAssembly, targetNamespace, forceSyncTablesIfDbExists: false);
        }

        string? dir = Path.GetDirectoryName(Path.GetFullPath(dbFilePath));
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using (var initConn = new SqliteConnection(targetConnectionString))
        {
            initConn.Open();
            using var cmd = initConn.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode = WAL;";
            cmd.ExecuteNonQuery();
        }

        var previousFactory = ConnectionFactory;
        bool completed = false;

        ConnectionFactory = () =>
        {
            var conn = previousFactory != null
                ? previousFactory()
                : new SqliteConnection(targetConnectionString);

            if (conn.State != System.Data.ConnectionState.Open)
                conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA synchronous = OFF;";
            cmd.ExecuteNonQuery();
            return conn;
        };

        try
        {
            completed = EnsureSqliteInternal(databasePathOrName, null, targetAssembly, targetNamespace, forceSyncTablesIfDbExists: true);
            return completed;
        }
        finally
        {
            ConnectionFactory = previousFactory;
            SqliteConnection.ClearAllPools();

            if (completed)
            {
                using var flushConn = new SqliteConnection(targetConnectionString);
                flushConn.Open();
                using var cmd = flushConn.CreateCommand();
                cmd.CommandText = "PRAGMA synchronous = FULL; PRAGMA wal_checkpoint(TRUNCATE);";
                cmd.ExecuteNonQuery();
                SqliteConnection.ClearPool(flushConn);
            }
            else if (!wasExisting)
            {
                foreach (string suffix in new[] { "", "-wal", "-shm" })
                {
                    string file = dbFilePath + suffix;
                    if (File.Exists(file))
                    {
                        try { File.Delete(file); } catch { }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Convenience method using DefaultSqlType.
    /// </summary>
    public static bool EnsureDatabase(
        string databaseNameOrPath,
        string? connectionString = null,
        bool forceSyncTablesIfDbExists = false)
    {
        return EnsureDatabase(DefaultSqlType, databaseNameOrPath, connectionString, null, Assembly.GetCallingAssembly(), null, forceSyncTablesIfDbExists);
    }

    private static (string DbFilePath, string ConnectionString) ResolveSqliteTarget(
        string databasePathOrName,
        string? connectionString)
    {
        string targetConnectionString;
        string dbFilePath;

        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            var csb = new SqliteConnectionStringBuilder(connectionString);
            dbFilePath = csb.DataSource;
            if (!string.IsNullOrWhiteSpace(dbFilePath) && !Path.IsPathRooted(dbFilePath))
            {
                dbFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dbFilePath);
                csb.DataSource = dbFilePath;
            }
            targetConnectionString = csb.ConnectionString;
        }
        else if (databasePathOrName.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase))
        {
            var csb = new SqliteConnectionStringBuilder(databasePathOrName);
            dbFilePath = csb.DataSource;
            if (!string.IsNullOrWhiteSpace(dbFilePath) && !Path.IsPathRooted(dbFilePath))
            {
                dbFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dbFilePath);
                csb.DataSource = dbFilePath;
            }
            targetConnectionString = csb.ConnectionString;
        }
        else
        {
            dbFilePath = databasePathOrName;
            if (!Path.HasExtension(dbFilePath))
            {
                dbFilePath += ".db";
            }
            if (!Path.IsPathRooted(dbFilePath))
            {
                dbFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dbFilePath);
            }
            var csb = new SqliteConnectionStringBuilder { DataSource = dbFilePath };
            targetConnectionString = csb.ConnectionString;
        }

        return (dbFilePath, targetConnectionString);
    }

    private static bool EnsureSqliteInternal(
        string databasePathOrName,
        string? connectionString,
        Assembly targetAssembly,
        string? targetNamespace,
        bool forceSyncTablesIfDbExists)
    {
        var (dbFilePath, targetConnectionString) = ResolveSqliteTarget(databasePathOrName, connectionString);

        ConnectionString = targetConnectionString;
        DynamicClass.ConfigureDefault(SqlType.Sqlite, () => new SqliteConnection(targetConnectionString));

        bool exists = File.Exists(dbFilePath);
        if (exists && !forceSyncTablesIfDbExists)
        {
            return true;
        }

        string? dir = Path.GetDirectoryName(Path.GetFullPath(dbFilePath));
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        TryToCreateTable(SqlType.Sqlite, targetConnectionString, "dbo", targetAssembly, targetNamespace);
        return true;
    }

    private static bool EnsureSqlServerInternal(
        string databaseName,
        string? connectionString,
        string? schema,
        Assembly targetAssembly,
        string? targetNamespace,
        bool forceSyncTablesIfDbExists)
    {
        EnsureIdent(databaseName);
        string serverConnStr = connectionString ?? ConnectionString;
        if (string.IsNullOrWhiteSpace(serverConnStr))
            throw new ArgumentException("A connection string is required for SQL Server database discovery.", nameof(connectionString));

        var masterCsb = new SqlConnectionStringBuilder(serverConnStr) { InitialCatalog = "master" };
        using (var masterConn = new SqlConnection(masterCsb.ConnectionString))
        {
            masterConn.Open();
            using var checkCmd = masterConn.CreateCommand();
            checkCmd.CommandText = "SELECT COUNT(1) FROM sys.databases WHERE name = @dbName;";
            var p = checkCmd.CreateParameter();
            p.ParameterName = "@dbName";
            p.Value = databaseName;
            checkCmd.Parameters.Add(p);

            bool exists = Convert.ToInt32(checkCmd.ExecuteScalar()) > 0;
            var targetCsb = new SqlConnectionStringBuilder(serverConnStr) { InitialCatalog = databaseName };
            ConnectionString = targetCsb.ConnectionString;

            if (!exists)
            {
                using var createCmd = masterConn.CreateCommand();
                createCmd.CommandText = $"CREATE DATABASE [{databaseName}];";
                createCmd.ExecuteNonQuery();
                TryToCreateTable(SqlType.SqlServer, ConnectionString, schema ?? "dbo", targetAssembly, targetNamespace);
            }
            else if (forceSyncTablesIfDbExists)
            {
                TryToCreateTable(SqlType.SqlServer, ConnectionString, schema ?? "dbo", targetAssembly, targetNamespace);
            }
        }

        return true;
    }

    private static bool EnsurePostgreSqlInternal(
        string databaseName,
        string? connectionString,
        string? schema,
        Assembly targetAssembly,
        string? targetNamespace,
        bool forceSyncTablesIfDbExists)
    {
        EnsureIdent(databaseName);
        string serverConnStr = connectionString ?? ConnectionString;
        if (string.IsNullOrWhiteSpace(serverConnStr))
            throw new ArgumentException("A connection string is required for PostgreSQL database discovery.", nameof(connectionString));

        var masterCsb = new NpgsqlConnectionStringBuilder(serverConnStr) { Database = "postgres" };
        using (var masterConn = new NpgsqlConnection(masterCsb.ConnectionString))
        {
            masterConn.Open();
            using var checkCmd = masterConn.CreateCommand();
            checkCmd.CommandText = "SELECT COUNT(1) FROM pg_database WHERE datname = @dbName;";
            var p = checkCmd.CreateParameter();
            p.ParameterName = "@dbName";
            p.Value = databaseName;
            checkCmd.Parameters.Add(p);

            bool exists = Convert.ToInt32(checkCmd.ExecuteScalar()) > 0;
            var targetCsb = new NpgsqlConnectionStringBuilder(serverConnStr) { Database = databaseName };
            ConnectionString = targetCsb.ConnectionString;
            string targetConnectionString = ConnectionString;
            DynamicClass.ConfigureDefault(SqlType.PostgreSql,
                () => CreateConnection(SqlType.PostgreSql, targetConnectionString));

            if (!exists)
            {
                using var createCmd = masterConn.CreateCommand();
                createCmd.CommandText = $"CREATE DATABASE \"{databaseName}\";";
                createCmd.ExecuteNonQuery();
                TryToCreateTable(SqlType.PostgreSql, ConnectionString, schema ?? "public", targetAssembly, targetNamespace);
            }
            else if (forceSyncTablesIfDbExists)
            {
                TryToCreateTable(SqlType.PostgreSql, ConnectionString, schema ?? "public", targetAssembly, targetNamespace);
            }
        }

        return true;
    }

    private static bool EnsureMySqlInternal(
        string databaseName,
        string? connectionString,
        Assembly targetAssembly,
        string? targetNamespace,
        bool forceSyncTablesIfDbExists)
    {
        EnsureIdent(databaseName);
        string serverConnStr = connectionString ?? ConnectionString;
        if (string.IsNullOrWhiteSpace(serverConnStr))
            throw new ArgumentException("A connection string is required for MySQL database discovery.", nameof(connectionString));

        var serverBuilder = new MySqlConnectionStringBuilder(serverConnStr)
        {
            Database = string.Empty
        };
        var targetBuilder = new MySqlConnectionStringBuilder(serverConnStr)
        {
            Database = databaseName
        };
        bool exists;
        using (var conn = new MySqlConnection(serverBuilder.ConnectionString))
        {
            conn.Open();
            using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = "SELECT COUNT(1) FROM information_schema.schemata WHERE schema_name = @dbName;";
            checkCmd.Parameters.AddWithValue("@dbName", databaseName);
            exists = Convert.ToInt32(checkCmd.ExecuteScalar()) > 0;
            if (!exists)
            {
                using var createCmd = conn.CreateCommand();
                createCmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{databaseName}`;";
                createCmd.ExecuteNonQuery();
            }
        }

        ConnectionString = targetBuilder.ConnectionString;
        string targetConnectionString = ConnectionString;
        DynamicClass.ConfigureDefault(SqlType.MySql,
            () => CreateConnection(SqlType.MySql, targetConnectionString));
        if (!exists || forceSyncTablesIfDbExists)
            TryToCreateTable(SqlType.MySql, targetConnectionString, databaseName, targetAssembly, targetNamespace);

        return true;
    }

    #endregion

    #region TryToCreateTable

    /// <summary>
    /// Scans the target assembly via Reflection for table specification classes and provisions tables and columns for any SqlType.
    /// </summary>
    public static void TryToCreateTable(SqlType sqlType,string targetConnectionString,
     string? schema = null,Assembly? targetAssembly = null,string? targetNamespace = null)
    {
        if (string.IsNullOrEmpty(targetConnectionString))
        {
            throw new ArgumentException(
                "Connection string cannot be null or empty.",
                nameof(targetConnectionString));
        }

        ConnectionString = targetConnectionString;

        if (targetAssembly == null ||
            targetAssembly == typeof(DynamicDatabaseTable).Assembly)
        {
            targetAssembly = Assembly.GetEntryAssembly();

            if (targetAssembly == null ||
                targetAssembly == typeof(DynamicDatabaseTable).Assembly)
            {
                targetAssembly = AppDomain.CurrentDomain
                    .GetAssemblies()
                    .FirstOrDefault(a =>
                        !a.IsDynamic &&
                        a != typeof(DynamicDatabaseTable).Assembly &&
                        a.GetTypes().Any(t =>
                            t.GetNestedType(
                                "Columns",
                                BindingFlags.Public |
                                BindingFlags.Static) != null))
                    ?? Assembly.GetCallingAssembly();
            }
        }

        if (sqlType == SqlType.MySql)
        {
            schema = new MySqlConnectionStringBuilder(
                targetConnectionString).Database;

            EnsureIdent(schema);
        }
        else if (sqlType == SqlType.PostgreSql &&
                 string.IsNullOrWhiteSpace(schema))
        {
            schema = "public";
        }
        else
        {
            schema ??= "dbo";
        }

        // Set global default connection.
        DynamicClass.ConfigureDefault(
            sqlType,
            () => CreateConnection(
                sqlType,
                targetConnectionString));

        string currentTable = "";
        string currentColumn = "";
        string operation = "Ensure schema";

        try
        {
            // Ensure schema exists.
            EnsureSchemaExists(
                sqlType,
                schema,
                targetConnectionString);

            // Discover table specification classes.
            var specificationClasses =
                DiscoverTableSpecificationClasses(
                    targetAssembly,
                    targetNamespace);

            foreach (Type specClass in specificationClasses)
            {
                string tableName =
                    specClass.GetField("Name")
                        ?.GetValue(null)?.ToString()
                    ?? specClass.Name;

                currentTable = tableName;
                currentColumn = "";
                operation = "Read table specification";

                string tableDisplayName =
                    specClass.GetField("DisplayName")
                        ?.GetValue(null)?.ToString()
                    ?? specClass.Name;

                string description =
                    specClass.GetField("Description")
                        ?.GetValue(null)?.ToString()
                    ?? specClass.Name;

                string groups =
                    specClass.GetField("Groups")
                        ?.GetValue(null)?.ToString()
                    ?? specClass.Name;

                Type? columnsClass =
                    specClass.GetNestedType(
                        "Columns",
                        BindingFlags.Public |
                        BindingFlags.Static |
                        BindingFlags.IgnoreCase);

                if (columnsClass == null)
                    continue;

                List<Column> columns = GetColumns(columnsClass);

                if (columns.Count == 0)
                    continue;

                // Check whether table explicitly allows no PK.
                bool keyless = specClass.GetField(
                    "AllowNoPrimaryKey",
                    BindingFlags.Public |
                    BindingFlags.Static)
                    ?.GetValue(null) is true;

                // Collect all marked primary key columns.
                var keys = columns
                    .Where(c => c.IsPrimaryKey)
                    .ToList();

                // Reject conflicting configuration.
                if (keyless && keys.Count != 0)
                {
                    throw new InvalidOperationException(
                        $"Table '{tableName}' allows no key " +
                        "but also marks primary key columns.");
                }

                // Preserve legacy automatic primary key selection.
                if (!keyless && keys.Count == 0)
                {
                    keys.Add(columns.FirstOrDefault(c =>
                        c.Name.Equals(
                            "Id",
                            StringComparison.OrdinalIgnoreCase) ||
                        c.Name.Equals(
                            $"{tableName}Id",
                            StringComparison.OrdinalIgnoreCase))
                        ?? columns[0]);
                }

                // Initialize without premature key detection.
                var dc = new DynamicClass
                {
                    Schema = schema,
                    Table = tableName,
                    SqlType = sqlType,

                    KeyColumn = keys.Count == 1
                        ? keys[0].Name
                        : "",

                    InstanceConnectionFactory =
                        () => CreateConnection(
                            sqlType,
                            targetConnectionString)
                };

                operation = "Ensure table";

                HashSet<string>? provisioned = null;

                // Preserve single primary key creation.
                if (keys.Count == 1)
                {
                    var pk = keys[0];

                    var def = new DynamicClass.ColumnDef
                    {
                        Name = pk.Name,

                        SqlType = MapDataType(
                            sqlType,
                            pk.DataType,
                            pk.MaxLength,
                            pk.Precision,
                            pk.Scale),

                        Nullable = pk.Nullable,
                        Identity = pk.Identity,
                        PrimaryKey = true
                    };

                    def.Validate();

                    dc.SchemaSpec.Add(pk.Name, def);

                    dc.EnsureTable();
                }
                else
                {
                    // Composite or keyless table.
                    // Create all columns in one statement.
                    var definitions =
                        new List<DynamicClass.ColumnAddOptions>();

                    foreach (var column in columns)
                    {
                        currentColumn = column.Name;

                        var option = BuildColumnOptions(
                            sqlType,
                            column,
                            true);

                        definitions.Add(option);
                    }

                    currentColumn = "";

                    provisioned = dc.EnsureDeclaredTable(
                        definitions,
                        keys.Select(k => k.Name).ToArray());
                }

                operation = "Table metadata";

                // Preserve SQL Server metadata batching.
                List<(string Name, string? Column, string Value)>?
                    metadata = sqlType == SqlType.SqlServer
                        ? new()
                        : null;

                if (metadata != null)
                {
                    metadata.Add(
                        ("DisplayName", null, tableDisplayName));

                    metadata.Add(
                        ("Description", null, description));

                    metadata.Add(
                        ("Groups", null, groups));
                }
                else
                {
                    dc.SetTableDisplayName(tableDisplayName);

                    dc.SetTableProperty(
                        "Description",
                        description);

                    dc.SetTableProperty(
                        "Groups",
                        groups);
                }

                // Add missing ordinary columns and metadata.
                foreach (var column in columns)
                {
                    currentColumn = column.Name;

                    if (!keys.Contains(column) &&
                        provisioned?.Contains(column.Name) != true)
                    {
                        operation = "Add column";

                        bool added = dc.AddColumn(
                            BuildColumnOptions(
                                sqlType,
                                column,
                                provisioned != null));

                        if (provisioned != null && !added)
                        {
                            throw new InvalidOperationException(
                                dc.LastErrorMessage,
                                dc.LastException);
                        }
                    }

                    operation = "Column metadata";

                    SetColumnMetadataProperties(
                        dc,
                        column,
                        metadata);
                }

                if (metadata != null)
                {
                    currentColumn = "";

                    operation = "Batch SQL Server metadata";

                    dc.WriteSqlServerMetadataBatch(metadata);
                }
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"{sqlType} schema synchronization failed. " +
                $"Schema: {schema}; " +
                $"Table: {currentTable}; " +
                $"Column: {currentColumn}; " +
                $"Operation: {operation}. " +
                $"{ex.GetBaseException().Message}",
                ex);
        }
    }

    private static DynamicClass.ColumnAddOptions BuildColumnOptions(
    SqlType sqlType,
    Column column,
    bool fullCreate = false)
    {
        string cleanDataType =
            column.DataType?.Trim().ToLowerInvariant() ?? "";

        bool isStringColumn =
            cleanDataType.Contains("varchar") ||
            cleanDataType.Contains("char") ||
            cleanDataType.Contains("text");

        string targetType =
            column.DataType ??
            (isStringColumn ? "TEXT" : "INTEGER");

        if (!fullCreate &&
            isStringColumn &&
            cleanDataType.Contains("("))
        {
            targetType = targetType.Split('(')[0].Trim();
        }

        int? finalLength = null;

        if (isStringColumn)
        {
            if (column.MaxLength > 0 ||
                column.MaxLength == -1)
            {
                finalLength = column.MaxLength;
            }
            else if (column.Precision > 0)
            {
                finalLength = column.Precision;
            }
            else
            {
                finalLength = 255;
            }
        }
        else
        {
            if (column.MaxLength > 0 ||
                column.MaxLength == -1)
            {
                finalLength = column.MaxLength;
            }
        }

        if (sqlType == SqlType.PostgreSql ||
            sqlType == SqlType.MySql)
        {
            targetType = NormalizeServerType(
                sqlType,
                targetType);

            if (targetType.Equals(
                    "TEXT",
                    StringComparison.OrdinalIgnoreCase) ||
                targetType.Equals(
                    "LONGTEXT",
                    StringComparison.OrdinalIgnoreCase) ||
                targetType.Equals(
                    "BYTEA",
                    StringComparison.OrdinalIgnoreCase) ||
                targetType.Equals(
                    "LONGBLOB",
                    StringComparison.OrdinalIgnoreCase))
            {
                finalLength = null;
            }
        }

        return new DynamicClass.ColumnAddOptions
        {
            Name = column.Name,

            Type = targetType,

            Nullable = column.Nullable,

            Identity = column.Identity,

            DefaultSql = NormalizeDefault(
                sqlType,
                targetType,
                (fullCreate ? column.DefaultSql : null)
                    ?? column.DefaultValue?.ToString()),

            Length = finalLength,

            Precision =
                !isStringColumn && column.Precision > 0
                    ? (int?)column.Precision
                    : null,

            Scale =
                !isStringColumn && column.Scale > 0
                    ? (int?)column.Scale
                    : null
        };
    }

    //private static void SetColumnMetadataProperties(DynamicClass dc, Column column)
    //{
    //    foreach (PropertyInfo property in column.GetType().GetProperties())
    //    {
    //        if (property.Name == "Name" || property.Name == "DataType")
    //            continue;

    //        if (property.Name == "DisplayName" &&
    //            !string.IsNullOrWhiteSpace(Convert.ToString(dc.ReadExtendedProperty(property.Name, column.Name))))
    //            continue;

    //        object? val = property.GetValue(column);
    //        if (val == null)
    //            continue;

    //        string propertyValueString = val is string[] array
    //            ? string.Join(",", array)
    //            : val.ToString() ?? "";

    //        dc.SetColumnProperty(property.Name, column.Name, propertyValueString);
    //    }
    //}
    private static void SetColumnMetadataProperties(
    DynamicClass dc,
    Column column,
    List<(string Name, string? Column, string Value)>?
        metadata = null)
    {
        foreach (PropertyInfo property
                 in column.GetType().GetProperties())
        {
            if (property.Name == "Name" ||
                property.Name == "DataType")
            {
                continue;
            }

            // Preserve existing customized display names.
            if (property.Name == "DisplayName" &&
                !string.IsNullOrWhiteSpace(
                    Convert.ToString(
                        dc.ReadExtendedProperty(
                            property.Name, column.Name))))
            {
                continue;
            }

            object? val = property.GetValue(column);

            if (val == null)
                continue;

            string propertyValueString = val is string[] array
                ? string.Join(",", array)
                : val.ToString() ?? "";

            if (metadata != null)
            {
                // SQL Server: collect metadata.
                metadata.Add((
                    property.Name,
                    column.Name,
                    propertyValueString));
            }
            else
            {
                // Other databases: existing behavior.
                dc.SetColumnProperty(
                    property.Name,
                    column.Name,
                    propertyValueString);
            }
        }
    }

    public static void TryToCreateTable(string targetConnectionString)
        => TryToCreateTable(DefaultSqlType, targetConnectionString,
            DefaultSqlType == SqlType.PostgreSql && DefaultSchema == "dbo" ? "public" : DefaultSchema,
            Assembly.GetCallingAssembly(), null);

    private static void EnsureSchemaExists(SqlType sqlType, string schema, string connectionString)
    {
        if (string.IsNullOrWhiteSpace(schema))
            return;

        if (sqlType == SqlType.SqlServer && !schema.Equals("dbo", StringComparison.OrdinalIgnoreCase))
        {
            EnsureIdent(schema);
            using var conn = CreateConnection(sqlType, connectionString);
            conn.Open();
            string createSchemaSql = $@"IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = @schemaName)
                BEGIN
                    EXEC('CREATE SCHEMA [{schema}]');
                END;";
            using var cmd = conn.CreateCommand();
            cmd.CommandText = createSchemaSql;
            var p = cmd.CreateParameter();
            p.ParameterName = "@schemaName";
            p.Value = schema;
            cmd.Parameters.Add(p);
            cmd.ExecuteNonQuery();
        }
        else if (sqlType == SqlType.PostgreSql && !schema.Equals("public", StringComparison.OrdinalIgnoreCase))
        {
            EnsureIdent(schema);
            using var conn = CreateConnection(sqlType, connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"CREATE SCHEMA IF NOT EXISTS ""{schema}"";";
            cmd.ExecuteNonQuery();
        }
    }

    private static IEnumerable<Type> DiscoverTableSpecificationClasses(Assembly targetAssembly, string? targetNamespace)
    {
        var classes = targetAssembly.GetTypes().Where(t => t.IsClass && !t.IsNested);

        if (!string.IsNullOrWhiteSpace(targetNamespace))
        {
            classes = classes.Where(t => t.Namespace == targetNamespace);
        }

        // Return only classes that contain a nested static "Columns" class (case-insensitive)
        return classes.Where(t => t.GetNestedType("Columns", BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase) != null);
    }

    private static List<Column> GetColumns(Type columnsClass)
    {
        return columnsClass
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(x => x.FieldType == typeof(Column))
            .Select(x => (Column)x.GetValue(null)!)
            .OrderBy(x => x.Order)
            .ToList();
    }

    private static string MapDataType(SqlType sqlType, string? baseType, int maxLength, byte precision, byte scale)
    {
        string type = baseType ?? (sqlType == SqlType.Sqlite ? "INTEGER" : "int");

        if (sqlType == SqlType.Sqlite)
        {
            return type;
        }

        if (sqlType == SqlType.PostgreSql || sqlType == SqlType.MySql)
        {
            type = NormalizeServerType(sqlType, type);
            if (type.Contains('(') || type is "TEXT" or "LONGTEXT" or "BYTEA" or "LONGBLOB" or "BOOLEAN" or "INTEGER" or "BIGINT" or "SMALLINT" or "TIMESTAMP" or "DATETIME")
                return type;
        }

        if (maxLength > 0)
            return $"{type}({maxLength})";
        if (precision > 0 && scale > 0)
            return $"{type}({precision},{scale})";

        return type;
    }

    private static string NormalizeServerType(SqlType engine, string type)
    {
        string key = type.Trim().ToUpperInvariant();
        bool pg = engine == SqlType.PostgreSql;
        return key switch
        {
            "INT" => "INTEGER",
            "BIT" or "BOOLEAN" => "BOOLEAN",
            "DATETIME" or "DATETIME2" or "SMALLDATETIME" => pg ? "TIMESTAMP" : "DATETIME",
            "NVARCHAR(MAX)" or "VARCHAR(MAX)" or "NTEXT" => pg ? "TEXT" : "LONGTEXT",
            "VARBINARY(MAX)" or "IMAGE" => pg ? "BYTEA" : "LONGBLOB",
            "UNIQUEIDENTIFIER" => pg ? "UUID" : "CHAR(36)",
            "NVARCHAR" => "VARCHAR",
            "NCHAR" => "CHAR",
            "TINYINT" when pg => "SMALLINT",
            "FLOAT" when pg => "DOUBLE PRECISION",
            _ => type
        };
    }

    private static string? NormalizeDefault(SqlType engine, string type, string? value)
    {
        if (value == null || (engine != SqlType.PostgreSql && engine != SqlType.MySql))
            return value;
        if (type.Equals("BOOLEAN", StringComparison.OrdinalIgnoreCase))
        {
            string key = value.Trim().Trim('(', ')').ToUpperInvariant();
            if (key is "0" or "FALSE") return "FALSE";
            if (key is "1" or "TRUE") return "TRUE";
        }
        if (value.Trim().Equals("GETDATE()", StringComparison.OrdinalIgnoreCase))
            return "CURRENT_TIMESTAMP";
        return value;
    }

    #endregion

    #region Table Property Helpers

    /// <summary>
    /// Sets a table-level custom property across any supported SqlType.
    /// </summary>
    public static void SetTableProperty(SqlType sqlType, string connectionString, string schema, string tableName, string propertyName, object? value)
    {
        DynamicClass dc = new DynamicClass(schema, tableName, null, sqlType);
        dc.InstanceConnectionFactory = () => CreateConnection(sqlType, connectionString);
        dc.SetTableProperty(propertyName, value);
    }

    /// <summary>
    /// Reads a table-level custom property across any supported SqlType.
    /// </summary>
    public static object? GetTableProperty(SqlType sqlType, string connectionString, string schema, string tableName, string propertyName)
    {
        DynamicClass dc = new DynamicClass(schema, tableName, null, sqlType);
        dc.InstanceConnectionFactory = () => CreateConnection(sqlType, connectionString);
        return dc.GetTableProperty(propertyName);
    }

    #endregion
}
