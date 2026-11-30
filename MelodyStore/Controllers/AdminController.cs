using MelodyStore.Models;
using MelodyStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MelodyStore.Controllers;

[Authorize(Roles = "Admin")]
public sealed class AdminController(
    ProductCatalog catalog,
    OrderService orders,
    IWebHostEnvironment environment,
    ProductReviewService reviews,
    AdminDashboardService dashboard) : Controller
{
    private static readonly string[] AllowedPhotoExtensions = [".jpg", ".jpeg", ".png", ".webp", ".gif"];

    public IActionResult Index(string? period, string? date) => View(dashboard.Build(period, date));

    public IActionResult Products() => View(catalog.All);

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult DeleteReview(int reviewId, int productId)
    {
        TempData["ReviewMessage"] = reviews.Delete(reviewId, productId) ? "Отзыв удалён." : "Отзыв уже удалён или не найден.";
        return Redirect(Url.Action("Details", "Catalog", new
        {
            id = productId
        }) + "#product-reviews");
    }
    public IActionResult Orders() => View(orders.All);

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ChangeOrderStatus(int id, string status)
    {
        TempData["Message"] = orders.ChangeStatus(id, status, out var error) ? "Статус заказа обновлён." : error;
        return Redirect(Url.Action(nameof(Orders)) + "#order-" + id);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult AddProduct(Product product, IFormFile? photo)
    {
        if (string.IsNullOrWhiteSpace(product.Name) || string.IsNullOrWhiteSpace(product.Brand) || product.Price <= 0)
        {
            TempData["Message"] = "Заполните название, бренд и корректную цену.";
        }
        else
        {
            var savedPhoto = SavePhoto(photo);
            if (savedPhoto is null && photo is { Length: > 0 })
            {
                TempData["Message"] = "Не удалось загрузить фото: допустимы JPG, PNG, WEBP, GIF до 5 МБ.";
            }
            else
            {
                if (savedPhoto is not null)
                {
                    product.ImageUrl = savedPhoto;
                }

                catalog.Add(product);
                TempData["Message"] = "Товар добавлен.";
            }
        }
        return RedirectToAction(nameof(Products));
    }

    public IActionResult EditProduct(int id) => catalog.Find(id) is { } product ? View(product) : NotFound();

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult EditProduct(Product product, IFormFile? photo)
    {
        if (string.IsNullOrWhiteSpace(product.Name) || product.Price <= 0)
        {
            return View(product);
        }

        var savedPhoto = SavePhoto(photo);
        if (savedPhoto is null && photo is { Length: > 0 })
        {
            TempData["Message"] = "Не удалось загрузить фото: допустимы JPG, PNG, WEBP, GIF до 5 МБ.";
            return RedirectToAction(nameof(EditProduct), new
            {
                id = product.Id
            });
        }
        if (savedPhoto is not null)
        {
            product.ImageUrl = savedPhoto;
        }

        if (!catalog.Update(product))
        {
            return NotFound();
        }

        TempData["Message"] = "Изменения сохранены.";
        return RedirectToAction(nameof(Products));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult DeleteProduct(int id)
    {
        TempData["Message"] = catalog.Remove(id) ? "Товар удалён." : "Товар не найден.";
        return RedirectToAction(nameof(Products));
    }

    private string? SavePhoto(IFormFile? photo)
    {
        if (photo is not { Length: > 0 })
        {
            return null;
        }

        var extension = Path.GetExtension(photo.FileName).ToLowerInvariant();
        if (!AllowedPhotoExtensions.Contains(extension) || photo.Length > 5 * 1024 * 1024)
        {
            return null;
        }

        var directory = Path.Combine(environment.WebRootPath, "images", "products");
        Directory.CreateDirectory(directory);
        var fileName = $"upload-{Guid.NewGuid():N}{extension}";
        using var stream = new FileStream(Path.Combine(directory, fileName), FileMode.Create);
        photo.CopyTo(stream);
        return $"/images/products/{fileName}";
    }
}
