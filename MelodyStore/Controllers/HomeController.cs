using System.Diagnostics;
using MelodyStore.Models;
using MelodyStore.Services;
using Microsoft.AspNetCore.Mvc;

namespace MelodyStore.Controllers;

public class HomeController(ProductCatalog catalog) : Controller
{
    public IActionResult Index()
    {
        var products = catalog.All;
        var captions = new Dictionary<string, string>
        {
            ["Электрогитары"] = "От блюза до металла",
            ["Акустические гитары"] = "Живой и тёплый звук",
            ["Бас-гитары"] = "Основа любого грува",
            ["Клавишные"] = "Сцена и домашняя студия",
            ["Ударные"] = "Ритм без компромиссов",
            ["Наушники"] = "Слышать каждую деталь",
            ["Микрофоны"] = "Голос крупным планом",
            ["Усилители"] = "Характер и мощность"
        };
        var categories = products.GroupBy(x => x.Category).OrderByDescending(x => x.Count()).Take(8)
            .Select(group => new HomeCategory(group.Key, group.Count(), group.First().ImageUrl, captions.GetValueOrDefault(group.Key, "Оборудование для музыкантов"))).ToList();
        var spotlight = new[] { "Электрогитары", "Акустические гитары", "Ударные" }
            .Select(category => products.FirstOrDefault(p => p.Category == category && (category != "Электрогитары" || p.Brand == "Yamaha"))
                ?? products.FirstOrDefault(p => p.Category == category))
            .OfType<Product>().ToList();
        return View(new HomeViewModel { Featured = products.Where(x => x.IsFeatured).Take(8).ToList(), Categories = categories, Spotlight = spotlight });
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
