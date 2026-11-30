using System.Text.Json;
using MelodyStore.Models;

namespace MelodyStore.Services;

/// <summary>Проверяет право на отзыв, сохраняет изменения и обновляет рейтинг товара.</summary>
public sealed class ProductReviewService
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly object _gate = new();
    private readonly string _path;
    private readonly ProductCatalog _catalog;
    private readonly OrderService _orders;
    private List<ProductReview> _reviews;

    public ProductReviewService(IWebHostEnvironment environment, ProductCatalog catalog, OrderService orders)
    {
        _catalog = catalog;
        _orders = orders;
        var directory = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "reviews.json");
        try
        {
            _reviews = File.Exists(_path) ? JsonSerializer.Deserialize<List<ProductReview>>(File.ReadAllText(_path)) ?? [] : [];
        }
        catch { _reviews = []; }
        EnsureCatalogCoverage();
    }

    public IReadOnlyList<ProductReview> ForProduct(int productId)
    {
        EnsureCatalogCoverage();
        lock (_gate)
        {
            return _reviews.Where(x => x.ProductId == productId && !x.IsDeleted).OrderByDescending(x => x.CreatedAt).ToList();
        }
    }

    public IReadOnlyList<ReviewPurchaseOption> EligiblePurchases(PurchaseBuyer buyer)
    {
        EnsureCatalogCoverage();
        var purchasedOrders = _orders.All.Where(order => buyer.Owns(order) && IsReviewableStatus(order.Status));
        lock (_gate)
        {
            return purchasedOrders.SelectMany(order => order.Items
                .Where(item => !_reviews.Any(review => !review.IsSample && !review.DeletedByAuthor && review.OrderId == order.Id && review.ProductId == item.ProductId))
                .Select(item => new ReviewPurchaseOption(order.Id, item.ProductId, order.Number,
                    _catalog.Find(item.ProductId) is { } product ? $"{product.Brand} {product.Name}" : item.Name,
                    order.CreatedAt)))
                .ToList();
        }
    }

    public IReadOnlyList<ReviewPurchaseOption> ReviewedPurchases(PurchaseBuyer buyer)
    {
        EnsureCatalogCoverage();
        var purchasedOrders = _orders.All.Where(order => buyer.Owns(order) && IsReviewableStatus(order.Status));
        lock (_gate)
        {
            return purchasedOrders.SelectMany(order => order.Items
                .Where(item => _reviews.Any(review => !review.IsSample && !review.DeletedByAuthor && review.OrderId == order.Id && review.ProductId == item.ProductId))
                .Select(item => new ReviewPurchaseOption(order.Id, item.ProductId, order.Number,
                    _catalog.Find(item.ProductId) is { } product ? $"{product.Brand} {product.Name}" : item.Name,
                    order.CreatedAt)))
                .ToList();
        }
    }

    public bool TryAdd(PurchaseBuyer buyer, int productId, int orderId, int rating, string text, out string error)
    {
        EnsureCatalogCoverage();
        error = string.Empty;
        text = (text ?? string.Empty).Trim();
        if (rating is < 1 or > 5)
        {
            error = "Выберите оценку от 1 до 5 звёзд.";
            return false;
        }
        if (text.Length is < 10 or > 1200)
        {
            error = "Отзыв должен содержать от 10 до 1200 символов.";
            return false;
        }
        var order = _orders.Find(orderId);
        if (order is null || !buyer.Owns(order) || !IsReviewableStatus(order.Status) ||
            !order.Items.Any(item => item.ProductId == productId) || _catalog.Find(productId) is null)
        {
            error = "Оставить отзыв можно только после покупки этого товара.";
            return false;
        }

        Dictionary<int, (double Rating, int Count)> summaries;
        lock (_gate)
        {
            if (_reviews.Any(review => !review.IsSample && !review.DeletedByAuthor && review.OrderId == orderId && review.ProductId == productId))
            {
                error = "Для этой покупки отзыв уже оставлен.";
                return false;
            }

            _reviews.Add(new ProductReview
            {
                Id = _reviews.Count == 0 ? 1 : _reviews.Max(x => x.Id) + 1,
                ProductId = productId,
                OrderId = orderId,
                Email = string.IsNullOrWhiteSpace(buyer.Email) ? order.Email : buyer.Email,
                Author = string.IsNullOrWhiteSpace(order.FirstName) ? "Покупатель" : order.FirstName,
                Rating = rating,
                Text = text,
                CreatedAt = DateTime.Now,
                IsVerifiedPurchase = true
            });
            Save();
            summaries = BuildSummaries();
        }
        _catalog.ApplyReviewStats(summaries);
        return true;
    }

    public void EnsureCatalogCoverage()
    {
        var products = _catalog.All;
        Dictionary<int, (double Rating, int Count)> summaries;
        var changed = false;
        lock (_gate)
        {
            var nextId = _reviews.Select(review => review.Id).DefaultIfEmpty(0).Max() + 1;
            foreach (var product in products)
            {
                // Удалённые начальные записи тоже занимают свой слот: иначе
                // стартовое наполнение восстановит их после модерации.
                var targetCount = new Random(unchecked(product.Id * 7919)).Next(2, 6);
                var samples = _reviews.Where(review => review.ProductId == product.Id && review.IsSample)
                    .OrderBy(review => review.Id).ToList();
                for (var slot = 0; slot < Math.Min(samples.Count, targetCount); slot++)
                {
                    var review = samples[slot];
                    var text = CustomerReviewFactory.Text(product, slot);
                    var author = CustomerReviewFactory.Author(product.Id, slot);
                    var rating = CustomerReviewFactory.Rating(product.Id, slot);
                    if (review.Author != author || review.Text != text || review.IsVerifiedPurchase || review.Rating != rating)
                    {
                        review.Author = author;
                        review.Text = text;
                        review.Rating = rating;
                        review.IsVerifiedPurchase = false;
                        changed = true;
                    }
                }
                foreach (var excess in samples.Skip(targetCount))
                {
                    _reviews.Remove(excess);
                    changed = true;
                }
                for (var slot = samples.Count; slot < targetCount; slot++)
                {
                    _reviews.Add(new ProductReview
                    {
                        Id = nextId++,
                        ProductId = product.Id,
                        Author = CustomerReviewFactory.Author(product.Id, slot),
                        Rating = CustomerReviewFactory.Rating(product.Id, slot),
                        Text = CustomerReviewFactory.Text(product, slot),
                        CreatedAt = DateTime.Today.AddDays(-((product.Id * 13 + slot * 19) % 120)),
                        IsSample = true
                    });
                    changed = true;
                }
            }
            if (changed)
            {
                Save();
            }

            summaries = BuildSummaries();
        }
        _catalog.ApplyReviewStats(summaries);
    }

    public IReadOnlySet<int> EditableReviewIds(PurchaseBuyer buyer, int productId)
    {
        lock (_gate)
        {
            return _reviews.Where(review => review.ProductId == productId && CanManage(buyer, review))
            .Select(review => review.Id).ToHashSet();
        }
    }

    private bool CanManage(PurchaseBuyer buyer, ProductReview review) => !review.IsSample && !review.IsDeleted &&
        !string.IsNullOrWhiteSpace(buyer.Email) && buyer.Email.Equals(review.Email, StringComparison.OrdinalIgnoreCase) &&
        _orders.Find(review.OrderId) is { } order && buyer.Owns(order);

    public bool UpdateOwn(PurchaseBuyer buyer, int reviewId, int productId, int rating, string text, out string error)
    {
        text = (text ?? string.Empty).Trim();
        if (rating is < 1 or > 5)
        {
            error = "Выберите оценку от 1 до 5 звёзд.";
            return false;
        }
        if (text.Length is < 10 or > 1200)
        {
            error = "Отзыв должен содержать от 10 до 1200 символов.";
            return false;
        }
        Dictionary<int, (double Rating, int Count)> summaries;
        lock (_gate)
        {
            var review = _reviews.FirstOrDefault(x => x.Id == reviewId && x.ProductId == productId);
            if (review is null || !CanManage(buyer, review))
            {
                error = "Изменить можно только свой опубликованный отзыв.";
                return false;
            }
            review.Text = text;
            review.Rating = rating;
            review.UpdatedAt = DateTime.Now;
            Save();
            summaries = BuildSummaries();
        }
        _catalog.ApplyReviewStats(summaries);
        error = string.Empty;
        return true;
    }

    public bool DeleteOwn(PurchaseBuyer buyer, int reviewId, int productId)
        => DeleteReview(reviewId, productId, buyer);

    public bool Delete(int reviewId, int productId) => DeleteReview(reviewId, productId, null);

    private bool DeleteReview(int reviewId, int productId, PurchaseBuyer? author)
    {
        Dictionary<int, (double Rating, int Count)> summaries;
        lock (_gate)
        {
            var review = _reviews.FirstOrDefault(x => x.Id == reviewId && x.ProductId == productId && !x.IsDeleted);
            if (review is null)
            {
                return false;
            }

            if (author is not null && !CanManage(author, review))
            {
                return false;
            }

            review.IsDeleted = true;
            review.DeletedByAuthor = author is not null;
            Save();
            summaries = BuildSummaries();
        }
        _catalog.ApplyReviewStats(summaries);
        return true;
    }

    private Dictionary<int, (double Rating, int Count)> BuildSummaries() => _reviews.Where(review => !review.IsDeleted)
        .GroupBy(review => review.ProductId)
        .ToDictionary(group => group.Key, group => (Math.Round(group.Average(review => review.Rating), 1), group.Count()));

    private void Save() => File.WriteAllText(_path, JsonSerializer.Serialize(_reviews, Json));

    private static bool IsReviewableStatus(string status) => status is "Оплачен" or "Доставлен" or "Подтверждён" or "В пути" or "Собирается" or "Передан в доставку" or "Передан курьеру";
}
