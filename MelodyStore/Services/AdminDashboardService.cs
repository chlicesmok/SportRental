using System.Globalization;
using MelodyStore.Models;

namespace MelodyStore.Services;

public sealed class AdminDashboardService(ProductCatalog catalog, OrderService orders)
{
    public AdminDashboardViewModel Build(string? period, string? date)
    {
        var allOrders = orders.All;
        var now = DateTime.Now;

        DateTime rangeStart;
        DateTime rangeEnd;
        string periodLabel;
        string granularity;
        if (DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            rangeStart = day.Date;
            rangeEnd = day.Date.AddDays(1);
            periodLabel = day.ToString("dd MMMM yyyy");
            granularity = "hourly";
        }
        else
        {
            switch (period)
            {
                case "today":
                    rangeStart = now.Date;
                    rangeEnd = now.Date.AddDays(1);
                    periodLabel = "Сегодня";
                    granularity = "hourly";
                    break;
                case "week":
                    rangeStart = now.Date.AddDays(-6);
                    rangeEnd = now.Date.AddDays(1);
                    periodLabel = "7 дней";
                    granularity = "daily";
                    break;
                case "month":
                    rangeStart = now.Date.AddDays(-29);
                    rangeEnd = now.Date.AddDays(1);
                    periodLabel = "30 дней";
                    granularity = "daily";
                    break;
                default:
                    rangeStart = DateTime.MinValue;
                    rangeEnd = DateTime.MaxValue;
                    periodLabel = "Всё время";
                    granularity = "monthly";
                    break;
            }
        }

        var periodOrders = allOrders.Where(x => x.CreatedAt >= rangeStart && x.CreatedAt < rangeEnd).ToList();
        var paidOrders = RevenueOrders(periodOrders).ToList();

        var chart = new List<MonthlySalesPoint>();
        if (granularity == "hourly")
        {
            for (var hour = 0; hour < 24; hour++)
            {
                var hourOrders = periodOrders.Where(x => x.CreatedAt.Hour == hour).ToList();
                chart.Add(new MonthlySalesPoint($"{hour:D2}:00", hourOrders.Count, RevenueOrders(hourOrders).Sum(x => x.Total)));
            }
        }
        else if (granularity == "daily")
        {
            for (var offset = 0; offset < (rangeEnd.Date - rangeStart.Date).Days; offset++)
            {
                var dayDate = rangeStart.Date.AddDays(offset);
                var dayOrders = periodOrders.Where(x => x.CreatedAt.Date == dayDate).ToList();
                chart.Add(new MonthlySalesPoint(dayDate.ToString("dd.MM"), dayOrders.Count, RevenueOrders(dayOrders).Sum(x => x.Total)));
            }
        }
        else
        {
            var months = Enumerable.Range(0, 3).Select(monthOffset => new DateTime(now.Year, now.Month, 1).AddMonths(monthOffset - 2)).Select(month =>
            {
                var monthOrders = allOrders.Where(x => x.CreatedAt.Year == month.Year && x.CreatedAt.Month == month.Month).ToList();
                var label = CultureInfo.GetCultureInfo("ru-RU").DateTimeFormat.GetAbbreviatedMonthName(month.Month).TrimEnd('.');
                return new MonthlySalesPoint(char.ToUpper(label[0]) + label[1..], monthOrders.Count, RevenueOrders(monthOrders).Sum(x => x.Total));
            }).ToList();
            chart.AddRange(months);
        }

        decimal? growth = null;
        if (rangeStart > DateTime.MinValue)
        {
            var previousStart = rangeStart - (rangeEnd - rangeStart);
            var previousRevenue = RevenueOrders(allOrders.Where(x => x.CreatedAt >= previousStart && x.CreatedAt < rangeStart)).Sum(x => x.Total);
            var currentRevenue = paidOrders.Sum(x => x.Total);
            if (previousRevenue > 0)
                growth = Math.Round((currentRevenue - previousRevenue) / previousRevenue * 100);
        }

        decimal totalExpenses = 0;
        decimal totalRevenue = paidOrders.Sum(x => x.Total);

        foreach (var order in paidOrders)
        {
            foreach (var item in order.Items)
            {
                var product = catalog.Find(item.ProductId);
                if (product != null)
                {
                    decimal purchaseCost = product.Price * 0.4m;
                    totalExpenses += purchaseCost * item.Quantity;
                }
            }
        }
        totalExpenses += totalRevenue * 0.15m;
        decimal netProfit = totalRevenue - totalExpenses;

        var categoryById = catalog.All.ToDictionary(x => x.Id, x => x.Category);
        var categorySales = paidOrders.SelectMany(x => x.Items)
            .GroupBy(item => categoryById.TryGetValue(item.ProductId, out var category) ? category : "Другое")
            .Select(group => new CategoryShare(group.Key, group.Count(), group.Sum(x => x.Price * x.Quantity)))
            .OrderByDescending(x => x.Revenue)
            .ToList();

        return new AdminDashboardViewModel
        {
            Revenue = totalRevenue,
            Expenses = totalExpenses,
            Profit = netProfit,
            Orders = periodOrders.Count,
            Customers = periodOrders.Select(x => x.Email).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            Average = paidOrders.Count == 0 ? 0 : paidOrders.Average(x => x.Total),
            Chart = chart,
            ChartGranularity = granularity,
            PeriodLabel = periodLabel,
            Period = date is not null ? "day" : (period ?? "all"),
            Date = date,
            Growth = growth,
            CategorySales = categorySales,
            RecentOrders = periodOrders.OrderByDescending(x => x.CreatedAt).Take(5).ToList(),
        };
    }

    private static IEnumerable<Order> RevenueOrders(IEnumerable<Order> source) => source.Where(x => x.Status != "Отменён" && x.IsPaid);
}
