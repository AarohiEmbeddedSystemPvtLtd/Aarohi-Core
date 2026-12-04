using System;
using System.Data.Common;
using System.IO;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Npgsql;
using Aarohi.Classes;

namespace Aarohi.SQL;

public static class DatabaseConnectionTarget
{
    public static string GetDatabase(SqlType engine, string connectionString) => engine switch
    {
        SqlType.Sqlite => new SqliteConnectionStringBuilder(connectionString).DataSource,
        SqlType.SqlServer => new SqlConnectionStringBuilder(connectionString).InitialCatalog,
        SqlType.PostgreSql => new NpgsqlConnectionStringBuilder(connectionString).Database!,
        SqlType.MySql => (string)new DbConnectionStringBuilder { ConnectionString = connectionString }["Database"],
        _ => throw new ArgumentOutOfRangeException(nameof(engine))
    };

    public static DbConnection OpenCatalog(SqlType engine, string connectionString)
    {
        string catalogString;
        switch (engine)
        {
            case SqlType.SqlServer:
                catalogString = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" }.ConnectionString;
                break;
            case SqlType.PostgreSql:
                catalogString = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" }.ConnectionString;
                break;
            case SqlType.MySql:
                var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
                builder.Remove("Database");
                catalogString = builder.ConnectionString;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(engine));
        }

        return DatabaseConnectionWindow.CreateConnection(engine, catalogString);
    }

    public static bool Exists(DbConnection catalog, SqlType engine, string database)
    {
        using var command = catalog.CreateCommand();
        command.CommandText = engine switch
        {
            SqlType.SqlServer => "SELECT COUNT(*) FROM sys.databases WHERE name = @name",
            SqlType.PostgreSql => "SELECT COUNT(*) FROM pg_database WHERE datname = @name",
            SqlType.MySql => "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name = @name",
            _ => throw new ArgumentOutOfRangeException(nameof(engine))
        };
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@name";
        parameter.Value = database;
        command.Parameters.Add(parameter);
        return Convert.ToInt64(command.ExecuteScalar()) > 0;
    }

    public static void Create(DbConnection catalog, SqlType engine, string database)
    {
        using var command = catalog.CreateCommand();
        command.CommandText = "CREATE DATABASE " + Quote(engine, database);
        command.ExecuteNonQuery();
    }

    internal static string Quote(SqlType engine, string identifier) => engine switch
    {
        SqlType.SqlServer => "[" + identifier.Replace("]", "]]") + "]",
        SqlType.MySql => "`" + identifier.Replace("`", "``") + "`",
        _ => "\"" + identifier.Replace("\"", "\"\"") + "\""
    };
}
