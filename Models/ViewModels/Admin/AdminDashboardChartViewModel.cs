namespace TellaStore.Models.ViewModels.Admin;

public class AdminDashboardChartViewModel
{
    public List<ChartDataPoint> RevenueData { get; set; } = new();
    public List<ChartDataPoint> OrderData { get; set; } = new();
    public List<TopProductData> TopProducts { get; set; } = new();
}

public class ChartDataPoint
{
    public string Label { get; set; } = string.Empty;
    public decimal Value { get; set; }
}

public class TopProductData
{
    public string Name { get; set; } = string.Empty;
    public int TotalSold { get; set; }
    public decimal Revenue { get; set; }
}
