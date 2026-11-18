using TellaStore.Models.Entities;

namespace TellaStore.Models.ViewModels.Admin;

public class DashboardViewModel
{
    public decimal TodaySales { get; set; }
    public decimal MonthSales { get; set; }
    public decimal LastMonthSales { get; set; }
    public decimal TotalDiscounts { get; set; }
    public decimal NetRevenue { get; set; }
    public int PendingOrders { get; set; }
    public int ShippedOrders { get; set; }
    public int TotalDeliveredOrders { get; set; }
    public int TotalCancelledOrders { get; set; }
    public int TotalOrdersCount { get; set; }
    public int MonthOrdersCount { get; set; }
    public int TotalCustomers { get; set; }
    public int TotalActiveProducts { get; set; }
    public List<Order> RecentOrders { get; set; } = new();
    public List<TopProductViewModel> TopProducts { get; set; } = new();
    public List<Product> LowStockProducts { get; set; } = new();
    public AdminDashboardChartViewModel Charts { get; set; } = new();

    public int TotalOrders => TotalOrdersCount;
    public decimal AverageOrderValue => MonthOrdersCount > 0 ? MonthSales / MonthOrdersCount : 0;
    public decimal RevenueGrowth => LastMonthSales > 0 ? Math.Round((MonthSales - LastMonthSales) / LastMonthSales * 100, 1) : 0;
    public double CompletionRate => TotalOrders > 0 ? Math.Round((double)TotalDeliveredOrders / TotalOrders * 100, 1) : 0;
}

public class TopProductViewModel
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int TotalSold { get; set; }
}
