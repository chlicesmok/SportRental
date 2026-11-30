using System.Text.Json;

namespace MelodyStore.Services;

public sealed class FavoriteService
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly Dictionary<string, HashSet<int>> _favorites;

    public FavoriteService(IWebHostEnvironment environment)
    {
        _path = Path.Combine(environment.ContentRootPath, "App_Data", "favorites.json");
        _favorites = File.Exists(_path)
            ? JsonSerializer.Deserialize<Dictionary<string, HashSet<int>>>(File.ReadAllText(_path)) ?? []
            : [];
    }

    public int[] ForAccount(string email)
    {
        lock (_gate)
        {
            return _favorites.GetValueOrDefault(email.Trim().ToLowerInvariant())?.Order().ToArray() ?? [];
        }
    }

    public int[] Toggle(string email, int productId)
    {
        lock (_gate)
        {
            var key = email.Trim().ToLowerInvariant();
            if (!_favorites.TryGetValue(key, out var ids))
            {
                _favorites[key] = ids = [];
            }

            if (!ids.Add(productId))
            {
                ids.Remove(productId);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_favorites));
            return ids.Order().ToArray();
        }
    }
}
