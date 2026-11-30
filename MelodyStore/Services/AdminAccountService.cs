using System.Security.Cryptography;
using System.Text.Json;

namespace MelodyStore.Services;

public sealed class AdminAccountService
{
    private const int Iterations = 120_000;
    private readonly object _gate = new();
    private readonly string _path;
    private readonly string _legacyPath;
    private List<AdminRecord> _admins;

    public AdminAccountService(IWebHostEnvironment environment)
    {
        var directory = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "admins.json");
        _legacyPath = Path.Combine(directory, "admin-user.json");
        _admins = Load() ?? BuildInitialAdmins();
        Save();
    }

    public IReadOnlyList<string> Emails
    {
        get
        {
            lock (_gate)
            {
                return _admins.Select(x => x.Email).ToList();
            }
        }
    }

    public bool Verify(string login, string password, out string email, out string displayName)
    {
        lock (_gate)
        {
            var trimmed = login.Trim();
            var admin = string.Equals(trimmed, "admin", StringComparison.OrdinalIgnoreCase) && _admins.Count > 0
                ? _admins[0]
                : _admins.FirstOrDefault(x => string.Equals(x.Email, trimmed, StringComparison.OrdinalIgnoreCase));
            if (admin is null || string.IsNullOrWhiteSpace(password))
            {
                email = "";
                displayName = "";
                return false;
            }
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(admin.Salt), Iterations, HashAlgorithmName.SHA256, 32);
            if (!CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(admin.PasswordHash)))
            {
                email = "";
                displayName = "";
                return false;
            }
            email = admin.Email;
            displayName = admin.DisplayName;
            return true;
        }
    }

    public string? Resolve(string login)
    {
        lock (_gate)
        {
            var trimmed = login.Trim();
            if (string.Equals(trimmed, "admin", StringComparison.OrdinalIgnoreCase))
            {
                return _admins.Count > 0 ? _admins[0].Email : null;
            }

            return _admins.FirstOrDefault(x => string.Equals(x.Email, trimmed, StringComparison.OrdinalIgnoreCase))?.Email;
        }
    }

    public bool ChangePassword(string email, string password)
    {
        lock (_gate)
        {
            var admin = _admins.FirstOrDefault(x => string.Equals(x.Email, email, StringComparison.OrdinalIgnoreCase));
            if (admin is null || password.Length < 8)
            {
                return false;
            }

            var salt = RandomNumberGenerator.GetBytes(16);
            admin.Salt = Convert.ToBase64String(salt);
            admin.PasswordHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32));
            Save();
            return true;
        }
    }

    private List<AdminRecord>? Load()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<List<AdminRecord>>(File.ReadAllText(_path)) : null;
        }
        catch { return null; }
    }

    private List<AdminRecord> BuildInitialAdmins()
    {
        var admins = MigrateLegacy() ?? Seed();
        // Второй администратор (Аня) добавляется всегда, даже если мигрировали старого.
        if (!admins.Any(x => string.Equals(x.Email, "anya@melody.local", StringComparison.OrdinalIgnoreCase)))
        {
            admins.Add(Create("anya@melody.local", "Аня", "Anya!2026"));
        }

        return admins;
    }

    private List<AdminRecord>? MigrateLegacy()
    {
        try
        {
            if (!File.Exists(_legacyPath))
            {
                return null;
            }

            var legacy = JsonSerializer.Deserialize<AdminRecord>(File.ReadAllText(_legacyPath));
            if (legacy is null || string.IsNullOrWhiteSpace(legacy.Email))
            {
                return null;
            }
            // Единственный старый администратор становится Александром.
            legacy.DisplayName = "Александр";
            return [legacy];
        }
        catch { return null; }
    }

    private List<AdminRecord> Seed() =>
    [
        Create("admin@melody.local", "Александр", "Melody!2026"),
        Create("anya@melody.local", "Аня", "Anya!2026"),
    ];

    private void Save() => File.WriteAllText(_path, JsonSerializer.Serialize(_admins, new JsonSerializerOptions { WriteIndented = true }));

    private static AdminRecord Create(string email, string displayName, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return new AdminRecord
        {
            Email = email,
            DisplayName = displayName,
            Salt = Convert.ToBase64String(salt),
            PasswordHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32))
        };
    }

    private sealed class AdminRecord
    {
        public string Email { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string Salt { get; set; } = "";
        public string PasswordHash { get; set; } = "";
    }
}
