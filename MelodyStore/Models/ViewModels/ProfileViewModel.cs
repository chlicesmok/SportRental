namespace MelodyStore.Models;

public sealed class ProfileViewModel
{
    public CustomerUser? Customer { get; init; }
    public bool IsAdmin { get; init; }
    public IReadOnlyList<Order> Orders { get; init; } = [];
    public IReadOnlyList<ReviewPurchaseOption> EligibleReviews { get; init; } = [];
    public IReadOnlyList<ReviewPurchaseOption> ReviewedPurchases { get; init; } = [];
}
