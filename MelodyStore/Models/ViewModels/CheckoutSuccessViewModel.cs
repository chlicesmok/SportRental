using MelodyStore.Models;

namespace MelodyStore.Models;

public sealed class CheckoutSuccessViewModel
{
    public Order Order { get; init; } = new();
    public IReadOnlyList<ReviewPurchaseOption> EligibleReviews { get; init; } = Array.Empty<ReviewPurchaseOption>();
    public IReadOnlyList<ReviewPurchaseOption> ReviewedPurchases { get; init; } = Array.Empty<ReviewPurchaseOption>();
}
