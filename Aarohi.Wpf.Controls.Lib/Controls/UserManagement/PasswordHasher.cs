using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aarohi.UserManagment;

namespace Aarohi.Wpf.Controls.Lib.Controls.UserManagement;

public static class PasswordHasher
{
    public static string HashPassword(string plainTextPassword)
    {
        return PasswordSecurity.HashPassword(plainTextPassword);
    }

    public static bool VerifyPassword(string plainTextPassword, string storedHash)
    {
        var result = PasswordSecurity.VerifyPassword(plainTextPassword, storedHash);

        return result == PasswordSecurity.VerificationResult.Success ||
               result == PasswordSecurity.VerificationResult.SuccessRehashNeeded;
    }

    [Obsolete("Use HashPassword to create PBKDF2 password hashes.")]
    public static string ComputeSha256Hex(string value)
    {
        byte[] data = Encoding.UTF8.GetBytes(value ?? string.Empty);
        byte[] hash = SHA256.HashData(data);

        StringBuilder builder = new(hash.Length * 2);
        foreach (byte b in hash)
        {
            builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    [Obsolete("Use VerifyPassword for password verification.")]
    public static bool Sha256Matches(string plainTextPassword, string storedHash)
    {
        if (string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        string computedHash = ComputeSha256Hex(plainTextPassword);
        string normalizedHash = storedHash.Trim().ToLowerInvariant();

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(computedHash),
            Encoding.UTF8.GetBytes(normalizedHash));
    }
}