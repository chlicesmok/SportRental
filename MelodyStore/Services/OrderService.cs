using System.Text.Json;
using MelodyStore.Models;
using MelodyStore.Services.SeedData;

namespace MelodyStore.Services;

public sealed class OrderService
{
    private readonly object _gate = new();
    private readonly string _path;
    private List<Order> _orders;
    private readonly UserAccountService _accounts;
    private readonly ProductCatalog _catalog;

    public static readonly string[] Statuses =
        new[] { "Ожидает подтверждения", "Подтверждён", "Оплачен", "Выдан", "Возвращён", "Отменён" };

    public static readonly string[] DeliveryStatuses =
        new[] { "Подтверждён", "Оплачен", "Выдан", "Возвращён" };

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public OrderService(IWebHostEnvironment environment, UserAccountService accounts, ProductCatalog catalog)
    {
        _accounts = accounts;
        _catalog = catalog;
        var directory = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "orders.json");
        try
        {
            _orders = File.Exists(_path)
                ? JsonSerializer.Deserialize<List<Order>>(File.ReadAllText(_path)) ?? new()
                : new();
        }
        catch
        {
            _orders = new();
        }

        if (EnsureSalesHistory() | NormalizeHistory() | MigrateLoyalty())
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(_orders, Json));
        }
    }

    public IReadOnlyList<Order> All
    {
        get
        {
            lock (_gate)
            {
                return _orders.OrderByDescending(x => x.CreatedAt).ToList();
            }
        }
    }

    public Order? Find(int id)
    {
        lock (_gate)
        {
            return _orders.FirstOrDefault(x => x.Id == id);
        }
    }

    public Order Create(Order order)
    {
        lock (_gate)
        {
            order.Id = _orders.Count == 0 ? 1 : _orders.Max(x => x.Id) + 1;
            order.Number = $"SP-{1000 + order.Id}";
            order.CreatedAt = DateTime.Now;
            order.ReceiptNumber = $"RC-{order.CreatedAt:yyyyMMdd}-{order.Id:D5}";
            order.Subtotal = order.Items.Sum(x => x.Price * x.Quantity);

            if (order.BonusSpent < 0 || order.BonusSpent > Math.Floor(order.Subtotal * .3m))
            {
                throw new InvalidOperationException("Баллами можно оплатить до 30% стоимости проката.");
            }

            if (order.BonusSpent > 0 && !_accounts.AdjustPoints(
                    order.AccountEmail, -order.BonusSpent,
                    $"spend:{order.Id}", $"Списание за бронь {order.Number}"))
            {
                throw new InvalidOperationException("Недостаточно баллов. Обновите баланс и повторите.");
            }

            order.Total = order.Subtotal - order.BonusSpent;
            order.BonusEarned = _accounts.Find(order.AccountEmail) is null
                ? 0
                : (int)Math.Floor(order.Total * .05m);
            order.StatusHistory.Add(new(order.Status, order.CreatedAt));
            _orders.Add(order);
            File.WriteAllText(_path, JsonSerializer.Serialize(_orders, Json));
            return order;
        }
    }

    public bool MarkPaid(int id)
    {
        lock (_gate)
        {
            var order = _orders.FirstOrDefault(x => x.Id == id);
            if (order is null || order.Status == "Отменён")
                return false;
            if (order.IsPaid)
                return true;
            if (order.Status is not ("Ожидает подтверждения" or "Подтверждён" or "Новый"))
            {
                return false;
            }

            order.Status = "Оплачен";
            order.IsPaid = true;
            order.StatusHistory.Add(new(order.Status, DateTime.Now));
            CreditPoints(order);

            if (string.IsNullOrWhiteSpace(order.ReceiptNumber))
            {
                order.ReceiptNumber = $"RC-{DateTime.Now:yyyyMMdd}-{order.Id:D5}";
            }

            File.WriteAllText(_path, JsonSerializer.Serialize(_orders, Json));
            return true;
        }
    }

    public static IReadOnlyList<string> NextStatuses(Order order)
    {
        if (order.Status is "Отменён" or "Возвращён")
            return Array.Empty<string>();
        if (order.Status == "Ожидает подтверждения")
            return new[] { "Подтверждён", "Отменён" };
        if (order.Status == "Подтверждён")
            return new[] { "Оплачен", "Отменён" };
        if (order.Status == "Оплачен")
            return new[] { "Выдан", "Отменён" };
        if (order.Status == "Выдан")
            return new[] { "Возвращён", "Отменён" };
        return new[] { "Отменён" };
    }

    public bool ChangeStatus(int id, string status, out string error)
    {
        lock (_gate)
        {
            var order = _orders.FirstOrDefault(x => x.Id == id);
            if (order is null)
            {
                error = "Заказ не найден.";
                return false;
            }

            if (!NextStatuses(order).Contains(status))
            {
                error = "Этот переход статуса недоступен. Обновите страницу.";
                return false;
            }

            if (status == "Оплачен")
            {
                var ok = MarkPaid(id);
                error = ok ? string.Empty : "Заказ нельзя отметить оплаченным в текущем статусе.";
                return ok;
            }

            if (status == "Отменён" && !order.CancellationProcessed)
            {
                if (order.BonusSpent > 0)
                {
                    _accounts.AdjustPoints(order.AccountEmail, order.BonusSpent,
                        $"refund:{id}", $"Возврат баллов за {order.Number}");
                }

                if (order.LoyaltyProcessed && order.BonusEarned > 0)
                {
                    _accounts.AdjustPoints(order.AccountEmail, -order.BonusEarned,
                        $"reverse:{id}", $"Отмена начисления за {order.Number}", true);
                }

                _catalog.Release(order.Items.Select(x => (x.ProductId, x.Quantity)));
                order.CancellationProcessed = true;
            }

            order.Status = status;

            if (status == "Возвращён")
            {
                order.IsPaid = true;
                CreditPoints(order);
            }

            order.StatusHistory.Add(new(status, DateTime.Now));
            File.WriteAllText(_path, JsonSerializer.Serialize(_orders, Json));
            error = string.Empty;
            return true;
        }
    }

    private void CreditPoints(Order order)
    {
        if (order.LoyaltyProcessed || order.BonusEarned <= 0)
            return;

        if (_accounts.AdjustPoints(order.AccountEmail, order.BonusEarned,
                $"earn:{order.Id}", $"Начисление за {order.Number}"))
        {
            order.LoyaltyProcessed = true;
        }
    }

    private bool MigrateLoyalty()
    {
        var changed = false;
        foreach (var order in _orders)
        {
            if (order.BonusEarned == 0 && !string.IsNullOrWhiteSpace(order.AccountEmail) && order.Total > 0)
            {
                order.BonusEarned = (int)Math.Floor(order.Total * .05m);
                changed = true;
            }

            if (!order.LoyaltyProcessed && order.BonusEarned > 0 &&
                (order.IsPaid || order.Status == "Возвращён") && order.Status != "Отменён")
            {
                var before = order.LoyaltyProcessed;
                CreditPoints(order);
                changed |= order.LoyaltyProcessed != before;
            }
        }
        return changed;
    }

    private bool EnsureSalesHistory() => SalesHistorySeedData.Ensure(_orders);

    private bool NormalizeHistory()
    {
        var changed = false;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Fender Stratocaster Player Plus"] = "Горные лыжи взрослые (комплект)",
            ["Gibson Les Paul Standard"] = "Сноуборд взрослый (комплект)",
            ["Yamaha Pacifica 112V"] = "Велосипед горный (MTB)",
            ["Audio-Technica ATH-M50x"] = "SUP-борд (доска, весло, насос)",
            ["Novation Launchkey 49"] = "Палатка 2-местная",
            ["Yamaha Stage Keys"] = "Горные лыжи детские",
            ["Roland Drum Stage"] = "Велосипед городской",
            ["Shure Voice Studio"] = "Шлем горнолыжный"
        };

        foreach (var order in _orders)
        {
            if (order.Subtotal == 0)
            {
                order.Subtotal = order.Items.Sum(x => x.Price * x.Quantity);
                changed = true;
            }

            if (order.StatusHistory.Count == 0)
            {
                order.StatusHistory.Add(new(order.Status, order.CreatedAt));
                changed = true;
            }

            if (!order.IsPaid && order.Status is "Оплачен" or "Возвращён")
            {
                order.IsPaid = true;
                changed = true;
            }

            if (order.Status.Contains("демо", StringComparison.OrdinalIgnoreCase))
            {
                order.Status = "Оплачен";
                changed = true;
            }

            if (order.CustomerName.Equals("Тестовый покупатель", StringComparison.OrdinalIgnoreCase))
            {
                order.CustomerName = "Иван Петров";
                changed = true;
            }

            if (order.Address.Contains("Демо", StringComparison.OrdinalIgnoreCase))
            {
                order.Address = "Адрес проката указан";
                changed = true;
            }

            if (string.IsNullOrWhiteSpace(order.PaymentMethod))
            {
                order.PaymentMethod = "yookassa";
                changed = true;
            }

            if (string.IsNullOrWhiteSpace(order.ReceiptNumber))
            {
                order.ReceiptNumber = $"RC-{order.CreatedAt:yyyyMMdd}-{order.Id:D5}";
                changed = true;
            }

            foreach (var item in order.Items)
            {
                if (names.TryGetValue(item.Name, out var replacement) && item.Name != replacement)
                {
                    item.Name = replacement;
                    changed = true;
                }
            }
        }
        return changed;
    }
}
