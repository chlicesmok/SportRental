using MelodyStore.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddSingleton<ProductCatalog>();
builder.Services.AddSingleton<ProductPhotoService>();
builder.Services.AddSingleton<FavoriteService>();
builder.Services.AddSingleton<AdminDashboardService>();
builder.Services.AddSingleton<OrderService>();
builder.Services.AddSingleton<ProductReviewService>();
builder.Services.AddSingleton<PurchaseAccessService>();
builder.Services.AddSingleton<AdminAccountService>();
builder.Services.AddSingleton<PasswordResetService>();
builder.Services.AddSingleton<EmailService>();
builder.Services.AddSingleton<UserAccountService>();
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(15);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
var keyDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "Keys");
Directory.CreateDirectory(keyDirectory);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));

var app = builder.Build();

_ = app.Services.GetRequiredService<ProductCatalog>();
_ = app.Services.GetRequiredService<ProductReviewService>();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();
app.UseStaticFiles();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
