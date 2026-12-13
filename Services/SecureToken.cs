using System.Security.Cryptography;
using System.Text;

namespace manna_backend.Services;

/// <summary>
/// Creates the opaque tokens sent by email and the one-way hashes stored in the database.
/// </summary>
internal static class SecureToken
{
    public static string Create()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
