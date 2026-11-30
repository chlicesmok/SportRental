namespace MelodyStore.Models;

public sealed class HomeViewModel
{
    public IReadOnlyList<Product> Featured { get; init; } = [];
    public IReadOnlyList<HomeCategory> Categories { get; init; } = [];
    public IReadOnlyList<Product> Spotlight { get; init; } = [];
}
