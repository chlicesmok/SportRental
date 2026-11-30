namespace MelodyStore.Models;

public sealed class AdminDashboardViewModel
{
    public decimal Revenue { get; init; }
    public decimal Expenses { get; init; }
    public decimal Profit { get; init; }
    public int Orders { get; init; }
    public int Customers { get; init; }
    public decimal Average { get; init; }
    public IReadOnlyList<MonthlySalesPoint> Chart { get; init; } = [];
    public string ChartGranularity { get; init; } = "monthly";
    public string PeriodLabel { get; init; } = "Всё время";
    public string Period { get; init; } = "all";
    public string? Date { get; init; }
    public decimal? Growth { get; init; }
    public IReadOnlyList<CategoryShare> CategorySales { get; init; } = [];
    public IReadOnlyList<Order> RecentOrders { get; init; } = [];
}
