using System.Security.Cryptography;
using System.Text.Json;
using MelodyStore.Models;

namespace MelodyStore.Services;

public sealed class UserAccountService
{
    private const int Iterations = 120_000;
    private readonly object _gate = new();
    private readonly string _path;
    private readonly List<CustomerUser> _users;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public UserAccountService(IWebHostEnvironment environment)
    {
        var directory = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "customers.json");
        try
        {
            _users = File.Exists(_path)
                ? JsonSerializer.Deserialize<List<CustomerUser>>(File.ReadAllText(_path)) ?? new()
                : new();
        }
        catch
        {
            _users = new();
        }
    }

    public CustomerUser? Find(string email)
    {
        lock (_gate)
        {
            return _users.FirstOrDefault(x => x.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
        }
    }

    public bool Register(string email, string password, out string error)
    {
        lock (_gate)
        {
            email = email.Trim().ToLowerInvariant();
            if (!InputRules.ValidEmail(email) || password.Length < 8)
            {
                error = "Укажите полный email (например name@example.ru) и пароль не короче 8 символов.";
                return false;
            }
            if (_users.Any(x => x.Email.Equals(email, StringComparison.OrdinalIgnoreCase)))
            {
                error = "Пользователь с такой почтой уже зарегистрирован.";
                return false;
            }

            var salt = RandomNumberGenerator.GetBytes(16);
            _users.Add(new CustomerUser
            {
                Id = _users.Count == 0 ? 1 : _users.Max(x => x.Id) + 1,
                Name = "Покупатель",
                Email = email,
                Salt = Convert.ToBase64String(salt),
                PasswordHash = Convert.ToBase64String(
                    Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32)),
                RegisteredAt = DateTime.Now,
                LoyaltyPoints = 500,
                LoyaltyHistory = new() { new("welcome", 500, "Приветственные баллы", DateTime.Now) }
            });
            Save();
            error = string.Empty;
            return true;
        }
    }

    public CustomerUser? Verify(string email, string password)
    {
        lock (_gate)
        {
            var user = _users.FirstOrDefault(x => x.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase));
            if (user is null)
                return null;

            var actual = Rfc2898DeriveBytes.Pbkdf2(
                password, Convert.FromBase64String(user.Salt), Iterations, HashAlgorithmName.SHA256, 32);
            return CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(user.PasswordHash))
                ? user
                : null;
        }
    }

    public bool ChangePassword(string email, string password)
    {
        lock (_gate)
        {
            var user = _users.FirstOrDefault(x => x.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase));
            if (user is null || password.Length < 8)
                return false;

            var salt = RandomNumberGenerator.GetBytes(16);
            user.Salt = Convert.ToBase64String(salt);
            user.PasswordHash = Convert.ToBase64String(
                Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32));
            Save();
            return true;
        }
    }

    public bool AdjustPoints(string email, int points, string key, string description, bool allowNegative = false)
    {
        lock (_gate)
        {
            var user = _users.FirstOrDefault(x => x.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
            if (user is null)
                return points == 0;

            if (user.LoyaltyHistory.Any(x => x.Key == key))
                return true;
            if (!allowNegative && user.LoyaltyPoints + points < 0)
                return false;

            user.LoyaltyPoints += points;
            user.LoyaltyHistory.Add(new(key, points, description, DateTime.Now));
            Save();
            return true;
        }
    }

    private void Save() => File.WriteAllText(_path, JsonSerializer.Serialize(_users, Json));
}
