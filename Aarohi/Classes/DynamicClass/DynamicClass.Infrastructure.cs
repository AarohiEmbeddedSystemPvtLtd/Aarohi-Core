using Aarohi.Core.Logger;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static Aarohi.Core.Exceptions;

namespace Aarohi.Classes
{
    public sealed partial class DynamicClass
    {

        #region Helpers / infrastructure

        // Method: GetColumnNames
        /// <summary>
        /// Returns user-facing column names sorted by display name. If <paramref name="tablenameWant"/> is true,
        /// each entry is prefixed with the table display name (e.g., "Table ? Column").
        /// </summary>
        /// <param name="tablenameWant">Whether to prefix names with the table display name.</param>
        /// <returns>Array of friendly names.</returns>
        public string[] GetColumnNames(bool tablenameWant = true)
        {
            var cols = GetColumns() ?? new List<ColumnInfo>();
            var tableVerbose = tablenameWant ? GetTableDisplayName() : string.Empty;

            var names = cols
                .Select(c => new
                {
                    Orig = c.Name,
                    Verbose = string.IsNullOrWhiteSpace(c.DisplayName) ? c.Name : c.DisplayName
                })
                .OrderBy(x => x.Verbose, StringComparer.OrdinalIgnoreCase)
                .Select(x => tablenameWant ? $"{tableVerbose} -> {x.Verbose}" : x.Verbose)
                .ToArray();

            return names;
        }

        // Method: GetColumnNamesOrignal
        /// <summary>
        /// Returns the original database column names in case-insensitive sorted order.
        /// </summary>
        /// <returns>Array of original column names.</returns>
        public string[] GetColumnNamesOrignal()
        {
            var columns = (GetColumns() ?? new List<ColumnInfo>())
                .Select(c => c.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Select(n =>
                {
                    return n;
                });

            return columns.ToArray();
        }

        /// <summary>
        /// Compares two column values for equality to determine whether an UPDATE statement must include this column.
        /// Fully backward compatible across all primitive types, numbers, dates, and binary (byte[] / SqlBinary) arrays.
        /// </summary>
        private static bool ValueEquals(object? a, object? b)
        {
            if (a == null || a == DBNull.Value) a = null;
            if (b == null || b == DBNull.Value) b = null;
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;

            // 1. Binary comparison (supports raw byte[] and SqlBinary seamlessly without boxing/casting exceptions)
            byte[]? bytesA = TryExtractByteArray(a);
            byte[]? bytesB = TryExtractByteArray(b);
            if (bytesA != null || bytesB != null)
            {
                if (bytesA == null || bytesB == null) return false;
                return BinaryEquals(bytesA, bytesB);
            }

            // 2. Numeric comparison (preserves decimal/integer normalization)
            var ta = a.GetType();
            var tb = b.GetType();
            if (IsNumericType(ta.Name) && IsNumericType(tb.Name))
                return Convert.ToDecimal(a).Equals(Convert.ToDecimal(b));

            // 3. DateTime ISO 8601 comparison
            if (a is DateTime da && b is DateTime db)
                return da.ToString("O").Equals(db.ToString("O"), StringComparison.Ordinal);

            // 4. Fallback string representation comparison for all remaining types
            return string.Equals(Convert.ToString(a), Convert.ToString(b), StringComparison.Ordinal);
        }

        /// <summary>
        /// Safely extracts the underlying byte array from either byte[] or System.Data.SqlTypes.SqlBinary.
        /// Returns null if the value is not a binary representation or if SqlBinary.IsNull is true.
        /// </summary>
        private static byte[]? TryExtractByteArray(object? value)
        {
            if (value is byte[] bytes)
                return bytes;

            if (value is System.Data.SqlTypes.SqlBinary sqlBinary)
                return sqlBinary.IsNull ? null : sqlBinary.Value;

            return null;
        }

        /// <summary>
        /// Performs an element-by-element byte array comparison with early length exit.
        /// 100% backward compatible across all .NET runtime versions without external package requirements.
        /// </summary>
        private static bool BinaryEquals(byte[] a, byte[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a.Length != b.Length) return false;

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private DataRow? GetRowByKey(DbConnection cn, object? keyVal)
        {
            var physicalTable = ResolveTableName(cn);
            var columns = GetColumns() ?? new List<ColumnInfo>();
            var physicalKeyColumn = ResolveKeyColumnName(columns);

            var sql = (SqlType == SqlType.Sqlite || SqlType == SqlType.PostgreSql || SqlType == SqlType.MySql)
                ? $"SELECT * FROM {FormatTableName()} WHERE {QSafe(physicalKeyColumn)} = @k LIMIT 1"
                : $"SELECT TOP (1) * FROM [{Schema}].[{physicalTable}] WHERE {QSafe(physicalKeyColumn)} = @k";

            using var cmd = CreateCommand(cn, sql);
            AddCommandParameter(cmd, "@k", keyVal ?? DBNull.Value);
            var dt = ExecuteDataTable(cmd);
            return dt.Rows.Count > 0 ? dt.Rows[0] : null;
        }

        private string BuildChangeSummary(DataRow existing)
        {
            var columns = GetColumns() ?? new List<ColumnInfo>();
            var physicalValues = ResolveValuesToPhysicalColumns(columns);
            var physicalKeyColumn = ResolveKeyColumnName(columns);
            var lines = new List<string>();

            foreach (var kv in physicalValues)
            {
                var col = kv.Key;
                if (col.Equals(physicalKeyColumn, StringComparison.OrdinalIgnoreCase)) continue; // skip PK
                if (!existing.Table.Columns.Contains(col)) continue;

                var oldVal = existing[col];
                var newVal = kv.Value ?? DBNull.Value;

                if (!ValueEquals(oldVal, newVal))
                {
                    byte[]? oldB = TryExtractByteArray(oldVal);
                    byte[]? newB = TryExtractByteArray(newVal);

                    string oldS = oldVal == DBNull.Value ? "NULL" : (oldB != null ? $"<binary {oldB.Length} bytes>" : Convert.ToString(oldVal) ?? "");
                    string newS = newVal == DBNull.Value ? "NULL" : (newB != null ? $"<binary {newB.Length} bytes>" : Convert.ToString(newVal) ?? "");
                    lines.Add($"{col}: {oldS}  ->  {newS}");
                }
            }

            if (lines.Count == 0) return "(No changes detected)";
            // keep the box reasonable
            const int maxLines = 15;
            if (lines.Count > maxLines)
            {
                var head = lines.Take(maxLines).ToList();
                head.Add($"… (+{lines.Count - maxLines} more)");
                return string.Join(Environment.NewLine, head);
            }
            return string.Join(Environment.NewLine, lines);
        }

        public sealed class ColumnDef
        {
            public string Name { get; set; } = "";
            public string SqlType { get; set; } = "nvarchar(max)";
            public bool Nullable { get; set; } = true;
            public bool Identity { get; set; } = false;
            public bool PrimaryKey { get; set; } = false;

            public void Validate()
            {
                if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("ColumnDef.Name required.");
                if (string.IsNullOrWhiteSpace(SqlType)) throw new ArgumentException("ColumnDef.SqlType required.");
            }
        }

        public sealed class ColumnInfo
        {
            public string ParentTable { get; set; } = "";
            public bool IsPrimaryKey { get; set; }
            public string Name { get; set; } = ""; // Want
            public string DataType { get; set; } = ""; // want
            public short MaxLength { get; set; }
            public byte Precision { get; set; } // want
            public byte Scale { get; set; } // want
            public bool Nullable { get; set; }
            public bool Identity { get; set; }
            public string? DefaultSql { get; set; }
            public object? DefaultValue { get; set; }
            public string? CheckDefinition { get; set; }
            public string? SoftUsedName { get; set; }
            public string? SoftName { get; set; }
            public string[]? Options { get; set; }
            public bool HasOptions { get; set; }

            // FK:
            public bool IsForeignKey { get; set; }
            public string? ForeignKeyName { get; set; }
            public string? ReferencedTable { get; set; }
            public string? ReferencedColumn { get; set; }

            // Verbose // want all
            public string? DisplayName { get; set; }
            public string? Description { get; set; }
            public string? Unit { get; set; }
            public string? DefaultUnit { get; set; }
            public string? InputUnit { get; set; }
            public string? LastUsedUnit { get; set; }
            public string? ShowUnit { get; set; }
            public string? ReportUnit { get; set; }
            public bool? DatagridShow { get; set; }
            public bool? ShowInOnePhase { get; set; }
            public bool? ShowInThreePhase { get; set; }
            public bool? HideInCrudForm { get; set; }
            public string? Format { get; set; }
            public string? Parameter { get; set; }
            public string? Group { get; set; }
            public bool? IsRequired { get; set; }
            public int? Order { get; set; }
            public bool? Visible { get; set; }

            // Meta
            public Dictionary<string, object?> CustomProperties { get; set; } = new();
        }

        public bool SetCustomColumnProperty(string column, string propertyName, object? value)
            => UpsertExtendedProperty(propertyName, value, column);

        public object? GetCustomColumnProperty(string column, string propertyName)
            => ReadExtendedProperty(propertyName, column);

        public string? GetCustomColumnPropertyString(string column, string propertyName)
            => Convert.ToString(ReadExtendedProperty(propertyName, column));

        public bool? GetCustomColumnPropertyBool(string column, string propertyName)
        {
            var v = ReadExtendedProperty(propertyName, column);
            if (v == null || v == DBNull.Value) return null;

            var s = Convert.ToString(v)?.Trim();
            if (string.IsNullOrWhiteSpace(s)) return null;

            if (bool.TryParse(s, out bool b))
                return b;

            if (s == "1") return true;
            if (s == "0") return false;

            return null;
        }

        public int? GetCustomColumnPropertyInt(string column, string propertyName)
        {
            var v = ReadExtendedProperty(propertyName, column);
            if (v == null || v == DBNull.Value) return null;

            if (int.TryParse(Convert.ToString(v), out int n))
                return n;

            return null;
        }

        public static bool ThrowOnError { get; set; } = true;

        private T SafeExecute<T>(string op, Func<Dictionary<string, object>, T> body)
        {
            var ctx = NewExtras(op);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                LastErrorMessage = null;
                LastException = null;

                var result = body(ctx);

                sw.Stop();
                ctx["durationMs"] = sw.ElapsedMilliseconds;
                return result;
            }
            catch (Exception ex)
            {
                sw.Stop();
                LastErrorMessage = ex.Message;
                LastException = ex;

                ctx["durationMs"] = sw.ElapsedMilliseconds;
                ctx["error"] = ex.Message;
                ctx["exception"] = ex.GetType().FullName ?? "";

                WriteLog(LogLevel.Error, $"{op} failed", LogSource, ex, ctx);

                if (ThrowOnError) throw;
                return default!;
            }
        }

        // ---------- Async infrastructure ----------
        public delegate Task<bool> ConfirmUpdateAsync(string changeSummary, CancellationToken ct);

        private async Task<DbConnection> OpenAsync(CancellationToken ct = default)
        {
            var cn = ResolveFactory().Invoke();
            if (cn.State != ConnectionState.Open)
                await cn.OpenAsync(ct).ConfigureAwait(false);
            return cn;
        }

        private async Task<T> SafeExecuteAsync<T>(string op, Func<Dictionary<string, object>, Task<T>> bodyAsync)
        {
            var ctx = NewExtras(op);
            var sw = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                LastErrorMessage = null;
                LastException = null;

                var result = await bodyAsync(ctx).ConfigureAwait(false);

                sw.Stop();
                ctx["durationMs"] = sw.ElapsedMilliseconds;

                return result;
            }
            catch (Exception ex)
            {
                sw.Stop();
                LastErrorMessage = ex.Message;
                LastException = ex;

                ctx["durationMs"] = sw.ElapsedMilliseconds;
                ctx["error"] = ex.Message;
                ctx["exception"] = ex.GetType().FullName ?? "";

                WriteLog(LogLevel.Error, $"{op} failed", LogSource, ex, ctx);
                return default!;
            }
        }

        private Dictionary<string, object> NewExtras(string op) => new(StringComparer.OrdinalIgnoreCase)
        {
            ["operation"] = op,
            ["sqlType"] = SqlType.ToString(),
            ["schema"] = Schema,
            ["table"] = Table,
            ["keyColumn"] = KeyColumn,
            ["timestamp"] = DateTimeOffset.Now.ToString("o")
        };

        private void AddCommonExtras(Dictionary<string, object> extras, params (string key, object? val)[] pairs)
        {
            foreach (var (k, v) in pairs) extras[k] = v ?? "";
        }

        private DbConnection Open()
        {
            var cn = ResolveFactory().Invoke();

            if (cn.State != ConnectionState.Open)
                cn.Open();

            return cn;
        }

        private static readonly Regex ValidIdent = new(@"^[A-Za-z0-9][A-Za-z0-9_]*$", RegexOptions.Compiled);

        private static void EnsureIdent(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || !ValidIdent.IsMatch(name))
                throw new ArgumentException($"Invalid identifier: {name}");
        }

        public static string QuoteIdent(string ident, SqlType sqlType)
        {
            EnsureIdent(ident);
            return sqlType switch
            {
                SqlType.Sqlite => $"\"{ident}\"",
                SqlType.MySql => $"`{ident}`",
                SqlType.PostgreSql => $"\"{ident}\"",
                _ => $"[{ident}]"
            };
        }

        public string QSafe(string ident) => QuoteIdent(ident, SqlType);

        private string Q(string ident) => QSafe(ident);

        public string FormatTableName() => FormatTableName(Schema, ResolveTableName(), SqlType);

        //public static string ResolveSchema(string? schema, SqlType sqlType)
        //{
        //    if (sqlType == SqlType.PostgreSql)
        //    {
        //        if (string.IsNullOrWhiteSpace(schema) || schema.Equals("dbo", StringComparison.OrdinalIgnoreCase) || schema.Equals("main", StringComparison.OrdinalIgnoreCase))
        //            return "public";
        //        return schema;
        //    }
        //    if (sqlType == SqlType.Sqlite)
        //    {
        //        return "main";
        //    }
        //    return string.IsNullOrWhiteSpace(schema) ? "dbo" : schema;
        //}

        public static string ResolveSchema(
            string? schema,
            SqlType sqlType)
        {
            return ResolveSchema(schema, sqlType, null);
        }

        public static string ResolveSchema(
            string? schema,
            SqlType sqlType,
            string? databaseName)
        {
            bool isDefaultSchema =
                string.IsNullOrWhiteSpace(schema) ||
                schema.Equals("dbo",
                    StringComparison.OrdinalIgnoreCase);

            switch (sqlType)
            {
                case SqlType.Sqlite:
                    return "main";

                case SqlType.PostgreSql:
                    return isDefaultSchema ||
                           string.Equals(schema, "main",
                               StringComparison.OrdinalIgnoreCase)
                        ? "public"
                        : schema!;

                case SqlType.MySql:
                    return isDefaultSchema
                        ? databaseName ?? string.Empty
                        : schema!;

                case SqlType.SqlServer:
                    return string.IsNullOrWhiteSpace(schema)
                        ? "dbo"
                        : schema;

                default:
                    throw new NotSupportedException(
                        $"Unsupported database engine: {sqlType}");
            }
        }


        public static string FormatTableName(string schema, string table, SqlType sqlType)
        {
            EnsureIdent(table);
            var s = ResolveSchema(schema, sqlType);
            return sqlType switch
            {
                SqlType.Sqlite => $"\"{table}\"",
                SqlType.MySql => string.IsNullOrWhiteSpace(schema) || schema.Equals("dbo", StringComparison.OrdinalIgnoreCase)
                    ? $"`{table}`" : $"`{s}`.`{table}`",
                SqlType.PostgreSql => $"\"{s}\".\"{table}\"",
                _ => $"[{s}].[{table}]"
            };
        }

        // Generic ADO.NET Helpers
        private static DbCommand CreateCommand(DbConnection cn, string sql, DbTransaction? tx = null)
        {
            var cmd = cn.CreateCommand();
            cmd.CommandText = sql;
            if (tx != null)
                cmd.Transaction = tx;
            return cmd;
        }

        private static DbParameter AddCommandParameter(DbCommand cmd, string name, object? value, DbType? dbType = null)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name.StartsWith("@") ? name : "@" + name;
            p.Value = value ?? DBNull.Value;

            if (dbType.HasValue)
            {
                p.DbType = dbType.Value;
            }
            else if (value != null && value != DBNull.Value)
            {
                if (value is int) p.DbType = DbType.Int32;
                else if (value is long) p.DbType = DbType.Int64;
                else if (value is short) p.DbType = DbType.Int16;
                else if (value is byte) p.DbType = DbType.Byte;
                else if (value is decimal) p.DbType = DbType.Decimal;
                else if (value is double) p.DbType = DbType.Double;
                else if (value is float) p.DbType = DbType.Single;
                else if (value is bool) p.DbType = DbType.Boolean;
                else if (value is DateTime) p.DbType = DbType.DateTime2;
                else if (value is TimeSpan) p.DbType = DbType.Time;
                else if (value is byte[]) p.DbType = DbType.Binary;
                else if (value is Guid) p.DbType = DbType.Guid;
                else p.DbType = DbType.String;
            }

            cmd.Parameters.Add(p);
            return p;
        }

        private static DbType TypeToDbType(Type t)
        {
            var underlying = Nullable.GetUnderlyingType(t) ?? t;
            if (underlying == typeof(int)) return DbType.Int32;
            if (underlying == typeof(long)) return DbType.Int64;
            if (underlying == typeof(short)) return DbType.Int16;
            if (underlying == typeof(byte)) return DbType.Byte;
            if (underlying == typeof(decimal)) return DbType.Decimal;
            if (underlying == typeof(double)) return DbType.Double;
            if (underlying == typeof(float)) return DbType.Single;
            if (underlying == typeof(bool)) return DbType.Boolean;
            if (underlying == typeof(DateTime)) return DbType.DateTime2;
            if (underlying == typeof(TimeSpan)) return DbType.Time;
            if (underlying == typeof(byte[])) return DbType.Binary;
            if (underlying == typeof(Guid)) return DbType.Guid;
            return DbType.String;
        }

        private static DataTable ExecuteDataTable(DbCommand cmd)
        {
            using var reader = cmd.ExecuteReader();
            var dt = new DataTable();
            dt.Load(reader);
            return dt;
        }

        private static async Task<DataTable> ExecuteDataTableAsync(DbCommand cmd, CancellationToken ct = default)
        {
            using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            var dt = new DataTable();
            dt.Load(reader);
            return dt;
        }

        private static bool TableExists(DbConnection cn, DbTransaction? tx, string schema, string table, SqlType sqlType)
        {
            if (sqlType == SqlType.Sqlite)
            {
                using var cmd = CreateCommand(cn, "SELECT CASE WHEN EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name=@t) THEN 1 ELSE 0 END", tx);
                AddCommandParameter(cmd, "@t", table);
                return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
            }
            else if (sqlType == SqlType.PostgreSql)
            {
                var s = ResolveSchema(schema, sqlType);
                using var cmd = CreateCommand(cn,
                    "SELECT CASE WHEN EXISTS(SELECT 1 FROM information_schema.tables WHERE table_schema=@s AND table_name=@t) THEN 1 ELSE 0 END",
                    tx);
                AddCommandParameter(cmd, "@s", s);
                AddCommandParameter(cmd, "@t", table);
                return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
            }
            else if (sqlType == SqlType.MySql)
            {
                var s = string.IsNullOrWhiteSpace(schema) ||
                        schema.Equals("dbo",
                            StringComparison.OrdinalIgnoreCase)
                    ? cn.Database
                    : schema;

                using var cmd = CreateCommand(cn,
                    @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM information_schema.TABLES
                WHERE TABLE_SCHEMA = @s 
                AND TABLE_NAME = @t
                AND TABLE_TYPE = 'BASE TABLE'
            ) THEN 1 ELSE 0 END", tx);

                AddCommandParameter(cmd, "@s", s);
                AddCommandParameter(cmd, "@t", table);

                return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
            }
            else
            {
                using var cmd = CreateCommand(cn,
                    "SELECT CASE WHEN EXISTS(SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE t.name=@t AND s.name=@s) THEN 1 ELSE 0 END",
                    tx);
                AddCommandParameter(cmd, "@t", table);
                AddCommandParameter(cmd, "@s", schema);
                return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
            }
        }
        internal HashSet<string> EnsureDeclaredTable(List<ColumnAddOptions> options,string[] keys)
        {
            var spec = new Dictionary<string, ColumnDef>(StringComparer.OrdinalIgnoreCase);

            var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var o in options)
            {
                EnsureIdent(o.Name);

                spec.Add(o.Name, new ColumnDef
                {
                    Name = o.Name,
                    SqlType = ComposeTypeSql(o),

                    PrimaryKey = keys.Contains(o.Name,StringComparer.OrdinalIgnoreCase),

                    Nullable = o.Nullable,
                    Identity = o.Identity
                });

                if (!string.IsNullOrWhiteSpace(o.DefaultSql))
                    defaults.Add(o.Name, o.DefaultSql);
            }

            var sql = BuildDeclaredCreateSql( Schema,Table,spec.Values.ToArray(),defaults,SqlType);

            using var cn = Open();

            bool exists = TableExists(cn, null, Schema, Table, SqlType);

            if (!exists)
            {
                using var create = CreateCommand(cn, sql);

                create.ExecuteNonQuery();

                InvalidateColumnMetadataCache();
            }

            // Verify existing primary key columns.
            var actual = ReadDeclaredKey(cn);

            if (!actual.SequenceEqual(keys, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Key mismatch on {Table}. " +
                    $"Expected ({string.Join(", ", keys)}), " +
                    $"found ({string.Join(", ", actual)}). " +
                    "Review the schema separately.");
            }

            if (!exists)
            {
                return new HashSet<string>(spec.Keys,StringComparer.Ordinal);
            }

            var names = new HashSet<string>(StringComparer.Ordinal);

            bool sqlite = SqlType == SqlType.Sqlite;

            using var columns = CreateCommand( cn,
                sqlite
                    ? $"PRAGMA table_info({QSafe(Table)})"
                    : "SELECT COLUMN_NAME " +
                      "FROM INFORMATION_SCHEMA.COLUMNS " +
                      "WHERE TABLE_SCHEMA = @s " +
                      "AND TABLE_NAME = @t");

            if (!sqlite)
            {
                AddCommandParameter(columns,"@s",ResolveSchema(Schema, SqlType, cn.Database));

                AddCommandParameter(columns,"@t",Table);
            }

            using var reader = columns.ExecuteReader();

            while (reader.Read())
            {
                names.Add(reader.GetString(sqlite ? 1 : 0));
            }

            return names;
        }

        private static string BuildDeclaredCreateSql(string schema,string table,ColumnDef[] columns,Dictionary<string, string> defaults,SqlType engine)
        {
            if (columns.Length == 0)
            {
                throw new InvalidOperationException("A table needs columns.");
            }

            if (!string.IsNullOrWhiteSpace(schema))
                EnsureIdent(schema);

            var keys = columns.Where(c => c.PrimaryKey).ToArray();

            var parts = new List<string>();

            if (columns.Count(c => c.Identity) > 1)
            {
                throw new InvalidOperationException("Use at most one identity column.");
            }

            foreach (var c in columns)
            {
                c.Validate();

                string name = QuoteIdent(c.Name, engine);

                string type = engine switch
                {
                    SqlType.SqlServer => c.SqlType,

                    SqlType.Sqlite => MapSqlTypeToSqlite(c.SqlType),

                    SqlType.PostgreSql => MapSqlTypeToPostgreSql(c.SqlType),

                    SqlType.MySql => MapSqlTypeToMySql(c.SqlType),

                    _ => throw new NotSupportedException(engine.ToString())
                };

                string identity = "";

                if (c.Identity)
                {
                    if (defaults.ContainsKey(c.Name))
                    {
                        throw new InvalidOperationException(
                            $"{name} cannot have identity and a default.");
                    }

                    identity = engine switch
                    {
                        SqlType.SqlServer => " IDENTITY(1,1)",

                        SqlType.PostgreSql => " GENERATED BY DEFAULT AS IDENTITY",

                        SqlType.MySql when keys.FirstOrDefault() == c => " AUTO_INCREMENT",

                        SqlType.MySql => throw new NotSupportedException(
                                $"{name} must start the MySQL key " +"for AUTO_INCREMENT."),

                        SqlType.Sqlite => throw new NotSupportedException($"{name} needs a single SQLite " + "INTEGER PRIMARY KEY for AUTOINCREMENT."),

                        _ => throw new NotSupportedException(engine.ToString())
                    };
                }

                string nullable = c.PrimaryKey || c.Identity || !c.Nullable ? " NOT NULL"
                        : " NULL";

                string defaultSql =defaults.TryGetValue(c.Name, out var value)? $" DEFAULT {value}"
                        : "";

                string modifiers =engine == SqlType.MySql ? nullable + identity : identity + nullable;

                parts.Add($"{name} {type}{modifiers}{defaultSql}");
            }

            // Generate one primary key constraint
            // containing all marked primary key columns.
            if (keys.Length > 0)
            {
                var names = keys.Select(c => QuoteIdent(c.Name, engine));

                parts.Add($"PRIMARY KEY ({string.Join(", ", names)})");
            }

            return
                $"CREATE TABLE {FormatTableName(schema, table, engine)} " +
                $"(\n  {string.Join(",\n  ", parts)}\n);";
        }

        private string[] ReadDeclaredKey(DbConnection cn)
        {
            if (SqlType == SqlType.Sqlite)
            {
                using var cmd = CreateCommand(
                    cn,
                    $"PRAGMA table_info({QSafe(Table)})");

                using var reader = cmd.ExecuteReader();

                var ordered = new SortedDictionary<int, string>();

                while (reader.Read())
                {
                    int pos = Convert.ToInt32(reader["pk"]);

                    if (pos > 0)
                    {
                        ordered.Add(
                            pos,
                            Convert.ToString(reader["name"])!);
                    }
                }

                return ordered.Values.ToArray();
            }

            const string query = @"
        SELECT k.COLUMN_NAME
        FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS t
        JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE k
          ON t.CONSTRAINT_SCHEMA = k.CONSTRAINT_SCHEMA
         AND t.CONSTRAINT_NAME = k.CONSTRAINT_NAME
         AND t.TABLE_SCHEMA = k.TABLE_SCHEMA
         AND t.TABLE_NAME = k.TABLE_NAME
        WHERE t.TABLE_SCHEMA = @s
          AND t.TABLE_NAME = @t
          AND t.CONSTRAINT_TYPE = 'PRIMARY KEY'
        ORDER BY k.ORDINAL_POSITION";

            using var command = CreateCommand(cn, query);

            AddCommandParameter(command,"@s",ResolveSchema(Schema, SqlType, cn.Database));

            AddCommandParameter(command,"@t",Table);

            using var rows = command.ExecuteReader();

            var names = new List<string>();

            while (rows.Read())
            {
                names.Add(rows.GetString(0));
            }

            return names.ToArray();
        }

        private static void CreateTableInternal(DbConnection cn, DbTransaction? tx, string schema, string table, Dictionary<string, ColumnDef> spec, string pkName, SqlType sqlType)
        {
            foreach (var kv in spec) kv.Value.Validate();

            // Handle composite primary key table creation.
            if (spec.Values.Count(x => x.PrimaryKey) > 1)
            {
                var sql = BuildDeclaredCreateSql(
                    schema,
                    table,
                    spec.Values.ToArray(),
                    new Dictionary<string, string>(),
                    sqlType);

                using var cmd = CreateCommand(cn, sql, tx);

                cmd.ExecuteNonQuery();

                return;
            }

            if (sqlType == SqlType.Sqlite)
            {
                var pk = spec.Values.FirstOrDefault(x => x.PrimaryKey)
                         ?? (spec.TryGetValue(pkName, out var d) ? d : null);

                var defs = spec.Values.Select(c =>
                {
                    if (c == pk && (c.Identity || c.SqlType.IndexOf("int", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return $"\"{c.Name}\" INTEGER PRIMARY KEY AUTOINCREMENT";
                    }
                    var isPk = c == pk ? " PRIMARY KEY" : "";
                    return $"\"{c.Name}\" {MapSqlTypeToSqlite(c.SqlType)}{isPk} {(c.Nullable ? "NULL" : "NOT NULL")}";
                });

                var sql = $"CREATE TABLE \"{table}\" (\n  {string.Join(",\n  ", defs)}\n);";
                using var cmd = CreateCommand(cn, sql, tx);
                cmd.ExecuteNonQuery();
            }
            else if (sqlType == SqlType.PostgreSql)
            {
                var s = ResolveSchema(schema, sqlType);
                var pk = spec.Values.FirstOrDefault(x => x.PrimaryKey)
                         ?? (spec.TryGetValue(pkName, out var d) ? d : null);

                var defs = spec.Values.Select(c =>
                {
                    if (c == pk && (c.Identity || c.SqlType.IndexOf("int", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return $"\"{c.Name}\" BIGSERIAL PRIMARY KEY";
                    }
                    var isPk = c == pk ? " PRIMARY KEY" : "";
                    return $"\"{c.Name}\" {MapSqlTypeToPostgreSql(c.SqlType)}{isPk} {(c.Nullable ? "NULL" : "NOT NULL")}";
                });

                var sql = $"CREATE TABLE \"{s}\".\"{table}\" (\n  {string.Join(",\n  ", defs)}\n);";
                using var cmd = CreateCommand(cn, sql, tx);
                cmd.ExecuteNonQuery();
            }

            else if (sqlType == SqlType.MySql)
            {
                var pk = spec.Values.FirstOrDefault(x => x.PrimaryKey)
                         ?? (spec.TryGetValue(pkName, out var d) ? d : null);

                var defs = spec.Values.Select(c =>
                {
                    string columnName = QuoteIdent(c.Name, sqlType);

                    string dataType = MapSqlTypeToMySql(c.SqlType);

                    string identity = c.Identity
                        ? " AUTO_INCREMENT"
                        : "";

                    string nullable = c == pk || c.Identity
                        ? " NOT NULL"
                        : c.Nullable ? " NULL" : " NOT NULL";

                    return $"{columnName} {dataType}{nullable}{identity}";
                });

                string pkSql = pk == null
                    ? ""
                    : $", PRIMARY KEY ({QuoteIdent(pk.Name, sqlType)})";

                string tableName = FormatTableName(
                    schema, table, sqlType);

                string sql =
                    $"CREATE TABLE {tableName} " +
                    $"(\n  {string.Join(",\n  ", defs)}{pkSql}\n);";

                using var cmd = CreateCommand(cn, sql, tx);

                cmd.ExecuteNonQuery();
            }

            else
            {
                var defs = spec.Values.Select(c =>
                    $"[{c.Name}] {c.SqlType}{(c.Identity ? " IDENTITY(1,1)" : "")} {(c.Nullable ? "NULL" : "NOT NULL")}");
                var pk = spec.Values.FirstOrDefault(x => x.PrimaryKey)
                         ?? (spec.TryGetValue(pkName, out var d) ? d : null);
                var pkSql = pk is null ? "" : $", CONSTRAINT PK_{table} PRIMARY KEY ([{pk.Name}])";

                var sql = $"CREATE TABLE [{schema}].[{table}] (\n  {string.Join(",\n  ", defs)}{pkSql}\n);";
                using var cmd = CreateCommand(cn, sql, tx);
                cmd.ExecuteNonQuery();
            }
        }


        private static string MapSqlTypeToMySql(string sqlType)
        {
            if (string.IsNullOrWhiteSpace(sqlType))
                return "TEXT";

            var lower = sqlType.Trim().ToLowerInvariant();

            if (lower == "int" || lower == "integer")
                return "INT";

            if (lower == "bigint")
                return "BIGINT";

            if (lower == "smallint")
                return "SMALLINT";

            if (lower == "tinyint")
                return "TINYINT UNSIGNED";

            if (lower == "bit" ||
                lower == "bool" ||
                lower == "boolean")
                return "BOOLEAN";

            if (lower.StartsWith("decimal") ||
                lower.StartsWith("numeric"))
                return lower.ToUpperInvariant();

            if (lower == "money")
                return "DECIMAL(19,4)";

            if (lower == "smallmoney")
                return "DECIMAL(10,4)";

            if (lower.StartsWith("float") ||
                lower == "double")
                return "DOUBLE";

            if (lower == "real")
                return "FLOAT";


            if (lower.StartsWith("datetime2") ||
                lower.StartsWith("datetime") ||
                lower == "smalldatetime")
                return "DATETIME";


            if (lower == "date")
                return "DATE";


            if (lower.StartsWith("time") &&
                !lower.StartsWith("timestamp"))
                return "TIME";


            if (lower == "uniqueidentifier" ||
                lower == "uuid")
                return "CHAR(36)";

            if (lower.StartsWith("nvarchar") ||
                lower.StartsWith("varchar"))
            {
                if (lower.Contains("max"))
                    return "LONGTEXT";

                if (lower.Contains("("))
                    return lower.Replace("nvarchar", "varchar")
                                .ToUpperInvariant();

                return "VARCHAR(255)";
            }

            if (lower.StartsWith("nchar") ||
                lower.StartsWith("char"))
            {
                if (lower.Contains("("))
                    return lower.Replace("nchar", "char")
                                .ToUpperInvariant();

                return "CHAR(1)";
            }

            if (lower.StartsWith("varbinary"))
            {
                if (lower.Contains("max"))
                    return "LONGBLOB";

                return lower.Contains("(")
                    ? lower.ToUpperInvariant()
                    : "VARBINARY(255)";
            }

            if (lower.StartsWith("binary"))
                return lower.Contains("(")
                    ? lower.ToUpperInvariant()
                    : "BINARY(1)";

            if (lower == "image")
                return "LONGBLOB";

            if (lower == "ntext" || lower == "xml")
                return "LONGTEXT";

            if (lower == "timestamp" ||
                lower == "rowversion")
            {
                throw new NotSupportedException(
                    "SQL Server rowversion requires explicit MySQL mapping.");
            }

            return sqlType;
        }

        private static string MapSqlTypeToSqlite(string sqlType)
        {
            if (string.IsNullOrWhiteSpace(sqlType)) return "TEXT";
            var lower = sqlType.ToLowerInvariant();
            if (lower.Contains("int")) return "INTEGER";
            if (lower.Contains("char") || lower.Contains("text") || lower.Contains("uniqueidentifier") || lower.Contains("date") || lower.Contains("time")) return "TEXT";
            if (lower.Contains("blob") || lower.Contains("binary") || lower.Contains("image")) return "BLOB";
            if (lower.Contains("decimal") || lower.Contains("numeric") || lower.Contains("float") || lower.Contains("real") || lower.Contains("money")) return "NUMERIC";
            if (lower.Contains("bit") || lower.Contains("bool")) return "INTEGER";
            return "TEXT";
        }

        private static string MapSqlTypeToPostgreSql(string sqlType)
        {
            if (string.IsNullOrWhiteSpace(sqlType)) return "text";
            var lower = sqlType.Trim().ToLowerInvariant();
            if (lower.StartsWith("int") || lower == "integer") return "integer";
            if (lower.StartsWith("bigint")) return "bigint";
            if (lower.StartsWith("smallint") || lower.StartsWith("tinyint")) return "smallint";
            if (lower.StartsWith("bit") || lower.StartsWith("bool")) return "boolean";
            if (lower.StartsWith("decimal") || lower.StartsWith("numeric") || lower.StartsWith("money"))
            {
                if (lower.Contains("(")) return lower.Replace("decimal", "numeric");
                return "numeric";
            }
            if (lower.StartsWith("float") || lower.StartsWith("real")) return "double precision";
            if (lower.StartsWith("datetime2") || lower.StartsWith("datetime") || lower.StartsWith("timestamp")) return "timestamp without time zone";
            if (lower.StartsWith("date")) return "date";
            if (lower.StartsWith("time")) return "time without time zone";
            if (lower.StartsWith("uniqueidentifier") || lower.StartsWith("uuid")) return "uuid";
            if (lower.StartsWith("varbinary") || lower.StartsWith("binary") || lower.StartsWith("image") || lower.StartsWith("blob")) return "bytea";
            if (lower.StartsWith("varchar") || lower.StartsWith("nvarchar"))
            {
                if (lower.Contains("max")) return "text";
                if (lower.Contains("(")) return lower.Replace("nvarchar", "varchar");
                return "varchar(255)";
            }
            if (lower.StartsWith("char") || lower.StartsWith("nchar"))
            {
                if (lower.Contains("(")) return lower.Replace("nchar", "char");
                return "char(1)";
            }
            if (lower.StartsWith("text") || lower.StartsWith("ntext")) return "text";
            return sqlType;
        }

        //private static void EnsureColumnsInternal(DbConnection cn, DbTransaction? tx, string schema, string table, Dictionary<string, ColumnDef> spec, SqlType sqlType)
        //{
        //    foreach (var kv in spec)
        //    {
        //        var c = kv.Value; c.Validate();

        //        if (sqlType == SqlType.Sqlite)
        //        {
        //            bool exists = false;
        //            using (var pragmaCmd = CreateCommand(cn, $"PRAGMA table_info(\"{table}\");", tx))
        //            using (var rd = pragmaCmd.ExecuteReader())
        //            {
        //                while (rd.Read())
        //                {
        //                    var colName = rd["name"]?.ToString();
        //                    if (string.Equals(colName, c.Name, StringComparison.OrdinalIgnoreCase))
        //                    {
        //                        exists = true;
        //                        break;
        //                    }
        //                }
        //            }

        //            if (!exists)
        //            {
        //                var addSql = $"ALTER TABLE \"{table}\" ADD COLUMN \"{c.Name}\" {MapSqlTypeToSqlite(c.SqlType)} NULL;";
        //                using var add = CreateCommand(cn, addSql, tx);
        //                add.ExecuteNonQuery();
        //            }
        //        }
        //        else if (sqlType == SqlType.PostgreSql)
        //        {
        //            var s = ResolveSchema(schema, sqlType);
        //            bool exists = false;
        //            using (var chk = CreateCommand(cn, "SELECT 1 FROM information_schema.columns WHERE table_schema=@s AND table_name=@t AND column_name=@c", tx))
        //            {
        //                AddCommandParameter(chk, "@s", s);
        //                AddCommandParameter(chk, "@t", table);
        //                AddCommandParameter(chk, "@c", c.Name);
        //                using var rd = chk.ExecuteReader();
        //                exists = rd.Read();
        //            }

        //            if (!exists)
        //            {
        //                var addSql = $"ALTER TABLE \"{s}\".\"{table}\" ADD COLUMN \"{c.Name}\" {MapSqlTypeToPostgreSql(c.SqlType)} NULL;";
        //                using var add = CreateCommand(cn, addSql, tx);
        //                add.ExecuteNonQuery();
        //            }
        //        }
        //        else if (sqlType == SqlType.MySql)
        //        {
        //            var s = string.IsNullOrWhiteSpace(schema) ||
        //                    schema.Equals(
        //                        "dbo",
        //                        StringComparison.OrdinalIgnoreCase)
        //                ? cn.Database
        //                : schema;

        //            bool exists;

        //            using (var chk = CreateCommand(cn,
        //                @"SELECT 1
        //          FROM information_schema.COLUMNS
        //          WHERE TABLE_SCHEMA = @s
        //            AND TABLE_NAME = @t
        //            AND COLUMN_NAME = @c;", tx))
        //            {
        //                AddCommandParameter(chk, "@s", s);
        //                AddCommandParameter(chk, "@t", table);
        //                AddCommandParameter(chk, "@c", c.Name);

        //                using var rd = chk.ExecuteReader();

        //                exists = rd.Read();
        //            }

        //            if (!exists)
        //            {
        //                string tableName =
        //                    FormatTableName(s, table, sqlType);

        //                string columnName =
        //                    QuoteIdent(c.Name, sqlType);

        //                string dataType =
        //                    MapSqlTypeToMySql(c.SqlType);

        //                // Identity and primary-key migrations require
        //                // explicit key and existing-data validation.
        //                if (c.Identity || c.PrimaryKey)
        //                {
        //                    throw new NotSupportedException(
        //                        $"Cannot automatically add identity or " +
        //                        $"primary-key column '{c.Name}' " +
        //                        $"to existing MySQL table '{table}'.");
        //                }

        //                string nullable = c.Nullable
        //                    ? "NULL"
        //                    : "NOT NULL";

        //                string addSql =
        //                    $"ALTER TABLE {tableName} " +
        //                    $"ADD COLUMN {columnName} " +
        //                    $"{dataType} {nullable};";

        //                using var add =
        //                    CreateCommand(cn, addSql, tx);

        //                add.ExecuteNonQuery();
        //            }
        //        }
        //        else
        //        {
        //            using var check = CreateCommand(cn, "SELECT 1 WHERE COL_LENGTH(@f,@c) IS NOT NULL", tx);
        //            AddCommandParameter(check, "@f", $"{schema}.{table}");
        //            AddCommandParameter(check, "@c", c.Name);
        //            var exists = false;
        //            using (var rd = check.ExecuteReader()) { exists = rd.Read(); }

        //            if (!exists)
        //            {
        //                using var add = CreateCommand(cn,
        //                    $"ALTER TABLE [{schema}].[{table}] ADD [{c.Name}] {c.SqlType}{(c.Identity ? " IDENTITY(1,1)" : "")} {(c.Nullable ? "NULL" : "NOT NULL")};",
        //                    tx);
        //                add.ExecuteNonQuery();
        //            }
        //        }
        //    }
        //}
        private static void EnsureColumnsInternal(
    DbConnection cn,
    DbTransaction? tx,
    string schema,
    string table,
    Dictionary<string, ColumnDef> spec,
    SqlType sqlType)
        {
            EnsureIdent(table);

            foreach (var column in spec.Values)
            {
                column.Validate();
                EnsureIdent(column.Name);
            }

            var existingColumns = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            string resolvedSchema = ResolveSchema(
                schema, sqlType, cn.Database);

            string query = sqlType switch
            {
                SqlType.Sqlite =>
                    $"PRAGMA table_info({QuoteIdent(table, sqlType)});",

                SqlType.PostgreSql =>
                    @"SELECT column_name
              FROM information_schema.columns
              WHERE table_schema = @s
              AND table_name = @t;",

                SqlType.MySql =>
                    @"SELECT COLUMN_NAME
              FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = @s
              AND TABLE_NAME = @t;",

                SqlType.SqlServer =>
                    @"SELECT c.name
              FROM sys.columns c
              INNER JOIN sys.tables t
                  ON c.object_id = t.object_id
              INNER JOIN sys.schemas s
                  ON t.schema_id = s.schema_id
              WHERE s.name = @s
              AND t.name = @t;",

                _ => throw new NotSupportedException(
                    $"Unsupported database engine: {sqlType}")
            };

            // Read existing columns only once.
            using (var cmd = CreateCommand(cn, query, tx))
            {
                if (sqlType != SqlType.Sqlite)
                {
                    AddCommandParameter(cmd, "@s", resolvedSchema);
                    AddCommandParameter(cmd, "@t", table);
                }

                using var reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    string? columnName = sqlType == SqlType.Sqlite
                        ? reader["name"]?.ToString()
                        : reader.GetValue(0)?.ToString();

                    if (!string.IsNullOrWhiteSpace(columnName))
                        existingColumns.Add(columnName);
                }
            }

            string tableName = FormatTableName(
                resolvedSchema, table, sqlType);

            foreach (var c in spec.Values)
            {
                if (existingColumns.Contains(c.Name))
                    continue;

                string columnName = QuoteIdent(c.Name, sqlType);

                string addSql = sqlType switch
                {
                    SqlType.Sqlite =>
                        $"ALTER TABLE {tableName} " +
                        $"ADD COLUMN {columnName} " +
                        $"{MapSqlTypeToSqlite(c.SqlType)} NULL;",

                    SqlType.PostgreSql =>
                        $"ALTER TABLE {tableName} " +
                        $"ADD COLUMN {columnName} " +
                        $"{MapSqlTypeToPostgreSql(c.SqlType)} NULL;",

                    SqlType.MySql =>
                        c.Identity || c.PrimaryKey
                            ? throw new NotSupportedException(
                                $"Cannot automatically add identity or " +
                                $"primary-key column '{c.Name}' " +
                                $"to existing MySQL table '{table}'.")
                            : $"ALTER TABLE {tableName} " +
                              $"ADD COLUMN {columnName} " +
                              $"{MapSqlTypeToMySql(c.SqlType)} " +
                              $"{(c.Nullable ? "NULL" : "NOT NULL")};",

                    SqlType.SqlServer =>
                        $"ALTER TABLE {tableName} " +
                        $"ADD {columnName} {c.SqlType}" +
                        $"{(c.Identity ? " IDENTITY(1,1)" : "")} " +
                        $"{(c.Nullable ? "NULL" : "NOT NULL")};",

                    _ => throw new NotSupportedException(
                        $"Unsupported database engine: {sqlType}")
                };

                using var add = CreateCommand(cn, addSql, tx);
                add.ExecuteNonQuery();

                existingColumns.Add(c.Name);
            }
        }
        private static bool IsEmptyKey(object? keyVal)
        {
            if (keyVal is null || keyVal == DBNull.Value) return true;
            if (keyVal is int i) return i == 0;
            if (keyVal is long l) return l == 0;
            if (keyVal is short s) return s == 0;
            if (keyVal is string str) return string.IsNullOrWhiteSpace(str);
            return false;
        }

        private static int ResolveBulkCopyTimeoutSeconds(int? bulkCopyTimeoutSeconds)
        {
            var timeout = bulkCopyTimeoutSeconds ?? BulkCopyTimeoutSeconds;
            if (timeout < 0)
                throw new ArgumentOutOfRangeException(nameof(bulkCopyTimeoutSeconds), "Bulk copy timeout must be 0 or greater.");

            return timeout;
        }

        private static void AddParam(SqlParameterCollection ps, string name, object? value)
        {
            var p = ps.AddWithValue(name, value ?? DBNull.Value);
            if (value is int or long or short or byte) p.SqlDbType = SqlDbType.Int;
            else if (value is decimal) p.SqlDbType = SqlDbType.Decimal;
            else if (value is double or float) p.SqlDbType = SqlDbType.Float;
            else if (value is bool) p.SqlDbType = SqlDbType.Bit;
            else if (value is DateTime) p.SqlDbType = SqlDbType.DateTime2;
            else if (value is TimeSpan) p.SqlDbType = SqlDbType.Time;
            else p.SqlDbType = SqlDbType.NVarChar;
        }

        public static Type MapSqlTypeToCSharp(string sqlType, bool isNullable)
        {
            if (string.IsNullOrWhiteSpace(sqlType))
                return typeof(string);

            sqlType = sqlType.ToLowerInvariant();

            Type type = sqlType switch
            {
                "bigint" => typeof(long),
                "binary" => typeof(byte[]),
                "bit" => typeof(bool),
                "char" => typeof(string),
                "date" => typeof(DateTime),
                "datetime" => typeof(DateTime),
                "datetime2" => typeof(DateTime),
                "datetimeoffset" => typeof(DateTimeOffset),
                "decimal" => typeof(decimal),
                "float" => typeof(double),
                "image" => typeof(byte[]),
                "int" => typeof(int),
                "integer" => typeof(long),
                "money" => typeof(decimal),
                "nchar" => typeof(string),
                "ntext" => typeof(string),
                "numeric" => typeof(decimal),
                "nvarchar" => typeof(string),
                "real" => typeof(float),
                "smalldatetime" => typeof(DateTime),
                "smallint" => typeof(short),
                "smallmoney" => typeof(decimal),
                "text" => typeof(string),
                "time" => typeof(TimeSpan),
                "timestamp" => typeof(byte[]),
                "tinyint" => typeof(byte),
                "uniqueidentifier" => typeof(Guid),
                "varbinary" => typeof(byte[]),
                "varchar" => typeof(string),
                "xml" => typeof(string),
                _ => typeof(string) // default fallback
            };

            // if nullable type is needed
            if (isNullable && type.IsValueType)
                return typeof(Nullable<>).MakeGenericType(type);

            return type;
        }

        public static string MapSqlTypeToCSharpString(string sqlType, bool isNullable)
        {
            if (string.IsNullOrWhiteSpace(sqlType))
                return "string";

            sqlType = sqlType.ToLowerInvariant();

            string type = sqlType switch
            {
                "bigint" => "long",
                "binary" => "byte[]",
                "bit" => "bool",
                "char" => "string",
                "date" => "DateTime",
                "datetime" => "DateTime",
                "datetime2" => "DateTime",
                "datetimeoffset" => "DateTimeOffset",
                "decimal" => "decimal",
                "float" => "double",
                "image" => "byte[]",
                "int" => "int",
                "integer" => "long",
                "money" => "decimal",
                "nchar" => "string",
                "ntext" => "string",
                "numeric" => "decimal",
                "nvarchar" => "string",
                "real" => "float",
                "smalldatetime" => "DateTime",
                "smallint" => "short",
                "smallmoney" => "decimal",
                "text" => "string",
                "time" => "TimeSpan",
                "timestamp" => "byte[]",
                "tinyint" => "byte",
                "uniqueidentifier" => "Guid",
                "varbinary" => "byte[]",
                "varchar" => "string",
                "xml" => "string",
                _ => "string" // default fallback
            };

            if (isNullable &&
                type != "string" &&
                type != "byte[]" &&
                type != "object")
            {
                return type + "?";
            }

            return type;
        }

        private void ValidateValuesAgainstTable()
        {
            var meta = GetColumns() ?? new List<ColumnInfo>();
            var allowed = new HashSet<string>(meta.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);

            var unknown = Values.Keys.Where(k => !allowed.Contains(k)).ToList();
            if (unknown.Count > 0)
                throw new InvalidOperationException(
                    $"Unknown column(s) for [{Schema}].[{Table}]: {string.Join(", ", unknown)}");

            // Optional: NOT NULL without default/identity check
            var required = meta.Where(c => !c.Nullable && !c.Identity && c.DefaultSql == null)
                               .Select(c => c.Name)
                               .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var missingRequired = required
                .Where(r => !ValuesContainColumn(r, meta) || !TryGetValueForColumn(r, meta, out var value) || value is null)
                .ToList();
            if (missingRequired.Count > 0)
                throw new InvalidOperationException(
                    $"Missing required column(s) for [{Schema}].[{Table}]: {string.Join(", ", missingRequired)}");
        }

        private SqlDbType GetSqlDbType(string type)
        {
            switch (type.ToLower())
            {
                case "int": return SqlDbType.Int;
                case "bigint": return SqlDbType.BigInt;
                case "smallint": return SqlDbType.SmallInt;
                case "tinyint": return SqlDbType.TinyInt;

                case "bit": return SqlDbType.Bit;

                case "decimal":
                case "numeric": return SqlDbType.Decimal;

                case "float": return SqlDbType.Float;
                case "real": return SqlDbType.Real;

                case "date": return SqlDbType.Date;
                case "datetime": return SqlDbType.DateTime;
                case "datetime2": return SqlDbType.DateTime2;
                case "time": return SqlDbType.Time;

                case "uniqueidentifier": return SqlDbType.UniqueIdentifier;

                case "varchar": return SqlDbType.VarChar;
                case "nvarchar": return SqlDbType.NVarChar;
                case "char": return SqlDbType.Char;
                case "nchar": return SqlDbType.NChar;

                case "text": return SqlDbType.Text;
                case "ntext": return SqlDbType.NText;

                case "varbinary": return SqlDbType.VarBinary;

                default: return SqlDbType.Variant;
            }
        }

        public static bool FitsDecimal(decimal value, byte precision, byte scale)
        {
            value = Math.Abs(decimal.Round(value, scale, MidpointRounding.AwayFromZero));

            string s = value.ToString(System.Globalization.CultureInfo.InvariantCulture);

            if (s.Contains("."))
            {
                var parts = s.Split('.');
                int before = parts[0].TrimStart('0').Length;
                int after = parts[1].Length;

                if (parts[0] == "0") before = 0;

                return before <= (precision - scale) && after <= scale;
            }
            else
            {
                int before = s.TrimStart('0').Length;
                if (s == "0") before = 0;

                return before <= (precision - scale);
            }
        }
        #endregion

    }
}
