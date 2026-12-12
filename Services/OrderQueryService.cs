using Microsoft.EntityFrameworkCore;
using X.PagedList;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

// F-058: Extracted from OrderService — handles read-only order queries
public class OrderQueryService : IOrderQueryService
{
    private readonly ApplicationDbContext _context;

    public OrderQueryService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Order?> GetOrderByIdAsync(int id)
        => await _context.Orders
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .Include(o => o.Items).ThenInclude(i => i.Variant)
            .Include(o => o.User)
            .Include(o => o.StatusHistory).ThenInclude(h => h.ChangedByUser)
            .Include(o => o.DeliveryAssignment).ThenInclude(a => a!.DeliveryUser)
            .Include(o => o.PaymentTransactions)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id);

    // F-026: Added pagination support — P1 FIX: فلترة الحالة لدعم تبويبات MyOrders
    public async Task<IPagedList<Order>> GetUserOrdersAsync(string userId, int page = 1, int pageSize = 10,
        IReadOnlyCollection<OrderStatus>? statuses = null)
    {
        var query = _context.Orders
            .Where(o => o.UserId == userId)
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt)
            .AsNoTracking();

        if (statuses is { Count: > 0 })
            query = query.Where(o => statuses.Contains(o.Status));

        var totalCount = await query.CountAsync();
        var orders = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new StaticPagedList<Order>(orders, page, pageSize, totalCount);
    }

    // P1 FIX: إحصائيات التبويبات عبر استعلام تجميعي واحد بدل تحميل 1000 طلب في الذاكرة
    public async Task<Dictionary<OrderStatus, int>> GetUserOrderStatusCountsAsync(string userId)
        => await _context.Orders
            .Where(o => o.UserId == userId)
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count);

    public async Task<IPagedList<Order>> GetAllOrdersAsync(
        OrderStatus? status, string search, int page, int pageSize,
        DateTime? from = null, DateTime? to = null)
    {
        // F-073: Removed unnecessary Include(o => o.Items) — admin list doesn't need items
        var query = _context.Orders
            .Include(o => o.User)
            .Include(o => o.DeliveryAssignment).ThenInclude(a => a!.DeliveryUser)
            .AsNoTracking()
            .AsQueryable();

        if (status.HasValue)
            query = query.Where(o => o.Status == status);

        if (from.HasValue)
            query = query.Where(o => o.CreatedAt >= from.Value);

        if (to.HasValue)
            query = query.Where(o => o.CreatedAt <= to.Value.AddDays(1));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var trimmed = search.Trim();
            if (int.TryParse(trimmed, out var orderId))
            {
                query = query.Where(o => o.Id == orderId);
            }
            else
            {
                // FIX #14 — استخدام StartsWith عشان تستفيد من الـ Index
                // Contains على الاسم بيعمل Full Table Scan لكن ده مقبول للـ Search
                query = query.Where(o =>
                    o.User.FirstName.Contains(trimmed) ||
                    o.User.LastName.Contains(trimmed) ||
                    (o.CustomerPhone != null && o.CustomerPhone.StartsWith(trimmed)) ||
                    o.ShippingGovernorate.Contains(trimmed));
            }
        }

        var totalCount = await query.CountAsync();
        var orders = await query.OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new StaticPagedList<Order>(orders, page, pageSize, totalCount);
    }
}
