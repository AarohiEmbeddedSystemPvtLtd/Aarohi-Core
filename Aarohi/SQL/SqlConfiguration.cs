using System;

namespace Aarohi.SQL
{
    /// <summary>
    /// Represents the complete SQL Server connection configuration settings.
    /// </summary>
    public class SqlConfiguration
    {
        public string Server { get; set; } = string.Empty;
        public string Database { get; set; } = string.Empty;
        public bool UseWindowsAuth { get; set; } = true;
        public string UserName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public bool TrustServerCertificate { get; set; } = false;
        public int ConnectTimeout { get; set; } = 30;

        public SqlConfiguration()
        {
        }

        public SqlConfiguration(
            string server,
            string database,
            bool useWindowsAuth,
            string userName,
            string password,
            bool trustServerCertificate,
            int connectTimeout = 30)
        {
            Server = server ?? string.Empty;
            Database = database ?? string.Empty;
            UseWindowsAuth = useWindowsAuth;
            UserName = userName ?? string.Empty;
            Password = password ?? string.Empty;
            TrustServerCertificate = trustServerCertificate;
            ConnectTimeout = connectTimeout > 0 ? connectTimeout : 30;
        }

        public SqlConfiguration Clone()
        {
            return new SqlConfiguration(
                Server,
                Database,
                UseWindowsAuth,
                UserName,
                Password,
                TrustServerCertificate,
                ConnectTimeout);
        }
    }
}
