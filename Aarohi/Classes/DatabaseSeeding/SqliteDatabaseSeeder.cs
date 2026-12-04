using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.Data.Sqlite;
using Aarohi.SQL;

namespace Aarohi.Classes.DatabaseSeeding;

public static class SqliteDatabaseSeeder
{
    public static void Initialize(
        string databasePath,
        Action initializeSchema,
        Func<DatabaseSeedBlueprint> loadBlueprint)
    {
        string path = Path.GetFullPath(databasePath);
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
        using var mutex = new Mutex(false, @"Global\Aarohi.DatabaseSeed." + hash);
        try { mutex.WaitOne(); }
        catch (AbandonedMutexException) { /* The previous initializer exited while holding the mutex. */ }

        try
        {
            string pendingPath = path + ".seed-pending";
            if (File.Exists(path) && !File.Exists(pendingPath))
            {
                initializeSchema();
                return;
            }

            DatabaseSeedBlueprint blueprint = loadBlueprint();
            Validate(blueprint);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var marker = File.Open(pendingPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
                marker.Flush(flushToDisk: true);

            initializeSchema();
            var settings = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWrite };
            using var connection = new SqliteConnection(settings.ConnectionString);
            connection.Open();
            Seed(connection, SqlType.Sqlite, null, blueprint);
            File.Delete(pendingPath);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    public static void Seed(DbConnection connection, SqlType engine, string? schema, DatabaseSeedBlueprint blueprint)
    {
        Validate(blueprint);
        using var transaction = connection.BeginTransaction();
        foreach (DatabaseSeedTable table in blueprint.Tables)
            InsertRows(connection, transaction, engine, schema, table);
        transaction.Commit();
    }

    private static void Validate(DatabaseSeedBlueprint blueprint)
    {
        if (blueprint?.Tables == null || blueprint.Tables.Length == 0)
            throw new InvalidDataException("The seed blueprint has no tables.");

        var tableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DatabaseSeedTable table in blueprint.Tables)
        {
            if (table == null || string.IsNullOrWhiteSpace(table.Name) || !tableNames.Add(table.Name) ||
                table.Columns == null || table.Columns.Length == 0 ||
                table.Columns.Any(string.IsNullOrWhiteSpace) ||
                table.Columns.Distinct(StringComparer.OrdinalIgnoreCase).Count() != table.Columns.Length ||
                table.Keys == null || table.Keys.Length == 0 || table.Keys.Distinct().Count() != table.Keys.Length ||
                table.Keys.Any(key => !table.Columns.Contains(key)) || table.Rows == null)
                throw new InvalidDataException("The seed blueprint contains an invalid table definition.");

            int[] keyIndexes = table.Keys.Select(key => Array.IndexOf(table.Columns, key)).ToArray();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] row in table.Rows)
            {
                if (row == null || row.Length != table.Columns.Length ||
                    keyIndexes.Any(index => string.IsNullOrWhiteSpace(row[index])) ||
                    !keys.Add(JsonSerializer.Serialize(keyIndexes.Select(index => row[index]))))
                    throw new InvalidDataException($"Seed table '{table.Name}' contains an invalid row or duplicate key.");
            }
        }
    }

    private static void InsertRows(DbConnection connection, DbTransaction transaction, SqlType engine,
        string? schema, DatabaseSeedTable table)
    {
        string Quote(string identifier) => DatabaseConnectionTarget.Quote(engine, identifier);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        string[] parameters = table.Columns.Select((_, index) => "@value" + index).ToArray();
        string columns = string.Join(", ", table.Columns.Select(Quote));
        string values = string.Join(", ", parameters);
        string match = string.Join(" AND ", table.Keys.Select(key =>
            $"{Quote(key)} = {parameters[Array.IndexOf(table.Columns, key)]}"));
        string target = schema == null ? Quote(table.Name) : $"{Quote(schema)}.{Quote(table.Name)}";
        command.CommandText = $"INSERT INTO {target} ({columns}) SELECT {values} " +
            $"WHERE NOT EXISTS (SELECT 1 FROM {target} WHERE {match})";
        foreach (string parameter in parameters)
        {
            var value = command.CreateParameter();
            value.ParameterName = parameter;
            value.DbType = System.Data.DbType.String;
            command.Parameters.Add(value);
        }

        foreach (string[] row in table.Rows)
        {
            for (int index = 0; index < row.Length; index++)
                command.Parameters[index].Value = (object)row[index] ?? DBNull.Value;
            command.ExecuteNonQuery();
        }
    }

}
