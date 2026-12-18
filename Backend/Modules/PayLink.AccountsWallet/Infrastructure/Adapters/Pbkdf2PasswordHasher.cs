using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Settings;

namespace PayLink.AccountsWallet.Infrastructure.Adapters;

/// <summary>
/// Salted PBKDF2-HMAC-SHA256 using only the .NET BCL. Stored format: <c>v1.{iterations}.{salt}.{hash}</c> (Base64).
/// The iteration count is stored WITH the hash, so raising the configured work factor never invalidates old passwords.
/// Comparison is constant-time.
/// </summary>
internal sealed class Pbkdf2PasswordHasher(IOptions<AccountsWalletSettings> options) : IPasswordHasher
{
    // Algorithm parameters (not business configuration).
    private const string Version = "v1";
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private static readonly HashAlgorithmName Algorithm = HashAlgorithmName.SHA256;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var iterations = options.Value.PasswordHashIterations;
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, Algorithm, HashSize);

        return $"{Version}.{iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public bool Verify(string password, string passwordHash)
    {
        var parts = passwordHash.Split('.');
        if (parts.Length != 4 || parts[0] != Version || !int.TryParse(parts[1], out var iterations) || iterations <= 0)
            return false;

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, Algorithm, expected.Length);

            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false; // corrupt stored hash → treat as "does not match"
        }
    }
}
