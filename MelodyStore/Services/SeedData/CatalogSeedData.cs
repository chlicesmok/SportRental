using MelodyStore.Models;

namespace MelodyStore.Services;

internal static class CatalogSeedData
{
    internal static List<Product> BuildCuratedCatalog()
    {
        var groups = CuratedGroups();
        var colors = new[] { "#147cff", "#43d5a6", "#ff6a3d", "#e331ff", "#f2b84b", "#9167ff", "#ef4565", "#19b8a6" };
        var products = new List<Product>(150);
        var id = 1;
        foreach (var group in groups)
        {
            foreach (var entry in group.Items)
            {
                var parts = entry.Split('|', 2);
                var price = group.BasePrice + (id % 15) * group.PriceStep;
                var product = new Product
                {
                    Id = id,
                    Brand = parts[0],
                    Name = parts[1],
                    Category = group.Category,
                    Price = price,
                    OldPrice = id % 6 == 0 ? price + Math.Max(3000, group.PriceStep * 2) : null,
                    Rating = 4.5 + (id % 5) * 0.1,
                    Reviews = 24 + id * 3 % 387,
                    Badge = id % 11 == 0 ? "Новинка" : id % 7 == 0 ? "-10%" : id % 5 == 0 ? "Хит" : "Выбор",
                    Accent = colors[id % colors.Length],
                    Stock = 3 + id * 7 % 24,
                    Description = ProductCopyFactory.Description(parts[0], parts[1], group.Category, id),
                    Features = [group.Feature1, group.Feature2, "Залог: возвращается после сдачи", "Проверка перед выдачей: включена"],
                    IsFeatured = id <= 16,
                    PhotoCredit = $"Изображение модели {parts[0]} {parts[1]}"
                };
                product.ImageUrl = ResolveImage(product);
                products.Add(product);
                id++;
            }
        }
        return products;
    }

    internal static string ResolveImage(Product product) => product.Id is >= 1 and <= 150
        ? $"/images/products/model-{product.Id:D3}.jpg"
        : string.Empty;

    internal static CatalogGroup[] CuratedGroups() =>
    [
        new("Зимний прокат", "/images/products/winter.jpg", 850, 150, "Зимний инвентарь для горнолыжных курортов и трасс любого уровня.", "Сезон: Зима", "Состояние: Отличное", [
            "Salomon|Горные лыжи взрослые (комплект)", "Atomic|Горные лыжи детские (70-130 см)", "Burton|Сноуборд взрослый (all-mountain)", "Salomon|Сноуборд детский", "Head|Ботинки горнолыжные взрослые", "Burton|Ботинки сноубордические", "Leki|Палки горнолыжные", "Alpina|Шлем горнолыжный", "Oakley|Маска горнолыжная", "Salomon|Перчатки горнолыжные", "Outventure|Куртка горнолыжная", "Nordway|Штаны горнолыжные", "Demon|Защитные шорты (падпады)", "Snowcars|Тюбинг (ватрушка)", "Комплект|Лыжный комплект «под ключ»" ]),
        new("Летний / Туризм", "/images/products/summer.jpg", 550, 100, "Туристическое снаряжение для походов, кемпинга и отдыха на природе.", "Сезон: Лето", "Тип: Туризм", [
            "Outventure|Палатка 2-местная", "Nova Tour|Палатка 3-местная", "Outventure|Палатка 4-местная", "Red Fox|Рюкзак 40-45 л", "Red Fox|Рюкзак 60-65 л", "Bask|Рюкзак 80-85 л", "Outventure|Спальник (до -7°C)", "AZIMUT|SUP-борд (комплект)", "Yuka|Жилет спасательный", "Aqua Marina|Весло для SUP", "Nova Tour|Треккинговые палки (пара)", "Outventure|Коврик туристический", "Kovea|Горелка газовая + баллон", "Nova Tour|Котёл / набор посуды", "Nova Tour|Фонарь налобный" ]),
        new("Велопрокат", "/images/products/bike.jpg", 500, 200, "Велосипеды для города, пересечённой местности и прогулок.", "Тип: Велосипед", "Состояние: Обслужен", [
            "Merida|Велосипед городской", "Merida|Велосипед горный (MTB)", "Stels|Велосипед детский (16-24\")", "Forward|Фэтбайк (широкие покрышки)", "Kugoo|Электровелосипед", "Ninebot|Электросамокат", "Powerslide|Роликовые коньки", "Element|Скейтборд / круизер", "Kali|Велозащитный набор (шлем+наколенники)", "Mikasa|Мяч волейбольный", "Adidas|Мяч футбольный", "Yonex|Бадминтон (2 ракетки + 3 пера)", "Butterfly|Настольный теннис", "Winmau|Дартс (набор)", "Outventure|Бадминтон-сетка + стойки" ]),
        new("Прокат на курортах", "/images/products/mountain.jpg", 1500, 500, "Премиальный инвентарь для фрирайда и ски-тура на курортах.", "Тип: Фрирайд", "Уровень: Профи", [
            "Rossignol|Горные лыжи премиум (фрирайд)", "Jones|Сноуборд фрирайд / сплитборд", "BRP|Снегоход (тур с инструктором)", "BRP|Экипировка для снегохода", "Rossignol|Лыжи беговые с ботинками", "Salomon|Лыжный комплект VIP", "Burton|Сноуборд-комплект VIP", "Salomon|Шлем премиум", "Oakley|Маска премиум", "Demon|Защита премиум" ]),
        new("Экипировка", "/images/products/gear.jpg", 300, 50, "Защитная экипировка и аксессуары для безопасного катания.", "Тип: Защита", "Назначение: Безопасность", [
            "Alpina|Шлем горнолыжный детский", "Outventure|Перчатки зимние", "Nordway|Термобелье", "Kali|Наколенники и налокотники", "Demon|Защита спины", "Oakley|Очки сменные линзы", "Salomon|Маска детская", "Burton|Рюкзак для сноуборда", "Outventure|Чехол для лыж", "Salomon|Термос для чая" ]),
        new("Аксессуары", "/images/products/accessories.jpg", 150, 30, "Полезные мелочи для комфортного отдыха и тренировок.", "Тип: Аксессуар", "Состояние: Новое", [
            "Nordway|Санки-ледянки", "Outventure|Гермомешок", "Nova Tour|Кружка походная", "Kovea|Набор посуды", "Fenix|Фонарь налобный", "Outventure|Коврик для фитнеса", "Nike|Скакалка", "Adidas|Эспандер", "Demix|Бутылка для воды", "Outventure|Компрессионный мешок" ])
    ];

    internal sealed record CatalogGroup(string Category, string ImageUrl, decimal BasePrice, decimal PriceStep, string Description, string Feature1, string Feature2, string[] Items);
}
