namespace MelodyStore.Models;

public sealed record LoyaltyEntry(string Key, int Points, string Description, DateTime CreatedAt);
