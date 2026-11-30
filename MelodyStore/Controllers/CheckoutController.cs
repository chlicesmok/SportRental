using System.Security.Claims;
using System.Text.Json;
using MelodyStore.Models;
using MelodyStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MelodyStore.Controllers;

[Authorize]
public sealed class CheckoutController(
    ProductCatalog catalog,
    OrderService orders,
    ProductReviewService reviews,
    PurchaseAccessService purchases,
    UserAccountService accounts) : Controller
{
    private static readonly HashSet<string> PaymentMethods = ["yookassa", "sbp", "bank_card", "cash"];

    private string AccountEmail => User.Identity?.IsAuthenticated == true
        ? User.FindFirstValue(ClaimTypes.Email) ?? string.Empty
        : string.Empty;

    [HttpGet]
    public IActionResult Index()
    {
        return View(new CheckoutViewModel
        {
            Email = AccountEmail,
            BonusBalance = GetBonusBalance()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Index(CheckoutViewModel model)
    {
        model.BonusBalance = GetBonusBalance();
        ValidateCustomerAndPayment(model);

        var cart = ReadCart(model.CartJson);
        ValidateCart(cart);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Количество объединяется до проверки склада, чтобы две строки одного
        // товара не позволяли заказать больше остатка.
        var combinedCart = cart!
            .GroupBy(line => line.Id)
            .Select(group => new CartLine { Id = group.Key, Qty = group.Sum(line => line.Qty) })
            .ToList();

        var items = BuildOrderItems(combinedCart);
        if (items is null)
        {
            return View(model);
        }

        var subtotal = items.Sum(item => item.Price * item.Quantity);
        if (model.BonusToSpend > Math.Floor(subtotal * .3m))
        {
            ModelState.AddModelError(nameof(model.BonusToSpend), "Баллами можно оплатить до 30% стоимости товаров.");
            return View(model);
        }

        if (!catalog.Reserve(items.Select(item => (item.ProductId, item.Quantity))))
        {
            ModelState.AddModelError("", "Недостаточно товара на складе.");
            return View(model);
        }

        Order order;
        try
        {
            order = orders.Create(BuildOrder(model, items));
        }
        catch (InvalidOperationException error)
        {
            // Баллы могли измениться после открытия формы. Если создание заказа
            // отклонено, освобождаем уже зарезервированные товары.
            catalog.Release(items.Select(item => (item.ProductId, item.Quantity)));
            ModelState.AddModelError("", error.Message);
            return View(model);
        }

        purchases.RememberOrder(HttpContext, order.Id);

        var nextPage = model.PaymentMethod == "cash" ? nameof(Success) : nameof(Payment);
        return RedirectToAction(nextPage, new { id = order.Id });
    }

    private int GetBonusBalance() => Math.Max(0, accounts.Find(AccountEmail)?.LoyaltyPoints ?? 0);

    private void ValidateCustomerAndPayment(CheckoutViewModel model)
    {
        if (!InputRules.ValidEmail(model.Email ?? string.Empty))
        {
            ModelState.AddModelError(nameof(model.Email), "Укажите полный email с доменом, например name@example.ru.");
        }

        if (model.BonusToSpend > model.BonusBalance)
        {
            ModelState.AddModelError(nameof(model.BonusToSpend), "Недостаточно баллов на счёте.");
        }

        if (!PaymentMethods.Contains(model.PaymentMethod))
        {
            ModelState.AddModelError("", "Выберите способ оплаты.");
        }
    }

    private static List<CartLine>? ReadCart(string cartJson)
    {
        try
        {
            return JsonSerializer.Deserialize<List<CartLine>>(
                cartJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            // Повреждённая корзина обрабатывается той же проверкой, что и пустая.
            return null;
        }
    }

    private void ValidateCart(List<CartLine>? cart)
    {
        if (cart is null || cart.Count == 0)
        {
            ModelState.AddModelError("", "Корзина пуста.");
        }
        else if (cart.Count > 150 || cart.Any(line => line.Qty is < 1 or > 99))
        {
            ModelState.AddModelError("", "Некорректное количество товаров.");
        }
    }

    private List<OrderItem>? BuildOrderItems(IEnumerable<CartLine> cart)
    {
        var items = new List<OrderItem>();
        foreach (var line in cart)
        {
            var product = catalog.Find(line.Id);
            if (product is null || line.Qty < 1 || product.Stock < line.Qty)
            {
                ModelState.AddModelError("", "Один из товаров закончился или изменился. Обновите корзину.");
                return null;
            }

            // Название и цену берём из каталога, а не из данных браузера.
            items.Add(new OrderItem
            {
                ProductId = product.Id,
                Name = $"{product.Brand} {product.Name}",
                Price = product.Price,
                Quantity = line.Qty
            });
        }
        return items;
    }

    private Order BuildOrder(CheckoutViewModel model, List<OrderItem> items)
    {
        return new Order
        {
            LastName = model.LastName.Trim(),
            FirstName = model.FirstName.Trim(),
            MiddleName = model.MiddleName.Trim(),
            CustomerName = $"{model.LastName.Trim()} {model.FirstName.Trim()} {model.MiddleName.Trim()}",
            Email = model.Email?.Trim() ?? string.Empty,
            AccountEmail = AccountEmail,
            Phone = model.Phone.Trim(),
            City = model.City.Trim(),
            Street = model.Street.Trim(),
            House = model.House.Trim(),
            Apartment = model.Apartment.Trim(),
            Address = $"ул. {model.Street.Trim()}, д. {model.House.Trim()}, кв./офис {model.Apartment.Trim()}",
            Comment = model.Comment?.Trim() ?? "",
            PaymentMethod = model.PaymentMethod,
            BonusSpent = model.BonusToSpend,
            Status = model.PaymentMethod == "cash" ? "Подтверждён" : "Ожидает оплаты",
            Items = items,
            Total = items.Sum(item => item.Price * item.Quantity)
        };
    }

    [HttpGet]
    public IActionResult Payment(int id)
    {
        var order = orders.Find(id);
        if (order is null)
        {
            return NotFound();
        }

        return CanAccess(order) ? View(order) : Forbid();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ConfirmPayment(int id)
    {
        var order = orders.Find(id);
        if (order is null)
        {
            return NotFound();
        }

        if (!CanAccess(order))
        {
            return Forbid();
        }

        if (!orders.MarkPaid(id))
        {
            return BadRequest("Этот заказ нельзя оплатить в текущем статусе.");
        }

        return RedirectToAction(nameof(Success), new
        {
            id
        });
    }

    public IActionResult Success(int id)
    {
        var order = orders.Find(id);
        if (order is null)
        {
            return NotFound();
        }

        if (!CanAccess(order))
        {
            return Forbid();
        }

        var buyer = purchases.GetBuyer(HttpContext);
        return View(new CheckoutSuccessViewModel
        {
            Order = order,
            EligibleReviews = reviews.EligiblePurchases(buyer).Where(purchase => purchase.OrderId == id).ToList(),
            ReviewedPurchases = reviews.ReviewedPurchases(buyer).Where(purchase => purchase.OrderId == id).ToList()
        });
    }

    public IActionResult Receipt(int id)
    {
        var order = orders.Find(id);
        if (order is null)
        {
            return NotFound();
        }

        return CanAccess(order) ? View(order) : Forbid();
    }

    private bool CanAccess(Order order) => User.IsInRole("Admin") || purchases.GetBuyer(HttpContext).Owns(order);

    private sealed class CartLine
    {
        public int Id { get; set; }
        public int Qty { get; set; }
    }
}
