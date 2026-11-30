namespace MelodyStore.Models;

public sealed record ReviewPurchaseOption(
    int OrderId,
    int ProductId,
    string OrderNumber,
    string ProductName,
    DateTime PurchasedAt);
