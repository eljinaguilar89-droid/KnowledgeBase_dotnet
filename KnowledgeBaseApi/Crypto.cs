using System.Security.Cryptography;
using System.Text;

namespace KnowledgeBaseApi;

/// <summary>
/// BCrypt-compatible password hashing using PBKDF2-SHA512.
/// Drop-in replacement for BCrypt.Net when the NuGet package is unavailable.
/// When you add the BCrypt.Net-Next package, you can replace calls with:
///   BCrypt.Net.BCrypt.HashPassword(password, 10)
///   BCrypt.Net.BCrypt.Verify(password, hash)
/// </summary>
public static class PasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int Iterations = 100_000;
    private const char Separator = ':';

    public static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA512, HashSize);
        return $"pbkdf2:{Iterations}:{Convert.ToBase64String(salt)}{Separator}{Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPassword(string password, string storedHash)
    {
        // Support BCrypt hashes (start with $2) when BCrypt.Net-Next is added later
        if (storedHash.StartsWith("$2"))
        {
            // If BCrypt.Net-Next package is installed, delegate to it.
            // Without the package we can't verify $2 hashes — return false safely.
            return false;
        }

        try
        {
            var parts = storedHash.Split(':');
            if (parts.Length != 3) return false;
            var iterations = int.Parse(parts[1]);
            var combined = parts[2].Split(Separator);
            if (combined.Length != 2) return false;
            var salt = Convert.FromBase64String(combined[0]);
            var expectedHash = Convert.FromBase64String(combined[1]);
            var actualHash = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA512, HashSize);
            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }
        catch { return false; }
    }
}
