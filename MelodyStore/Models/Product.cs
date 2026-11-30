namespace MelodyStore.Models;

public sealed class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? OldPrice { get; set; }
    public double Rating { get; set; }
    public int Reviews { get; set; }
    public string Badge { get; set; } = string.Empty;
    public string Accent { get; set; } = "#147cff";
    public int Stock { get; set; }
    public string Description { get; set; } = string.Empty;
    public string[] Features { get; set; } = Array.Empty<string>();
    public bool IsFeatured { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
    public string PhotoCredit { get; set; } = string.Empty;
    public int ContentVersion { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayBadge => OldPrice > Price
        ? $"−{Math.Round((1 - Price / OldPrice.GetValueOrDefault()) * 100)}%"
        : Badge.StartsWith('-') ? "Выбор" : Badge;
}
