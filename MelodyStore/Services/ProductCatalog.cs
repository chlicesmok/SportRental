using System.Text.Json;
using MelodyStore.Models;

namespace MelodyStore.Services;

/// <summary>Каталог и остатки. Изменения администратора сохраняются в products.json.</summary>
public sealed class ProductCatalog
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    private List<Product> _products;

    public ProductCatalog(IWebHostEnvironment environment)
    {
        var directory = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "products.json");
        _products = Load() ?? [];
        var changed = false;
        if (RequiresCuratedMigration(_products))
        {
            _products = CatalogSeedData.BuildCuratedCatalog();
            changed = true;
        }
        changed |= RefreshCuratedImages();
        changed |= RefreshCuratedDescriptions();
        changed |= RefreshCuratedSpecifications(directory);
        if (changed || !File.Exists(_path))
        {
            Save();
        }
    }

    public IReadOnlyList<Product> All
    {
        get
        {
            lock (_gate)
            {
                return _products.Select(Clone).ToList();
            }
        }
    }
    public Product? Find(int id)
    {
        lock (_gate)
        {
            return _products.Where(x => x.Id == id).Select(Clone).FirstOrDefault();
        }
    }

    public Product Add(Product product)
    {
        lock (_gate)
        {
            product.Id = _products.Count == 0 ? 1 : _products.Max(x => x.Id) + 1;
            Normalize(product, true);
            _products.Insert(0, product);
            Save();
            return Clone(product);
        }
    }

    public bool Update(Product product)
    {
        lock (_gate)
        {
            var index = _products.FindIndex(x => x.Id == product.Id);
            if (index < 0)
            {
                return false;
            }

            product.ContentVersion = _products[index].ContentVersion;
            Normalize(product, false);
            _products[index] = product;
            Save();
            return true;
        }
    }

    public bool Remove(int id)
    {
        lock (_gate)
        {
            var removed = _products.RemoveAll(x => x.Id == id) > 0;
            if (removed)
            {
                Save();
            }

            return removed;
        }
    }

    public void ApplyReviewStats(IReadOnlyDictionary<int, (double Rating, int Count)> summaries)
    {
        lock (_gate)
        {
            var changed = false;
            foreach (var product in _products)
            {
                var summary = summaries.GetValueOrDefault(product.Id);
                if (Math.Abs(product.Rating - summary.Rating) < 0.001 && product.Reviews == summary.Count)
                {
                    continue;
                }

                product.Rating = summary.Rating;
                product.Reviews = summary.Count;
                changed = true;
            }
            if (changed)
            {
                Save();
            }
        }
    }

    public bool Reserve(IEnumerable<(int ProductId, int Quantity)> items)
    {
        lock (_gate)
        {
            var list = items.GroupBy(x => x.ProductId).Select(g => (ProductId: g.Key, Quantity: g.Sum(x => x.Quantity))).ToList();
            if (list.Any(item => item.Quantity < 1 || _products.FirstOrDefault(p => p.Id == item.ProductId) is not { } p || p.Stock < item.Quantity))
            {
                return false;
            }

            foreach (var item in list)
            {
                _products.First(p => p.Id == item.ProductId).Stock -= item.Quantity;
            }

            Save();
            return true;
        }
    }

    public void Release(IEnumerable<(int ProductId, int Quantity)> items)
    {
        lock (_gate)
        {
            foreach (var item in items)
            {
                if (_products.FirstOrDefault(x => x.Id == item.ProductId) is { } product)
                {
                    product.Stock += item.Quantity;
                }
            }

            Save();
        }
    }

    private void Normalize(Product product, bool isNew)
    {
        product.Name = product.Name.Trim();
        product.Brand = product.Brand.Trim();
        product.Category = product.Category.Trim();
        product.Description = string.IsNullOrWhiteSpace(product.Description) ? ProductCopyFactory.Description(product.Brand, product.Name, product.Category, product.Id) : product.Description.Trim();
        product.ImageUrl = string.IsNullOrWhiteSpace(product.ImageUrl)
            ? (isNew ? string.Empty : CatalogSeedData.ResolveImage(product))
            : product.ImageUrl.Trim();
        product.Stock = Math.Max(0, product.Stock);
        product.Features = product.Features.SelectMany(value => value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Select(value => value.Trim()).Where(value => value.Length > 0).ToArray();
        if (isNew)
        {
            product.Rating = 5;
            product.Reviews = 0;
            product.Badge = "Новинка";
            product.Accent = "#e331ff";
            product.ContentVersion = 1;
        }
        if (product.Features.Length == 0)
        {
            product.Features = ["Официальная гарантия", "Проверка перед отправкой"];
        }
    }

    private List<Product>? Load()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<List<Product>>(File.ReadAllText(_path), _json) : null;
        }
        catch { return null; }
    }

    private void Save() => File.WriteAllText(_path, JsonSerializer.Serialize(_products, _json));
    private static Product Clone(Product p) => new() { Id = p.Id, Name = p.Name, Brand = p.Brand, Category = p.Category, Price = p.Price, OldPrice = p.OldPrice, Rating = p.Rating, Reviews = p.Reviews, Badge = p.Badge, Accent = p.Accent, Stock = p.Stock, Description = p.Description, Features = [.. p.Features], IsFeatured = p.IsFeatured, ImageUrl = p.ImageUrl, PhotoCredit = p.PhotoCredit, ContentVersion = p.ContentVersion };

    private bool RefreshCuratedSpecifications(string directory)
    {
        var path = Path.Combine(directory, "product-specifications.json");
        var records = File.Exists(path) ? JsonSerializer.Deserialize<List<ModelSpecifications>>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? [] : new List<ModelSpecifications>();
        var changed = false;
        foreach (var product in _products.Where(x => x.Id <= 150 && x.ContentVersion < 1))
        {
            var sourced = records.FirstOrDefault(x => x.Id == product.Id)?.Features ?? [];
            var specifications = CuratedTechnicalFacts.For(product);
            if (product.Id is 1 or 33 or 59 or 106)
            {
                specifications = sourced.Length > 0 ? sourced : specifications;
            }

            var originalDescription = ProductCopyFactory.Description(product);
            if (product.Description == originalDescription && specifications.Length > 0)
            {
                product.Description = originalDescription + " " + string.Join(". ", specifications.Take(2)) + ".";
            }

            product.Features = new[] { $"Бренд: {product.Brand}", $"Модель: {product.Name}", $"Категория: {product.Category}" }
                .Concat(specifications.Length > 0 ? specifications : product.Features)
                .Append("Гарантия магазина: 12 месяцев").Distinct().ToArray();
            product.ContentVersion = 1;
            changed = true;
        }
        return changed;
    }

    private sealed class ModelSpecifications
    {
        public int Id { get; set; }
        public string[] Features { get; set; } = [];
    }

    private static bool RequiresCuratedMigration(List<Product> products)
    {
        if (products.Count == 0)
        {
            return true;
        }

        string[] generatedPrefixes = ["Stage Classic ", "Stage Pro ", "Acoustic Concert ", "Bass Player ", "Keys Stage ", "Drum Stage ", "Monitor Closed ", "Voice Studio ", "Amp Classic ", "Studio Interface ", "Beat Controller "];
        return products.Any(p => generatedPrefixes.Any(prefix => p.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
    }

    private bool RefreshCuratedImages()
    {
        var groups = CatalogSeedData.CuratedGroups().ToDictionary(x => x.Category, StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var product in _products.Where(x => x.Id <= 150))
        {
            if (!groups.TryGetValue(product.Category, out var group))
            {
                continue;
            }

            if (product.Id == 20 && product.Brand == "Taylor" && product.Name == "214ce")
            {
                product.Name = "214ce Deluxe";
                changed = true;
            }
            if (product.Id == 29 && product.Brand == "Crafter" && product.Name == "LITE D-16")
            {
                product.Name = "LITE G-16";
                changed = true;
            }
            // Never overwrite an administrator upload or an explicit external source.
            if (!product.ImageUrl.Contains("mm.bing.net", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var image = CatalogSeedData.ResolveImage(product);
            if (product.ImageUrl == image)
            {
                continue;
            }

            product.ImageUrl = image;
            changed = true;
        }
        return changed;
    }

    private bool RefreshCuratedDescriptions()
    {
        var groups = CatalogSeedData.CuratedGroups().ToDictionary(x => x.Category, StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var product in _products.Where(x => x.Id <= 150))
        {
            if (!groups.TryGetValue(product.Category, out var group))
            {
                continue;
            }

            if (product.Description != group.Description && product.Description != "Товар из каталога Melody & Co.")
            {
                continue;
            }

            product.Description = ProductCopyFactory.Description(product);
            changed = true;
        }
        return changed;
    }

}
