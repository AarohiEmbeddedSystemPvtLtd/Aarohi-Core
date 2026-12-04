using System;
using System.Windows.Forms;

namespace Aarohi.SQL
{
    /// <summary>
    /// Obsolete compatibility shim that delegates to <see cref="Global_Sql.TryConfigureConnection"/>
    /// and <see cref="DatabaseConnectionWindow"/>.
    /// </summary>
    [Obsolete("FormSqlConnectionManager is obsolete. Use Global_Sql.TryConfigureConnection or DatabaseConnectionWindow instead.", error: false)]
    public class FormSqlConnectionManager : Form
    {
        private readonly string _appName;

        public string? SavedConnectionString { get; private set; }

        public FormSqlConnectionManager(string appName)
        {
            _appName = appName ?? string.Empty;
        }

        public new DialogResult ShowDialog() => ShowDialog(null);

        public new DialogResult ShowDialog(IWin32Window? owner)
        {
            if (TryConfigure(owner, _appName, out string connectionString))
            {
                SavedConnectionString = connectionString;
                DialogResult = DialogResult.OK;
                return DialogResult.OK;
            }

            DialogResult = DialogResult.Cancel;
            return DialogResult.Cancel;
        }

        public static bool TryConfigure(IWin32Window? owner, string appName, out string connectionString)
        {
            return Global_Sql.TryConfigureConnection(appName, null, out connectionString);
        }
    }
}
