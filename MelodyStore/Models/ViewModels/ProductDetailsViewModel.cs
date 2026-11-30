namespace MelodyStore.Models;

public sealed class ProductDetailsViewModel
{
    public Product Product { get; init; } = new();
    public IReadOnlyList<ProductReview> Reviews { get; init; } = [];
    public IReadOnlyList<ReviewPurchaseOption> EligiblePurchases { get; init; } = [];
    public bool HasReviewedPurchase { get; init; }
    public string ReviewMessage { get; init; } = string.Empty;
    public IReadOnlySet<int> EditableReviewIds { get; init; } = new HashSet<int>();
}
