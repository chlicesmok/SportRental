using System.Text.Json;

namespace MelodyStore.Services;

public sealed class ProductPhotoService
{
    private readonly Dictionary<string, PhotoLayout> _layouts;
    public ProductPhotoService(IWebHostEnvironment environment)
    {
        var path = Path.Combine(environment.ContentRootPath, "App_Data", "product-image-layouts.json");
        _layouts = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, PhotoLayout>>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? [] : [];
    }
    public PhotoLayout? Get(string url) => url.StartsWith("/images/products/model-", StringComparison.Ordinal)
        ? _layouts.GetValueOrDefault(Path.GetFileName(url)) : null;
}

public sealed class PhotoLayout
{
    public string ViewBox { get; set; } = "0 0 1040 1040";
    public int Width { get; set; } = 1040;
    public int Height { get; set; } = 1040;
}
