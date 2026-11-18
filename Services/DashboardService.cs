using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Helpers;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

// F-066: Extracted from OrderService to separate dashboard concerns
public class DashboardService : IDashboardService
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    // P2 FIX: الإحصائيات بالسوق المصري — كل حدود "اليوم/الشهر" تُحسب بتوقيت القاهرة
    // ثم تُحوّل إلى UTC لمطابقة تخزين CreatedAt، بدل استخدام UTC مباشرة.
    private static readonly TimeZoneInfo CairoTimeZone = CairoTime.Zone;

    public DashboardService(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<DashboardViewModel> GetDashboardDataAsync()
    {
        // ── حدود اليوم/الشهر بتوقيت القاهرة ← UTC ────────────────────────────────
        var nowCairo = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, CairoTimeZone);
        var todayLocal = nowCairo.Date;
        var monthStartLocal = new DateTime(todayLocal.Year, todayLocal.Month, 1);
        var lastMonthStartLocal = monthStartLocal.AddMonths(-1);

        var todayStartUtc = TimeZoneInfo.ConvertTimeToUtc(todayLocal, CairoTimeZone);
        var tomorrowStartUtc = TimeZoneInfo.ConvertTimeToUtc(todayLocal.AddDays(1), CairoTimeZone);
        var monthStartUtc = TimeZoneInfo.ConvertTimeToUtc(monthStartLocal, CairoTimeZone);
        var lastMonthStartUtc = TimeZoneInfo.ConvertTimeToUtc(lastMonthStartLocal, CairoTimeZone);
        var lastMonthEndUtc = monthStartUtc.AddTicks(-1);

        var todaySales = await _context.Orders
            .Where(o => o.CreatedAt >= todayStartUtc && o.CreatedAt < tomorrowStartUtc && o.Status != OrderStatus.Cancelled)
            .SumAsync(o => (decimal?)o.Total);

        var monthSales = await _context.Orders
            .Where(o => o.CreatedAt >= monthStartUtc && o.Status != OrderStatus.Cancelled)
            .SumAsync(o => (decimal?)o.Total);

        var lastMonthSales = await _context.Orders
            .Where(o => o.CreatedAt >= lastMonthStartUtc && o.CreatedAt <= lastMonthEndUtc && o.Status != OrderStatus.Cancelled)
            .SumAsync(o => (decimal?)o.Total);

        // F-031: Merged Count queries
        var statusCounts = await _context.Orders
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();
        var totalOrdersCount = statusCounts.Sum(s => s.Count);
        var monthOrdersCount = await _context.Orders
            .CountAsync(o => o.CreatedAt >= monthStartUtc && o.Status != OrderStatus.Cancelled);
        var pendingOrders = statusCounts.FirstOrDefault(s => s.Status == OrderStatus.Pending)?.Count ?? 0;
        var shippedOrders = statusCounts.FirstOrDefault(s => s.Status == OrderStatus.Shipped)?.Count ?? 0;
        var totalDelivered = statusCounts.FirstOrDefault(s => s.Status == OrderStatus.Delivered)?.Count ?? 0;
        var totalCancelled = statusCounts.FirstOrDefault(s => s.Status == OrderStatus.Cancelled)?.Count ?? 0;
        var totalActiveProducts = await _context.Products.CountAsync(p => p.IsActive && !p.IsDeleted);

        var recentOrders = await _context.Orders
            .Include(o => o.User)
            .Include(o => o.Items)
            .AsSplitQuery()
            .OrderByDescending(o => o.CreatedAt)
            .Take(10)
            .ToListAsync();

        var topProducts = await _context.OrderItems
            .Where(oi => oi.Order.Status != OrderStatus.Cancelled)
            .GroupBy(oi => new { oi.ProductId, oi.ProductName })
            .Select(g => new TopProductViewModel
            {
                ProductId = g.Key.ProductId,
                ProductName = g.Key.ProductName,
                TotalSold = g.Sum(oi => oi.Quantity)
            })
            .OrderByDescending(x => x.TotalSold)
            .Take(5)
            .ToListAsync();

        // ── P2 FIX: الرسم البياني — آخر 7 أيام بتوقيت القاهرة (كان 8 أيام UTC) ──
        // نجمع في الذاكرة حسب تاريخ القاهرة مع تعبئة الأيام الفارغة بأصفار.
        var chartWindowStartLocal = todayLocal.AddDays(-6); // 7 أيام شاملة اليوم
        var chartWindowStartUtc = TimeZoneInfo.ConvertTimeToUtc(chartWindowStartLocal, CairoTimeZone);

        var chartRaw = await _context.Orders
            .Where(o => o.CreatedAt >= chartWindowStartUtc)
            .Select(o => new { o.CreatedAt, o.Total, o.Status })
            .ToListAsync();

        var chartByDay = chartRaw
            .GroupBy(o => o.CreatedAt.ToCairo().Date)
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    Revenue = g.Where(o => o.Status != OrderStatus.Cancelled).Sum(o => o.Total),
                    OrderCount = g.Count(o => o.Status != OrderStatus.Cancelled)
                });

        var chartRevenue = new List<ChartDataPoint>();
        var chartOrders = new List<ChartDataPoint>();
        for (var i = 0; i < 7; i++)
        {
            var day = chartWindowStartLocal.AddDays(i);
            chartByDay.TryGetValue(day, out var agg);
            var label = day.ToString("dd/MM");
            chartRevenue.Add(new ChartDataPoint { Label = label, Value = agg?.Revenue ?? 0 });
            chartOrders.Add(new ChartDataPoint { Label = label, Value = agg?.OrderCount ?? 0 });
        }

        var chartTopProducts = await _context.OrderItems
            .Where(oi => oi.Order.Status != OrderStatus.Cancelled)
            .GroupBy(oi => oi.ProductName)
            .Select(g => new TopProductData
            {
                Name = g.Key,
                TotalSold = g.Sum(oi => oi.Quantity),
                Revenue = g.Sum(oi => oi.Quantity * oi.UnitPrice)
            })
            .OrderByDescending(x => x.TotalSold)
            .Take(5)
            .ToListAsync();

        // F-074: Use projection for low stock
        var lowStockProductIds = await _context.Products
            .Where(p => p.IsActive && !p.IsDeleted && p.Variants.Any(v => !v.IsDeleted && v.IsActive && v.Stock <= 5))
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .Take(10)
            .ToListAsync();

        var lowStock = await _context.Products
            .Include(p => p.Variants.Where(v => !v.IsDeleted && v.IsActive && v.Stock <= 5))
            .Where(p => lowStockProductIds.Contains(p.Id))
            .ToListAsync();

        var totalCustomers = await _userManager.GetUsersInRoleAsync("Customer");

        // P2 FIX: DiscountAmount يشمل بقيمة الـCoupon أصلًا (DiscountAmount = auto + coupon)
        // فجمع CouponDiscountAmount معه كان يضاعف العدد مرتين.
        var totalDiscounts = await _context.Orders
            .Where(o => o.CreatedAt >= monthStartUtc && o.Status != OrderStatus.Cancelled)
            .SumAsync(o => (decimal?)o.DiscountAmount);

        // P1 FIX: Order.Total صافٍ بالفعل (SubTotal − Discount + Shipping + Tax)،
        // فطرح الخصومات مرة ثانية كان يخفض الإيراد خطأً.
        var netRevenue = monthSales ?? 0;

        return new DashboardViewModel
        {
            TodaySales = todaySales ?? 0,
            MonthSales = monthSales ?? 0,
            LastMonthSales = lastMonthSales ?? 0,
            TotalDiscounts = totalDiscounts ?? 0,
            NetRevenue = netRevenue,
            PendingOrders = pendingOrders,
            ShippedOrders = shippedOrders,
            TotalDeliveredOrders = totalDelivered,
            TotalCancelledOrders = totalCancelled,
            TotalOrdersCount = totalOrdersCount,
            MonthOrdersCount = monthOrdersCount,
            TotalActiveProducts = totalActiveProducts,
            RecentOrders = recentOrders,
            TopProducts = topProducts,
            LowStockProducts = lowStock,
            TotalCustomers = totalCustomers.Count,
            Charts = new AdminDashboardChartViewModel
            {
                RevenueData = chartRevenue,
                OrderData = chartOrders,
                TopProducts = chartTopProducts
            }
        };
    }
}
