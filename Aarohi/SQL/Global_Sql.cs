using Aarohi.Classes.Healper;
using Microsoft.Data.SqlClient;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;

namespace Aarohi.SQL
{
    public sealed class Global_Sql
    {
        public string SQL_STRING { get; private set; }

        private readonly string _appName;
        private readonly string _regPath;

        public Global_Sql(string appName)
        {
            _appName = NormalizeAppName(appName);
            _regPath = $@"Software\Aarohi Embedded Systems Pvt Ltd\{_appName}\Database";

            SQL_STRING = LoadOrPromptUntilValid();

            // Run database migrations on startup
            RunDatabaseMigrations(SQL_STRING);
        }

        private string LoadOrPromptUntilValid()
        {
            // Check if it is a fresh start (registry key does not exist at all)
            bool isFreshStart = false;
            using (var key = Registry.CurrentUser.OpenSubKey(_regPath))
            {
                if (key == null)
                {
                    isFreshStart = true;
                }
            }

            if (isFreshStart)
            {
                string defaultBakPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DbSchema", "BaseDatabase.bak");
                string? bakFilePath = null;
                bool launchCloner = false;

                if (System.IO.File.Exists(defaultBakPath))
                {
                    bakFilePath = defaultBakPath;
                }
                else
                {
                    // Prompt Choice Dialog for developers vs. clients when default package is missing
                    string choice = "cancel";
                    using (var choiceForm = new Form())
                    {
                        choiceForm.Text = "Database Setup - Fresh Start";
                        choiceForm.Size = new System.Drawing.Size(420, 210);
                        choiceForm.FormBorderStyle = FormBorderStyle.FixedDialog;
                        choiceForm.MaximizeBox = false;
                        choiceForm.MinimizeBox = false;
                        choiceForm.StartPosition = FormStartPosition.CenterScreen;
                        choiceForm.BackColor = System.Drawing.Color.FromArgb(15, 23, 42); // slate-900

                        var lbl = new Label
                        {
                            Text = "No default database schema package was found.\nHow would you like to set up the database?",
                            ForeColor = System.Drawing.Color.White,
                            Font = new System.Drawing.Font("Segoe UI", 10, System.Drawing.FontStyle.Regular),
                            Location = new System.Drawing.Point(20, 20),
                            Size = new System.Drawing.Size(380, 45)
                        };

                        var btnSelectBak = new Button
                        {
                            Text = "Select Existing Backup File (.bak)",
                            BackColor = System.Drawing.Color.FromArgb(37, 99, 235),
                            ForeColor = System.Drawing.Color.White,
                            FlatStyle = FlatStyle.Flat,
                            Font = new System.Drawing.Font("Segoe UI", 9, System.Drawing.FontStyle.Bold),
                            Location = new System.Drawing.Point(20, 80),
                            Size = new System.Drawing.Size(365, 30),
                            Cursor = Cursors.Hand
                        };
                        btnSelectBak.Click += (s, e) => { choice = "bak"; choiceForm.Close(); };

                        var btnDevWizard = new Button
                        {
                            Text = "Open Developer Database Cloner Wizard",
                            BackColor = System.Drawing.Color.FromArgb(16, 185, 129),
                            ForeColor = System.Drawing.Color.White,
                            FlatStyle = FlatStyle.Flat,
                            Font = new System.Drawing.Font("Segoe UI", 9, System.Drawing.FontStyle.Bold),
                            Location = new System.Drawing.Point(20, 118),
                            Size = new System.Drawing.Size(365, 30),
                            Cursor = Cursors.Hand
                        };
                        btnDevWizard.Click += (s, e) => { choice = "dev"; choiceForm.Close(); };

                        choiceForm.Controls.Add(lbl);
                        choiceForm.Controls.Add(btnSelectBak);
                        choiceForm.Controls.Add(btnDevWizard);

                        choiceForm.ShowDialog();
                    }

                    if (choice == "bak")
                    {
                        using (var ofd = new OpenFileDialog())
                        {
                            ofd.Title = "Select Base Database Backup File (.bak)";
                            ofd.Filter = "SQL Server Backup Files (*.bak)|*.bak|All Files (*.*)|*.*";
                            ofd.Multiselect = false;

                            if (ofd.ShowDialog() == DialogResult.OK)
                            {
                                bakFilePath = ofd.FileName;
                            }
                        }
                    }
                    else if (choice == "dev")
                    {
                        launchCloner = true;
                    }
                }

                if (launchCloner)
                {
                    using (var cloner = new FormDatabaseCloner(_appName))
                    {
                        if (cloner.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(cloner.ResultConnectionString))
                        {
                            // Success! Registry details are saved by the cloner itself.
                            if (!OpenSqlManager("Database cloned successfully. Test the connection, then click Connect."))
                            {
                                try { Registry.CurrentUser.DeleteSubKeyTree(_regPath, false); } catch { }
                                throw new OperationCanceledException("SQL configuration was cancelled.");
                            }
                        }
                        else
                        {
                            if (!OpenSqlManager("Developer database cloning was cancelled.\n\nPlease configure SQL connection manually."))
                                throw new OperationCanceledException("SQL configuration was cancelled.");
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(bakFilePath))
                {
                    using (var splash = new FormDbSplash(_appName, bakFilePath))
                    {
                        if (splash.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(splash.ResultConnectionString))
                        {
                            // Success! Write target database configurations to registry so the manager loads them automatically
                            string serverName = new SqlConnectionStringBuilder(splash.ResultConnectionString).DataSource;
                            SaveSqlSettingsToRegistry(_regPath, serverName, _appName);

                            if (!OpenSqlManager("Database created from the template. Test the connection, then click Connect."))
                            {
                                try
                                {
                                    Registry.CurrentUser.DeleteSubKeyTree(_regPath, false);
                                }
                                catch { }
                                throw new OperationCanceledException("SQL configuration was cancelled.");
                            }
                        }
                        else
                        {
                            string restoreError = splash.Error?.Message ?? "User cancelled or unknown error.";
                            MessageBox.Show($"Database creation failed:\n\n{restoreError}\n\nRedirecting to SQL Connection Manager for manual setup.", 
                                "Database Setup Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);

                            if (!OpenSqlManager("SQL connection failed:\n\n" + restoreError))
                                throw new OperationCanceledException("SQL configuration was cancelled.");
                        }
                    }
                }
                else
                {
                    if (!OpenSqlManager("No base database file selected.\n\nPlease configure SQL connection manually."))
                        throw new OperationCanceledException("SQL configuration was cancelled.");
                }
            }

            while (true)
            {
                // 1) Build connection string from registry
                if (!TryBuildConnectionStringFromRegistry(_regPath, out string cs, out string buildError))
                {
                    if (!OpenSqlManager(buildError))
                        throw new OperationCanceledException("SQL configuration was cancelled.");

                    continue;
                }

                // 2) Test SQL connection
                if (!TryTestSqlConnection(cs, out string connError))
                {
                    if (!OpenSqlManager("SQL connection failed:\n\n" + connError))
                        throw new OperationCanceledException("SQL configuration was cancelled.");

                    continue;
                }

                return cs;
            }
        }

        private static void SaveSqlSettingsToRegistry(string regPath, string server, string database)
        {
            using var key = Registry.CurrentUser.CreateSubKey(regPath);
            key.SetValue("Server", server);
            key.SetValue("Database", database);
            key.SetValue("AuthMode", "Windows");
            key.SetValue("UserName", "");
            key.SetValue("Password", "");
        }

        private static bool TryBuildConnectionStringFromRegistry(
            string regPath,
            out string connectionString,
            out string error)
        {
            connectionString = "";
            error = "";

            using var key = Registry.CurrentUser.OpenSubKey(regPath);
            if (key == null)
            {
                error = $"SQL connection settings not found for this app.\n\nRegistry:\n{regPath}\n\nPlease configure SQL connection.";
                return false;
            }

            string server = key.GetValue("Server", "") as string ?? "";
            string database = key.GetValue("Database", "") as string ?? "";
            string authMode = key.GetValue("AuthMode", "Windows") as string ?? "Windows";
            string userName = key.GetValue("UserName", "") as string ?? "";
            string password = key.GetValue("Password", "") as string ?? "";

            if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(database))
            {
                error = "SQL connection details are incomplete.\n\nPlease configure SQL connection again.";
                return false;
            }

            bool useWindowsAuth = authMode.Equals("Windows", StringComparison.OrdinalIgnoreCase);

            bool isLocal = string.IsNullOrWhiteSpace(server) ||
               string.Equals(server, "localhost", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(server, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
               server.StartsWith(".\\", StringComparison.OrdinalIgnoreCase) ||
               server.StartsWith("(local)", StringComparison.OrdinalIgnoreCase);

            // Validate certificates for remote SQL Server unless explicitly configured or running locally
            bool trustCert = isLocal || (key.GetValue("TrustServerCertificate", "0") as string == "1");

            var csBuilder = new SqlConnectionStringBuilder
            {
                DataSource = server,
                InitialCatalog = database,
                Encrypt = true,
                TrustServerCertificate = trustCert,
                ConnectTimeout = 3
            };

            if (useWindowsAuth)
            {
                csBuilder.IntegratedSecurity = true;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(userName))
                {
                    error = "User name for SQL authentication is missing.";
                    return false;
                }

                string decryptedPassword = password;
                if (!string.IsNullOrEmpty(password))
                {
                    try
                    {
                        string decrypted = RegistryHelper.Decrypt(password);
                        decryptedPassword = string.IsNullOrEmpty(decrypted) ? password : decrypted;
                    }
                    catch
                    {
                        decryptedPassword = password;
                    }
                }
                csBuilder.IntegratedSecurity = false;
                csBuilder.UserID = userName;
                csBuilder.Password = decryptedPassword ?? string.Empty;
            }

            connectionString = csBuilder.ConnectionString;
            return true;
        }

        private static bool TryTestSqlConnection(string connectionString, out string error)
        {
            error = "";
            try
            {
                using var con = OpenStartupConnectionWithRetry(connectionString);
                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceError("Global_Sql startup validation failed ({0}): {1}", ex.GetType().Name, ex.Message);
                error = ex is SqlException sqlEx && IsTransientStartupSqlError(sqlEx)
                    ? $"SQL Server could not be reached. Check the server and network. (SQL error {sqlEx.Number})"
                    : ex.Message;
                return false;
            }
        }

        // Only startup validation and migration connection opening use this helper.
        // The registered connection string and normal runtime pooling remain unchanged.
        private static SqlConnection OpenStartupConnectionWithRetry(string connectionString)
        {
            var builder = new SqlConnectionStringBuilder(connectionString)
            {
                ConnectTimeout = 4,
                ConnectRetryCount = 0,
                Pooling = false
            };

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                var connection = new SqlConnection(builder.ConnectionString);
                bool connected = false;
                var timer = Stopwatch.StartNew();
                try
                {
                    connection.Open();
                    connected = true;
                    return connection;
                }
                catch (SqlException ex) when (attempt < 3 && IsTransientStartupSqlError(ex))
                {
                    Trace.TraceWarning("Global_Sql startup connection to '{0}' failed (attempt {1}/3, SQL {2}, {3} ms). Retrying.",
                        builder.DataSource, attempt, ex.Number, timer.ElapsedMilliseconds);
                }
                finally
                {
                    if (!connected)
                        connection.Dispose();
                }

                System.Threading.Thread.Sleep(attempt * 1000); // Delays: 1 s, then 2 s.
            }

            throw new InvalidOperationException("SQL startup connection attempts were exhausted.");
        }

        private static bool IsTransientStartupSqlError(SqlException ex)
        {
            switch (ex.Number)
            {
                case -2:    // Connection timeout
                case -1:    // Network/provider error (including some Error 26 cases)
                case 2:     // Server not found
                case 26:    // Instance discovery failure
                case 40:    // Could not open SQL Server connection
                case 53:    // Network path not found
                case 64:    // Network name unavailable
                case 121:   // Semaphore timeout
                case 233:   // Connection initialization failure
                case 258:   // Wait timeout
                case 10051: // Network unreachable
                case 10052: // Network dropped connection
                case 10053: // Connection aborted
                case 10054: // Connection reset
                case 10060: // Connection timed out
                case 10061: // Connection refused
                case 10065: // Host unreachable
                case 11001: // Host not found
                case 11004: // DNS lookup failure
                    return true;
                default:
                    return false;
            }
        }

        private bool OpenSqlManager(string message)
        {
            return TryConfigureConnection(_appName, message, out _);
        }

        public static bool TryConfigureConnection(string appName, string? message, out string connectionString)
        {
            string registryPath = $@"Software\Aarohi Embedded Systems Pvt Ltd\{NormalizeAppName(appName)}\Database";
            TryBuildConnectionStringFromRegistry(registryPath, out string existing, out _);
            var dialog = new DatabaseConnectionWindow(Aarohi.Classes.SqlType.SqlServer, message,
                sqlServerOnly: true, initialConnectionString: existing);
            connectionString = "";
            if (dialog.ShowDialog() != true || dialog.ConnectionString is not string selected)
                return false;

            var settings = new SqlConnectionStringBuilder(selected);
            using var key = Registry.CurrentUser.CreateSubKey(registryPath)
                ?? throw new InvalidOperationException("Unable to open the database settings registry key.");
            key.SetValue("Server", settings.DataSource);
            key.SetValue("Database", settings.InitialCatalog);
            key.SetValue("AuthMode", settings.IntegratedSecurity ? "Windows" : "SQL");
            key.SetValue("UserName", settings.UserID);
            key.SetValue("Password", RegistryHelper.Encrypt(settings.Password));
            key.SetValue("TrustServerCertificate", settings.TrustServerCertificate ? "1" : "0");
            connectionString = selected;
            return true;
        }

        private static string NormalizeAppName(string appName)
        {
            if (string.IsNullOrWhiteSpace(appName))
                return "DefaultApp";

            // Avoid registry path breaking chars
            foreach (char c in System.IO.Path.GetInvalidFileNameChars())
                appName = appName.Replace(c.ToString(), "");

            appName = appName.Replace("\\", "").Replace("/", "").Trim();
            return appName.Length == 0 ? "DefaultApp" : appName;
        }

        private static bool RestoreDatabaseSilently(string appName, string bakFilePath, out string connString, out string error)
        {
            connString = "";
            error = "";
            string tempBakPathOnServer = "";
            bool copiedTemp = false;
            try
            {
                // To bypass SQL Server service account permission issues reading from private user directories,
                // copy the backup file to the public folder first.
                string tempDir = System.Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public";
                tempBakPathOnServer = System.IO.Path.Combine(tempDir, $"temp_restore_{System.Guid.NewGuid():N}.bak");
                
                try
                {
                    System.IO.File.Copy(bakFilePath, tempBakPathOnServer, true);
                    copiedTemp = true;
                }
                catch (System.Exception)
                {
                    // Fallback to original file if copy fails for any reason
                    tempBakPathOnServer = bakFilePath;
                }

                string? server = FindLocalSqlServer(out string scanError);
                if (string.IsNullOrEmpty(server))
                {
                    error = "No local SQL Server instance could be connected.\n\nDetails: " + scanError;
                    return false;
                }

                var csb = new SqlConnectionStringBuilder
                {
                    DataSource = server,
                    InitialCatalog = "master",
                    TrustServerCertificate = true,
                    ConnectTimeout = 5,
                    IntegratedSecurity = true
                };

                string logicalDataName = "";
                string logicalLogName = "";

                using (var con = new SqlConnection(csb.ConnectionString))
                {
                    con.Open();

                    using (var fileListCmd = new SqlCommand("RESTORE FILELISTONLY FROM DISK = @bak", con))
                    {
                        fileListCmd.Parameters.AddWithValue("@bak", tempBakPathOnServer);
                        using (var reader = fileListCmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                string type = reader["Type"].ToString()?.Trim() ?? "";
                                string logicalName = reader["LogicalName"].ToString() ?? "";
                                if (type.Equals("D", System.StringComparison.OrdinalIgnoreCase)) logicalDataName = logicalName;
                                else if (type.Equals("L", System.StringComparison.OrdinalIgnoreCase)) logicalLogName = logicalName;
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(logicalDataName) || string.IsNullOrEmpty(logicalLogName))
                    {
                        error = "Could not read logical database file names from the backup file.";
                        return false;
                    }

                    string dataDir = "";
                    using (var pathCmd = new SqlCommand(@"
                        SELECT SUBSTRING(physical_name, 1, CHARINDEX('master.mdf', LOWER(physical_name)) - 1) 
                        FROM master.sys.master_files 
                        WHERE database_id = 1 AND file_id = 1", con))
                    {
                        dataDir = pathCmd.ExecuteScalar() as string ?? "";
                    }

                    if (string.IsNullOrEmpty(dataDir))
                    {
                        dataDir = System.IO.Path.GetDirectoryName(tempBakPathOnServer) ?? @"C:\Program Files\Microsoft SQL Server\MSSQL15.SQLEXPRESS\MSSQL\DATA";
                    }

                    string dataFilePath = System.IO.Path.Combine(dataDir, $"{appName}.mdf");
                    string logFilePath = System.IO.Path.Combine(dataDir, $"{appName}_log.ldf");

                    using (var killCmd = new SqlCommand(@"
                        IF DB_ID(@db) IS NOT NULL
                        BEGIN
                            DECLARE @kill NVARCHAR(MAX) = N'';
                            SELECT @kill = @kill + N'KILL ' + CAST(session_id AS NVARCHAR(10)) + N';'
                            FROM sys.dm_exec_sessions
                            WHERE database_id = DB_ID(@db);
                            IF @kill <> N'' EXEC(@kill);
                        END", con))
                    {
                        killCmd.Parameters.AddWithValue("@db", appName);
                        killCmd.ExecuteNonQuery();
                    }

                    string restoreSql = $@"
                        RESTORE DATABASE [{appName}]
                        FROM DISK = @bak
                        WITH REPLACE,
                             MOVE N'{logicalDataName}' TO @dataFile,
                             MOVE N'{logicalLogName}' TO @logFile,
                             RECOVERY;";

                    using (var restoreCmd = new SqlCommand(restoreSql, con))
                    {
                        restoreCmd.Parameters.AddWithValue("@bak", tempBakPathOnServer);
                        restoreCmd.Parameters.AddWithValue("@dataFile", dataFilePath);
                        restoreCmd.Parameters.AddWithValue("@logFile", logFilePath);
                        restoreCmd.CommandTimeout = 300;
                        restoreCmd.ExecuteNonQuery();
                    }
                }

                connString = new SqlConnectionStringBuilder
                {
                    DataSource = server,
                    InitialCatalog = appName,
                    TrustServerCertificate = true,
                    IntegratedSecurity = true
                }.ConnectionString;

                return true;
            }
            catch (System.Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (copiedTemp && !string.IsNullOrEmpty(tempBakPathOnServer))
                {
                    try { System.IO.File.Delete(tempBakPathOnServer); } catch { }
                }
            }
        }

        private static string? FindLocalSqlServer(out string errorMsg)
        {
            errorMsg = "";
            string pcName = System.Environment.MachineName;
            string[] preferred =
            {
                $@"{pcName}\SQLEXPRESS",
                @".\SQLEXPRESS",
                pcName,
                "(local)",
                "."
            };

            foreach (var server in preferred)
            {
                var csb = new SqlConnectionStringBuilder
                {
                    DataSource = server,
                    InitialCatalog = "master",
                    TrustServerCertificate = true,
                    ConnectTimeout = 2,
                    IntegratedSecurity = true
                };

                try
                {
                    using (var con = new SqlConnection(csb.ConnectionString))
                    {
                        con.Open();
                        return server;
                    }
                }
                catch (System.Exception ex)
                {
                    errorMsg = ex.Message;
                }
            }
            return null;
        }

        private static void RunDatabaseMigrations(string connectionString)
        {
            var entryAssembly = System.Reflection.Assembly.GetEntryAssembly();
            if (entryAssembly == null) return;

            // Find all embedded resource files ending with .sql in the calling application
            var sqlResources = entryAssembly.GetManifestResourceNames()
                .Where(name => name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
                .OrderBy(name => name)
                .ToList();

            if (sqlResources.Count == 0) return;

            using (var conn = OpenStartupConnectionWithRetry(connectionString))
            {

                // 1. Create tracking table if it doesn't exist
                string createTableSql = @"
                    IF OBJECT_ID('dbo.AarohiSchemaVersions', 'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.AarohiSchemaVersions (
                            Id INT IDENTITY(1,1) PRIMARY KEY,
                            ScriptName NVARCHAR(255) NOT NULL UNIQUE,
                            AppliedAt DATETIME DEFAULT GETDATE()
                        );
                    END";
                using (var cmd = new SqlCommand(createTableSql, conn))
                {
                    cmd.ExecuteNonQuery();
                }

                // 2. Query already applied migrations
                var appliedScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var cmd = new SqlCommand("SELECT ScriptName FROM dbo.AarohiSchemaVersions", conn))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        appliedScripts.Add(reader.GetString(0));
                    }
                }

                // 3. Run pending scripts
                foreach (var resourceName in sqlResources)
                {
                    // Use the resource file name as the migration identifier
                    string scriptId = resourceName;
                    var parts = resourceName.Split('.');
                    if (parts.Length >= 2)
                    {
                        scriptId = parts[parts.Length - 2] + "." + parts[parts.Length - 1];
                    }

                    if (appliedScripts.Contains(scriptId))
                    {
                        continue; // Already applied
                    }

                    // Read script content
                    string scriptContent;
                    using (var stream = entryAssembly.GetManifestResourceStream(resourceName))
                    {
                        if (stream == null) continue;
                        using (var reader = new System.IO.StreamReader(stream))
                        {
                            scriptContent = reader.ReadToEnd();
                        }
                    }

                    // Execute script within a transaction
                    using (var transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // Split script by 'GO' statements to execute batch commands
                            var batches = System.Text.RegularExpressions.Regex.Split(
                                scriptContent,
                                @"^\s*GO\s*$",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline);

                            foreach (var batch in batches)
                            {
                                if (string.IsNullOrWhiteSpace(batch)) continue;

                                using (var cmd = new SqlCommand(batch, conn, transaction))
                                {
                                    cmd.CommandTimeout = 300;
                                    cmd.ExecuteNonQuery();
                                }
                            }

                            // Log migration as applied
                            string logMigrationSql = "INSERT INTO dbo.AarohiSchemaVersions (ScriptName) VALUES (@name)";
                            using (var cmd = new SqlCommand(logMigrationSql, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@name", scriptId);
                                cmd.ExecuteNonQuery();
                            }

                            transaction.Commit();
                        }
                        catch (Exception ex)
                        {
                            transaction.Rollback();
                            throw new Exception($"Failed to apply database migration script '{scriptId}': {ex.Message}", ex);
                        }
                    }
                }
            }
        }
    }
}
