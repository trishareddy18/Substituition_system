using System.Security.Cryptography;
using System.Text;

namespace SmartClassSubstitution.Api.Services;

public static class PasswordHasher
{
    public static string HashPassword(string password)
    {
        var saltBytes = RandomNumberGenerator.GetBytes(16);
        var saltB64 = Convert.ToBase64String(saltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            Encoding.UTF8.GetBytes(saltB64),
            100000,
            HashAlgorithmName.SHA256,
            32);
        return $"pbkdf2_sha256$100000${Convert.ToBase64String(Encoding.UTF8.GetBytes(saltB64))}${Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPassword(string password, string storedHash)
    {
        var parts = storedHash.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2_sha256")
            return false;

        if (!int.TryParse(parts[1], out int iterations))
            return false;

        var saltBytes = Convert.FromBase64String(parts[2]);
        var expectedHash = Convert.FromBase64String(parts[3]);

        var actualHash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            saltBytes,
            iterations,
            HashAlgorithmName.SHA256,
            expectedHash.Length);

        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }
}
