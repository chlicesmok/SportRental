namespace MelodyStore.Models;

public sealed record OrderStatusEvent(string Status, DateTime ChangedAt);
