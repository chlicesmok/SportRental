using Microsoft.AspNetCore.Mvc;
namespace MelodyStore.Controllers;

public sealed class InfoController : Controller
{
    // Старый адрес остаётся рабочим после удаления раздела из меню.
    public IActionResult Delivery() => RedirectToAction("Index", "Catalog");

    public IActionResult Warranty() => View();

    public IActionResult Loyalty() => View();
}
