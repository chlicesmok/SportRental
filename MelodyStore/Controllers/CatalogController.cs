using System.Security.Claims;
using MelodyStore.Models;
using MelodyStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MelodyStore.Controllers;

public sealed class CatalogController(
    ProductCatalog catalog,
    ProductReviewService reviews,
    PurchaseAccessService purchases,
    FavoriteService favorites) : Controller
{
    public IActionResult Index(string? category, string? query, string? sort, string? brand, bool sale = false)
    {
        reviews.EnsureCatalogCoverage();
        var products = catalog.All.AsEnumerable();
        if (sale)
        {
            products = products.Where(product => product.OldPrice > product.Price);
        }

        if (!string.IsNullOrWhiteSpace(category) && category != "Все")
        {
            products = products.Where(product => product.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            products = products.Where(product => product.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || product.Brand.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(brand))
        {
            products = products.Where(product => product.Brand.Equals(brand, StringComparison.OrdinalIgnoreCase));
        }

        products = sort switch
        {
            "price-asc" => products.OrderBy(x => x.Price),
            "price-desc" => products.OrderByDescending(x => x.Price),
            "rating" => products.OrderByDescending(x => x.Rating),
            _ => products.OrderByDescending(x => x.IsFeatured).ThenBy(x => x.Id)
        };

        ViewBag.Category = category ?? "Все";
        ViewBag.Query = query ?? string.Empty;
        ViewBag.Sort = sort ?? "popular";
        ViewBag.Brand = brand ?? string.Empty;
        ViewBag.Sale = sale;
        ViewBag.Categories = catalog.All.Select(product => product.Category).Distinct().ToArray();
        ViewBag.Brands = catalog.All.Select(product => product.Brand).Distinct().OrderBy(x => x).ToArray();
        return View(products.ToList());
    }

    [Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Favorites() => View(catalog.All);

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult FavoritesData()
    {
        var account = User.FindFirstValue(ClaimTypes.Email)?.ToLowerInvariant() ?? "";
        return Json(new
        {
            account,
            ids = string.IsNullOrWhiteSpace(account) ? [] : favorites.ForAccount(account)
        });
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public IActionResult ToggleFavorite(int productId)
    {
        var account = User.FindFirstValue(ClaimTypes.Email)?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(account))
        {
            return Forbid();
        }

        if (catalog.Find(productId) is null)
        {
            return NotFound();
        }

        return Json(new
        {
            account,
            ids = favorites.Toggle(account, productId)
        });
    }

    public IActionResult Details(int id)
    {
        var product = catalog.Find(id);
        if (product is null)
        {
            return NotFound();
        }

        var buyer = purchases.GetBuyer(HttpContext);
        return View(new ProductDetailsViewModel
        {
            Product = product,
            Reviews = reviews.ForProduct(id),
            EditableReviewIds = reviews.EditableReviewIds(buyer, id),
            EligiblePurchases = reviews.EligiblePurchases(buyer).Where(purchase => purchase.ProductId == id).ToList(),
            HasReviewedPurchase = reviews.ReviewedPurchases(buyer).Any(purchase => purchase.ProductId == id),
            ReviewMessage = TempData["ReviewMessage"] as string ?? string.Empty
        });
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public IActionResult AddReview(int productId, int orderId, int rating, string reviewText)
    {
        if (!reviews.TryAdd(purchases.GetBuyer(HttpContext), productId, orderId, rating, reviewText, out var error))
        {
            TempData["ReviewMessage"] = error;
        }
        else
        {
            TempData["ReviewMessage"] = "Спасибо! Ваш отзыв добавлен и отмечен как отзыв покупателя.";
        }

        return Redirect(Url.Action(nameof(Details), new
        {
            id = productId
        }) + "#product-reviews");
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public IActionResult EditReview(int productId, int reviewId, int rating, string reviewText)
    {
        TempData["ReviewMessage"] = reviews.UpdateOwn(purchases.GetBuyer(HttpContext), reviewId, productId, rating, reviewText, out var error)
            ? "Изменения отзыва сохранены." : error;
        return Redirect(Url.Action(nameof(Details), new
        {
            id = productId
        }) + "#product-reviews");
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public IActionResult DeleteOwnReview(int productId, int reviewId)
    {
        TempData["ReviewMessage"] = reviews.DeleteOwn(purchases.GetBuyer(HttpContext), reviewId, productId)
            ? "Ваш отзыв удалён." : "Удалить можно только свой опубликованный отзыв.";
        return Redirect(Url.Action(nameof(Details), new
        {
            id = productId
        }) + "#product-reviews");
    }

    [HttpGet]
    public IActionResult CartProducts([FromQuery] int[] ids)
    {
        var requested = ids.Take(150).ToHashSet();
        return Json(catalog.All.Where(p => requested.Contains(p.Id)).Select(p => new
        {
            p.Id,
            Name = $"{p.Brand} {p.Name}",
            p.Price,
            p.ImageUrl,
            p.Accent,
            p.Stock
        }));
    }
}
