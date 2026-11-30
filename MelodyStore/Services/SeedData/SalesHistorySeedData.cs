using MelodyStore.Models;

namespace MelodyStore.Services.SeedData;

internal static class SalesHistorySeedData
{
    internal static bool Ensure(List<Order> orders)
    {
        {
            if (orders.Count >= 96)
            {
                return false;
            }
        }
        var names = new[] { "Иван Петров", "Анна Смирнова", "Сергей Кузнецов", "Екатерина Попова", "Дмитрий Соколов", "Ольга Лебедева", "Максим Козлов", "Наталья Новикова", "Андрей Морозов", "Татьяна Волкова", "Алексей Соловьев", "Мария Васильева" };
        var cities = new[] { "Москва", "Санкт-Петербург", "Сочи", "Красная Поляна", "Казань", "Екатеринбург", "Новосибирск", "Самара" };

        // ID товаров и их названия из нашего спортивного каталога
        var products = new (int, string, decimal)[]
        {
            (1, "Горные лыжи взрослые (комплект)", 850m),
            (3, "Сноуборд взрослый (all-mountain)", 850m),
            (46, "Палатка 2-местная", 550m),
            (53, "SUP-борд (комплект)", 900m),
            (61, "Велосипед городской", 500m),
            (62, "Велосипед горный (MTB)", 700m),
            (8, "Шлем горнолыжный", 250m),
            (49, "Рюкзак 40-45 л", 250m)
        };

        while (orders.Count < 96)
        {
            var i = orders.Count;

            // Формируем корзину из 1-2 товаров
            var items = new List<OrderItem>();
            var first = products[(i * 3) % products.Length];
            var qty1 = i % 9 == 0 ? 3 : 1; // Иногда сдают по 3 штуки
            items.Add(new OrderItem { ProductId = first.Item1, Name = first.Item2, Price = first.Item3, Quantity = qty1 });

            // Каждый 4-й заказ — комбинированный (например, лыжи + шлем)
            if (i % 4 == 0)
            {
                var second = products[(i * 5 + 2) % products.Length];
                items.Add(new OrderItem { ProductId = second.Item1, Name = second.Item2, Price = second.Item3, Quantity = 1 });
            }

            // Разбрасываем даты по последним 90 дням (чтобы графики были красивыми)
            var created = DateTime.Now.Date.AddDays(-(i % 90)).AddHours(10 + i % 10).AddMinutes((i * 7) % 60);

            // Определяем статус (последние 2 дня — Новые, остальные — Доставлен/Оплачен)
            var status = (DateTime.Now - created).TotalDays < 2 ? "Новый" : (i % 7 == 0 ? "В пути" : "Доставлен");
            var isPaid = status == "Доставлен" || i % 3 == 0;

            var total = items.Sum(x => x.Price * x.Quantity);

            orders.Add(new Order
            {
                Id = i + 1,
                Number = $"SP-{1001 + i}",
                CreatedAt = created,
                CustomerName = names[i % names.Length],
                Email = $"client{i + 1}@example.ru",
                Phone = $"+7 900 000-{i:D2}-{(i * 3) % 100:D2}",
                City = cities[i % cities.Length],
                Address = "Адрес проката указан",
                PaymentMethod = "yookassa",
                ReceiptNumber = $"RC-{created:yyyyMMdd}-{i + 1:D5}",
                Status = status,
                IsPaid = isPaid,
                Items = items,
                Subtotal = total,
                Total = total,
                BonusEarned = (int)(total * 0.05m)
            });
        }
        return true;
    }
}
