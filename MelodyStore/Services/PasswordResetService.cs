using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace MelodyStore.Services;

public sealed class PasswordResetService
{
    private readonly ConcurrentDictionary<string, Entry> _codes = new(StringComparer.OrdinalIgnoreCase);

    public string Issue(string email)
    {
        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        _codes[email] = new(Hash(code), DateTimeOffset.UtcNow.AddMinutes(10), 0);
        return code;
    }

    public bool Verify(string email, string code)
    {
        if (!_codes.TryGetValue(email, out var entry) || entry.ExpiresAt < DateTimeOffset.UtcNow || entry.Attempts >= 5)
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(entry.Hash, Hash(code)))
        {
            _codes[email] = entry with
            {
                Attempts = entry.Attempts + 1
            };
            return false;
        }
        _codes.TryRemove(email, out _);
        return true;
    }

    private static byte[] Hash(string value) => SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value.Trim()));
    private sealed record Entry(byte[] Hash, DateTimeOffset ExpiresAt, int Attempts);
}
