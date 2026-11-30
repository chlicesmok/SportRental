namespace MelodyStore.Models;

public sealed class ProductReview
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int OrderId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string Text { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public bool IsVerifiedPurchase { get; set; }
    public bool IsSample { get; set; }
    public bool IsDeleted { get; set; }
    public bool DeletedByAuthor { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
