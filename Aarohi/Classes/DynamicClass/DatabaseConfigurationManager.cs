using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;

namespace Aarohi.Classes;

[SupportedOSPlatform("windows")]
public static class DatabaseConfigurationManager
{
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "DatabaseConfig.json");
    public static bool Exists => File.Exists(FilePath);
    private sealed class Envelope
    {
        public int Version { get; set; }
        public string EncryptedData { get; set; } = "";
    }
    public static void Save(DatabaseConfiguration configuration)
    {
        Validate(configuration);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(configuration);
        string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            File.WriteAllText(temp, JsonSerializer.Serialize(new Envelope
            { Version = 1, EncryptedData = Convert.ToBase64String(encrypted) },
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, FilePath, true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
    public static DatabaseConfiguration Load()
    {
        var envelope = JsonSerializer.Deserialize<Envelope>(File.ReadAllText(FilePath))
            ?? throw new InvalidDataException("Invalid configuration file.");
        if (envelope.Version != 1) throw new InvalidDataException("Unsupported configuration version.");
        byte[] plain = ProtectedData.Unprotect(Convert.FromBase64String(envelope.EncryptedData), null, DataProtectionScope.CurrentUser);
        try
        {
            var configuration = JsonSerializer.Deserialize<DatabaseConfiguration>(plain)
                ?? throw new InvalidDataException("Invalid database configuration.");
            Validate(configuration);
            return configuration;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    private static void Validate(DatabaseConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.Version != 1 || configuration.SqlType is not
            (SqlType.SqlServer or SqlType.PostgreSql or SqlType.MySql or SqlType.Sqlite) ||
            string.IsNullOrWhiteSpace(configuration.DatabaseName) ||
            string.IsNullOrWhiteSpace(configuration.ConnectionString))
            throw new InvalidDataException("Invalid database configuration.");
    }
}
