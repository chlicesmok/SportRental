using System.Security.Claims;
using MelodyStore.Models;
using MelodyStore.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MelodyStore.Controllers;

public sealed class AccountController(
    UserAccountService accounts,
    OrderService orders,
    PasswordResetService resets,
    EmailService email,
    AdminAccountService adminAccounts,
    ProductReviewService reviews,
    PurchaseAccessService purchases) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string email, string password, bool remember, string? returnUrl = null)
    {
        var user = accounts.Verify(email ?? "", password ?? "");
        if (user is null)
        {
            // Администратор входит через ту же форму: почта + пароль.
            if (adminAccounts.Verify(email ?? "", password ?? "", out var adminEmail, out var adminName))
            {
                await SignInAdmin(adminName, adminEmail, remember);
                return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Action("Index", "Admin")!);
            }
            ModelState.AddModelError("", "Неверная почта или пароль.");
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }
        await SignIn(user, remember);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Action(nameof(Profile))!);
    }

    [HttpGet] public IActionResult Register() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(string email, string password, string confirmation)
    {
        if (password != confirmation)
        {
            ModelState.AddModelError("", "Пароли не совпадают.");
            return View();
        }
        if (adminAccounts.Resolve(email ?? "") is not null)
        {
            ModelState.AddModelError("", "Этот email уже используется. Войдите в существующий профиль.");
            return View();
        }
        if (!accounts.Register(email ?? "", password ?? "", out var error))
        {
            ModelState.AddModelError("", error);
            return View();
        }
        var user = accounts.Find(email ?? string.Empty)!;
        await SignIn(user, false);
        TempData["Message"] = "Добро пожаловать в Melody & Co.! Начислено 500 приветственных баллов.";
        return RedirectToAction(nameof(Profile));
    }

    public IActionResult Profile()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return RedirectToAction(nameof(Login), new
            {
                returnUrl = Url.Action(nameof(Profile))
            });
        }

        var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
        var customer = accounts.Find(email);
        var buyer = purchases.GetBuyer(HttpContext);
        return View(new ProfileViewModel
        {
            Customer = customer,
            IsAdmin = User.IsInRole("Admin"),
            Orders = orders.All.Where(buyer.Owns).Take(10).ToList(),
            EligibleReviews = reviews.EligiblePurchases(buyer),
            ReviewedPurchases = reviews.ReviewedPurchases(buyer)
        });
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet] public IActionResult ForgotPassword() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(string emailAddress)
    {
        var user = accounts.Find(emailAddress ?? "");
        if (user is null)
        {
            // Если почта принадлежит одному из администраторов — код восстановления уходит на неё.
            var adminEmail = adminAccounts.Resolve(emailAddress ?? "");
            if (adminEmail is null)
            {
                ModelState.AddModelError("", "Профиль с такой почтой не найден.");
                return View();
            }
            var adminCode = resets.Issue(adminEmail);
            var adminDelivery = await email.SendResetCodeAsync(adminEmail, adminCode);
            TempData["CustomerResetEmail"] = adminEmail;
            if (adminDelivery.IsDemo)
            {
                TempData["CustomerDemoCode"] = adminDelivery.DemoCode;
            }

            return RedirectToAction(nameof(VerifyCode));
        }
        var code = resets.Issue(user.Email);
        var delivery = await email.SendResetCodeAsync(user.Email, code);
        TempData["CustomerResetEmail"] = user.Email;
        if (delivery.IsDemo)
        {
            TempData["CustomerDemoCode"] = delivery.DemoCode;
        }

        return RedirectToAction(nameof(VerifyCode));
    }

    [HttpGet]
    public IActionResult VerifyCode()
    {
        ViewBag.Email = TempData.Peek("CustomerResetEmail") as string;
        ViewBag.DemoCode = TempData.Peek("CustomerDemoCode") as string;
        return string.IsNullOrEmpty(ViewBag.Email) ? RedirectToAction(nameof(ForgotPassword)) : View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult VerifyCode(string code)
    {
        var address = TempData.Peek("CustomerResetEmail") as string;
        if (string.IsNullOrEmpty(address))
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        if (!resets.Verify(address, code ?? ""))
        {
            ModelState.AddModelError("", "Код неверен, истёк или превышено число попыток.");
            ViewBag.Email = address;
            ViewBag.DemoCode = TempData.Peek("CustomerDemoCode") as string;
            return View();
        }
        HttpContext.Session.SetString("CustomerResetVerified", address);
        return RedirectToAction(nameof(ResetPassword));
    }

    [HttpGet] public IActionResult ResetPassword() => HttpContext.Session.GetString("CustomerResetVerified") is null ? RedirectToAction(nameof(ForgotPassword)) : View();

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ResetPassword(string password, string confirmation)
    {
        var address = HttpContext.Session.GetString("CustomerResetVerified");
        if (address is null)
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        if (password?.Length < 8 || password != confirmation)
        {
            ModelState.AddModelError("", "Пароли должны совпадать и содержать не менее 8 символов.");
            return View();
        }
        if (!accounts.ChangePassword(address, password!))
        {
            adminAccounts.ChangePassword(address, password!);
        }

        HttpContext.Session.Remove("CustomerResetVerified");
        TempData["Message"] = "Пароль изменён. Теперь войдите с новым паролем.";
        return RedirectToAction(nameof(Login));
    }

    private async Task SignIn(CustomerUser user, bool remember)
    {
        var claims = new[] { new Claim(ClaimTypes.Name, user.Email), new Claim(ClaimTypes.Email, user.Email), new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Role, "User") };
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)), new AuthenticationProperties
        {
            IsPersistent = remember
        });
    }

    private async Task SignInAdmin(string displayName, string email, bool remember)
    {
        var claims = new[] { new Claim(ClaimTypes.Name, displayName), new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Role, "Admin") };
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)), new AuthenticationProperties
        {
            IsPersistent = remember
        });
    }
}
