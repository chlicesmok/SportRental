namespace MelodyStore.Models;

public sealed class CustomerUser
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Salt { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime RegisteredAt { get; set; }
    public int LoyaltyPoints { get; set; }
    public List<LoyaltyEntry> LoyaltyHistory { get; set; } = [];
}
