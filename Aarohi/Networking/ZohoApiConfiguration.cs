using Aarohi.Classes.Healper;
using System;

namespace Aarohi.Networking
{
    /// <summary>
    /// Configuration provider for Zoho OAuth and Mail API.
    /// Loads client credentials dynamically at runtime from Windows DPAPI storage.
    /// Credentials are never stored as plaintext in source code or compiled binaries.
    /// </summary>
    public static class ZohoApiConfiguration
    {
        public static string SenderEmail =>
            RegistryHelper.LoadString(RegistryHelper.storeLocs.Credentials, "ZohoSenderEmail", "panel@aarohies.in");

        // India data center
        public const string OAuthTokenUrl =
            "https://accounts.zoho.in/oauth/v2/token";

        public const string MailApiBaseUrl =
            "https://mail.zoho.in/api";

        // ------------------------------------------------------------
        // Dynamic DPAPI-backed OAuth Credentials (SEC-C-002)
        // ------------------------------------------------------------

        public static string ClientId =>
            RegistryHelper.LoadString(RegistryHelper.storeLocs.Credentials, "ZohoClientId", string.Empty);

        public static string ClientSecret =>
            RegistryHelper.LoadEncrypted(RegistryHelper.storeLocs.Credentials, "ZohoClientSecret", string.Empty);

        public static string RefreshToken =>
            RegistryHelper.LoadEncrypted(RegistryHelper.storeLocs.Credentials, "ZohoRefreshToken", string.Empty);

        public static bool IsConfigured =>
            !string.IsNullOrWhiteSpace(ClientId) &&
            !string.IsNullOrWhiteSpace(ClientSecret) &&
            !string.IsNullOrWhiteSpace(RefreshToken);

        /// <summary>
        /// Saves Zoho OAuth API credentials encrypted using Windows DPAPI.
        /// </summary>
        public static void SaveCredentials(string clientId, string clientSecret, string refreshToken, string senderEmail = "panel@aarohies.in")
        {
            RegistryHelper.SaveString(RegistryHelper.storeLocs.Credentials, "ZohoSenderEmail", senderEmail);
            RegistryHelper.SaveString(RegistryHelper.storeLocs.Credentials, "ZohoClientId", clientId);
            RegistryHelper.SaveEncrypted(RegistryHelper.storeLocs.Credentials, "ZohoClientSecret", clientSecret);
            RegistryHelper.SaveEncrypted(RegistryHelper.storeLocs.Credentials, "ZohoRefreshToken", refreshToken);
        }

        // ------------------------------------------------------------
        // Cleanup behavior (SEC-L-002: Runtime Configurable)
        // ------------------------------------------------------------

        // false = move matching IMTS sent copy to Trash.
        // true  = permanently delete matching IMTS sent copy.
        // Default is conservative: false (move to Trash)
        private const string ExpungePolicyValueName = "ZohoExpungePermanently";

        private static string ExpungePolicyRegistryPath =>
            $@"SOFTWARE\Aarohi\{Aarohi.Globals.AGLobals.ValueHolders.currentApp}\Settings";

        // Optional additional permission check supplied by the host application.
        public static Func<bool>? CanModifyExpungePolicy { get; set; }

        public static bool ExpungePermanently
        {
            get
            {
                try
                {
                    using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                        ExpungePolicyRegistryPath,
                        writable: false);

                    return key?.GetValue(ExpungePolicyValueName) is string storedValue &&
                           bool.TryParse(storedValue, out bool enabled) &&
                           enabled;
                }
                catch
                {
                    return false;
                }
            }
            set
            {
                if (!IsWindowsAdministrator() ||
                    !(CanModifyExpungePolicy?.Invoke() ?? true))
                {
                    throw new UnauthorizedAccessException(
                        "Administrator authorization is required to change the Zoho deletion policy.");
                }

                bool current = ExpungePermanently;
                if (current == value)
                {
                    return;
                }

                using var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(
                    ExpungePolicyRegistryPath,
                    writable: true);

                if (key == null)
                {
                    throw new InvalidOperationException(
                        "The machine registry key for the Zoho deletion policy could not be opened.");
                }

                key.SetValue(
                    ExpungePolicyValueName,
                    value.ToString(),
                    Microsoft.Win32.RegistryValueKind.String);

                System.Diagnostics.Trace.TraceWarning(
                    $"[SECURITY AUDIT] ZohoExpungePermanently changed from {current} to {value} " +
                    $"by user '{Environment.UserName}' at {DateTime.UtcNow:O}");
            }
        }

        private static bool IsWindowsAdministrator()
        {
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var principal = new System.Security.Principal.WindowsPrincipal(identity);

                return principal.IsInRole(
                    System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        // How many times to wait for Zoho to create the Sent copy.
        public const int CleanupMaxAttempts = 6;

        public const int CleanupRetryDelayMilliseconds = 2000;

        // Number of newest Sent messages inspected on each attempt.
        public const int SentMessagesToInspect = 25;
    }
}
