using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Aarohi.Classes.Healper;
using Microsoft.Data.SqlClient;
using Microsoft.Win32;

namespace Aarohi.SQL
{
    /// <summary>
    /// Headless, reusable service for loading, saving, testing, and building SQL Server configurations.
    /// Can be consumed safely by any application type (WinForms, WPF, Windows Service, Web API, CLI).
    /// </summary>
    public static class SqlConfigService
    {
        public const string DefaultAppName = "IPTS";
        public const string BaseRegistryRoot = @"Software\Aarohi Embedded Systems Pvt Ltd";

        /// <summary>
        /// Sanitizes and normalizes the application name, maintaining subkey hierarchy if slashes are provided.
        /// </summary>
        public static string NormalizeAppName(string? appName)
        {
            if (string.IsNullOrWhiteSpace(appName))
                return DefaultAppName;

            string normalized = appName.Trim().Trim('\\', '/');
            return string.IsNullOrWhiteSpace(normalized) ? DefaultAppName : normalized;
        }

        /// <summary>
        /// Returns the full Windows Registry subkey path under CurrentUser for the specified app name.
        /// </summary>
        public static string GetRegistryPath(string? appName)
        {
            string cleanApp = NormalizeAppName(appName);
            return $@"{BaseRegistryRoot}\{cleanApp}\Database";
        }

        /// <summary>
        /// Determines whether a given SQL Server instance string represents a local instance.
        /// </summary>
        public static bool IsLocalServer(string? server)
        {
            if (string.IsNullOrWhiteSpace(server))
                return true;

            string s = server.Trim();
            return string.Equals(s, "localhost", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s, ".", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s, "(local)", StringComparison.OrdinalIgnoreCase) ||
                   s.StartsWith(".\\", StringComparison.OrdinalIgnoreCase) ||
                   s.StartsWith("(local)\\", StringComparison.OrdinalIgnoreCase) ||
                   s.StartsWith("localhost\\", StringComparison.OrdinalIgnoreCase) ||
                   s.StartsWith("127.0.0.1\\", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s, Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
                   s.StartsWith(Environment.MachineName + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Attempts to load SQL configuration from the Windows Registry for the specified application name.
        /// Does not throw exceptions or create registry keys if missing.
        /// </summary>
        public static bool TryLoad(string? appName, out SqlConfiguration config)
        {
            config = new SqlConfiguration();
            string regPath = GetRegistryPath(appName);

            using var key = Registry.CurrentUser.OpenSubKey(regPath);
            if (key == null)
                return false;

            string server = key.GetValue("Server", "") as string ?? "";
            string database = key.GetValue("Database", "") as string ?? "";
            string authMode = key.GetValue("AuthMode", "Windows") as string ?? "Windows";
            string userName = key.GetValue("UserName", "") as string ?? "";
            string storedPassword = key.GetValue("Password", "") as string ?? "";
            string trustCertVal = key.GetValue("TrustServerCertificate", "0") as string ?? "0";

            string decryptedPassword = storedPassword;
            if (!string.IsNullOrEmpty(storedPassword))
            {
                try
                {
                    string decrypted = RegistryHelper.Decrypt(storedPassword);
                    decryptedPassword = string.IsNullOrEmpty(decrypted) ? storedPassword : decrypted;
                }
                catch
                {
                    decryptedPassword = storedPassword;
                }
            }

            bool useWindowsAuth = authMode.Equals("Windows", StringComparison.OrdinalIgnoreCase);
            bool trustCert = trustCertVal == "1";

            config = new SqlConfiguration(
                server,
                database,
                useWindowsAuth,
                userName,
                decryptedPassword,
                trustCert);

            return true;
        }

        /// <summary>
        /// Persists SQL configuration into the Windows Registry under CurrentUser for the specified application name.
        /// </summary>
        public static void Save(string? appName, SqlConfiguration config)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            string regPath = GetRegistryPath(appName);
            using var key = Registry.CurrentUser.CreateSubKey(regPath)
                ?? throw new InvalidOperationException($"Unable to open or create SQL settings Registry key at {regPath}");

            key.SetValue("Server", config.Server ?? "");
            key.SetValue("Database", config.Database ?? "");
            key.SetValue("AuthMode", config.UseWindowsAuth ? "Windows" : "SQL");
            key.SetValue("UserName", config.UserName ?? "");

            string encryptedPassword = string.IsNullOrEmpty(config.Password)
                ? ""
                : RegistryHelper.Encrypt(config.Password);
            key.SetValue("Password", encryptedPassword ?? "");

            key.SetValue(
                "TrustServerCertificate",
                config.TrustServerCertificate ? "1" : "0",
                RegistryValueKind.String);
        }

        /// <summary>
        /// Builds a valid Microsoft.Data.SqlClient connection string with unified encryption and certificate trust rules.
        /// </summary>
        public static string BuildConnectionString(SqlConfiguration config, bool useMasterDb = false, int? timeoutOverride = null)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            string server = config.Server?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(server))
                throw new InvalidOperationException("SQL Server host is empty.");

            // Smart certificate trust: trust if explicitly requested OR running on local server
            bool effectiveTrustCert = config.TrustServerCertificate || IsLocalServer(server);

            var csb = new SqlConnectionStringBuilder
            {
                DataSource = server,
                Encrypt = true,
                TrustServerCertificate = effectiveTrustCert,
                ConnectTimeout = timeoutOverride ?? config.ConnectTimeout
            };

            if (useMasterDb)
            {
                csb.InitialCatalog = "master";
            }
            else if (!string.IsNullOrWhiteSpace(config.Database))
            {
                csb.InitialCatalog = config.Database.Trim();
            }
            else
            {
                csb.InitialCatalog = "master";
            }

            if (config.UseWindowsAuth)
            {
                csb.IntegratedSecurity = true;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(config.UserName))
                    throw new InvalidOperationException("SQL user name is empty.");

                csb.IntegratedSecurity = false;
                csb.UserID = config.UserName.Trim();
                csb.Password = config.Password ?? string.Empty;
            }

            return csb.ConnectionString;
        }

        /// <summary>
        /// Headless retrieval of the SQL connection string from Registry.
        /// Returns false if not configured or incomplete, without launching UI dialogs.
        /// </summary>
        public static bool TryGetConnectionString(string? appName, out string? connectionString, out string? error)
        {
            connectionString = null;
            error = null;

            if (!TryLoad(appName, out var config))
            {
                error = $"SQL settings not found for application '{appName}'. Registry path: {GetRegistryPath(appName)}";
                return false;
            }

            if (string.IsNullOrWhiteSpace(config.Server) || string.IsNullOrWhiteSpace(config.Database))
            {
                error = "SQL connection details are incomplete.";
                return false;
            }

            try
            {
                connectionString = BuildConnectionString(config);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Headless retrieval of the SQL connection string. Returns null if missing or invalid.
        /// </summary>
        public static string? GetConnectionString(string? appName)
        {
            TryGetConnectionString(appName, out string? cs, out _);
            return cs;
        }

        /// <summary>
        /// Tests a SQL Server connection asynchronously without showing any UI prompts.
        /// </summary>
        public static async Task<(bool Success, string? ErrorMessage)> TestConnectionAsync(SqlConfiguration config, bool useMasterDb = false, int timeoutSeconds = 15)
        {
            try
            {
                string cs = BuildConnectionString(config, useMasterDb, timeoutSeconds);
                using var conn = new SqlConnection(cs);
                await conn.OpenAsync();
                return (true, null);
            }
            catch (SqlException ex)
            {
                return (false, ex.Message);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        /// <summary>
        /// Queries the list of accessible user databases on the specified SQL Server instance.
        /// </summary>
        public static async Task<(bool Success, List<string> Databases, string? ErrorMessage)> GetDatabaseListAsync(SqlConfiguration config, int timeoutSeconds = 15)
        {
            var list = new List<string>();
            try
            {
                string cs = BuildConnectionString(config, useMasterDb: true, timeoutOverride: timeoutSeconds);
                using var conn = new SqlConnection(cs);
                await conn.OpenAsync();

                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT name FROM sys.databases ORDER BY name";

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    list.Add(reader.GetString(0));
                }

                return (true, list, null);
            }
            catch (Exception ex)
            {
                return (false, list, ex.Message);
            }
        }
    }
}
