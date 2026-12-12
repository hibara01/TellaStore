using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;
using TellaStore.Settings;

namespace TellaStore.Services;

// F-058: Extracted from OrderService — handles cancellation and status updates
public class OrderCancellationService : IOrderCancellationService
{
    private readonly ApplicationDbContext _context;
    private readonly INotificationService _notificationService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly Settings.AppSettings _settings;
    private readonly IDashboardCacheService _dashboardCacheService;

    public OrderCancellationService(
        ApplicationDbContext context,
        INotificationService notificationService,
        UserManager<ApplicationUser> userManager,
        IOptions<Settings.AppSettings> settings,
        IDashboardCacheService dashboardCacheService)
    {
        _context = context;
        _notificationService = notificationService;
        _userManager = userManager;
        _settings = settings.Value;
        _dashboardCacheService = dashboardCacheService;
    }

    public async Task UpdateOrderStatusAsync(int orderId, OrderStatus newStatus, string? notes, string adminId)
    {
        string userId;
        string? deliveryCode = null;

        // P1 FIX: كل التعديلات (الحالة + المخزون + العداد + الكوبون + الـHistory)
        // داخل معاملة واحدة؛ الـnotifications بعد الـCommit حتى لا يُنفَّذ Rollback
        // على معاملة مكتملة عند فشل إرسال إشعار.
        await using (var transaction = await _context.Database.BeginTransactionAsync())
        {
            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.Id == orderId)
                ?? throw new InvalidOperationException("الطلب غير موجود");

            // ── حراسات الدفع بالبطاقة ──────────────────────────────────────────
            // لا يتحول طلب كارت إلى Confirmed/Processing/Shipped قبل الدفع،
            // ولا يُلغى طلب مدفوع (يتطلب استردادًا يدويًا خارج النظام).
            if (order.PaymentMethod == PaymentMethod.Card)
            {
                if (!order.IsPaid &&
                    newStatus is OrderStatus.Confirmed or OrderStatus.Processing
                        or OrderStatus.Shipped or OrderStatus.Delivered)
                {
                    throw new InvalidOperationException(
                        "لا يمكن تأكيد أو تجهيز أو شحن أو تسليم طلب بالبطاقة قبل تأكيد الدفع.");
                }

                if (order.IsPaid && newStatus == OrderStatus.Cancelled)
                {
                    throw new InvalidOperationException(
                        "لا يمكن إلغاء طلب مدفوع بالبطاقة — يجب استرداد المبلغ أولاً.");
                }
            }

            var oldStatus = order.Status;
            userId = order.UserId;
            order.Status = newStatus;

            if (newStatus == OrderStatus.Shipped)
            {
                order.DeliveryCode = oldStatus == OrderStatus.FailedDelivery
                    ? DeliveryCodeGenerator.Generate(_settings.DeliveryCodeLength)
                    : DeliveryCodeGenerator.GenerateFor(order, _settings);
                deliveryCode = order.DeliveryCode;
            }

            _context.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = orderId,
                OldStatus = oldStatus,
                NewStatus = newStatus,
                Notes = notes,
                ChangedByUserId = adminId
            });

            if (newStatus == OrderStatus.Cancelled &&
                oldStatus != OrderStatus.Delivered &&
                oldStatus != OrderStatus.Cancelled)
            {
                var orderWithItems = await _context.Orders
                    .Include(o => o.Items)
                    .FirstOrDefaultAsync(o => o.Id == orderId);

                if (orderWithItems != null)
                {
                    // D1/4.4 — إعادة المخزون عبر ExecuteUpdateAsync بدل الـ Raw SQL
                    foreach (var item in orderWithItems.Items)
                    {
                        await _context.ProductVariants
                            .Where(v => v.Id == item.VariantId)
                            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, v => v.Stock + item.Quantity));
                    }
                }

                // P1 FIX: إرجاع استهلاك الكوبون عند إلغاء الطلب (كان UsageCount يبقى
                // متضخمًا فيصل العميل للحد الأقصى دون أي طلبات فعلية).
                await AdjustCouponUsageAsync(order.CouponCode, -1);
            }
            else if (oldStatus == OrderStatus.Cancelled &&
                     newStatus != OrderStatus.Cancelled &&
                     newStatus != OrderStatus.FailedDelivery)
            {
                var orderWithItems = await _context.Orders
                    .Include(o => o.Items)
                    .FirstOrDefaultAsync(o => o.Id == orderId);

                if (orderWithItems != null)
                {
                    foreach (var item in orderWithItems.Items)
                    {
                        // D1/4.4 — خصم المخزون مرة أخرى عبر ExecuteUpdateAsync
                        var affected = await _context.ProductVariants
                            .Where(v => v.Id == item.VariantId && v.Stock >= item.Quantity)
                            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, v => v.Stock - item.Quantity));

                        if (affected == 0)
                            throw new InvalidOperationException(
                                $"لا يمكن استعادة الطلب. الكمية المطلوبة من {item.ProductName} ({item.Color} - {item.Size}) غير متوفرة في المخزن.");
                    }
                }

                // عكس عملية الإلغاء: إعادة استهلاك الكوبون الذي أُرجع سابقًا
                await AdjustCouponUsageAsync(order.CouponCode, +1);
            }

            // P1 FIX: صيانة CachedSalesCount عند التسليم أو التراجع عنه (كان لا يُحدَّث في أي مكان)
            if (newStatus == OrderStatus.Delivered && oldStatus != OrderStatus.Delivered)
                await AdjustCachedSalesCountAsync(orderId, +1);
            else if (oldStatus == OrderStatus.Delivered && newStatus != OrderStatus.Delivered)
                await AdjustCachedSalesCountAsync(orderId, -1);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        // P2 FIX: إبطال كاش الداشبورد بعد نجاح الـ Commit (كان InvalidateDashboardCacheAsync بلا مستدعٍ)
        await _dashboardCacheService.InvalidateDashboardCacheAsync();

        var (title, message) = newStatus switch
        {
            OrderStatus.Confirmed  => ("تم تأكيد طلبك", $"تم تأكيد طلبك #{orderId}"),
            OrderStatus.Processing => ("جاري تجهيز طلبك", $"طلبك #{orderId} قيد التجهيز الآن"),
            OrderStatus.Shipped    => ("طلبك في الطريق", $"طلبك #{orderId} في الطريق. كود الاستلام: {deliveryCode}"),
            OrderStatus.Delivered  => ("تم تسليم طلبك", $"تم تسليم طلبك #{orderId} بنجاح"),
            OrderStatus.Cancelled  => ("تم إلغاء طلبك من قبل الإدارة", $"تم إلغاء طلبك #{orderId} من قبل الإدارة. إذا دفعت مبلغاً، سيتم استرداده."),
            OrderStatus.FailedDelivery => ("فشل توصيل طلبك", $"لم يتمكن المندوب من توصيل طلبك #{orderId}، سيتواصل معك المتجر قريباً"),
            _ => ("تحديث الطلب", $"تم تحديث حالة طلبك #{orderId}")
        };

        var notifType = newStatus switch
        {
            OrderStatus.Confirmed  => NotificationType.OrderConfirmed,
            OrderStatus.Processing => NotificationType.OrderProcessing,
            OrderStatus.Shipped    => NotificationType.OrderShipped,
            OrderStatus.Delivered  => NotificationType.OrderDelivered,
            OrderStatus.Cancelled  => NotificationType.OrderCancelled,
            _ => NotificationType.OrderConfirmed
        };

        await _notificationService.CreateNotificationAsync(
            userId, title, message, notifType, $"/orders/{orderId}");
    }

    /// <summary>
    /// P1 FIX: يعدّل Discount.UsageCount بكود الكوبون (delta = +1 استهلاك، -1 إرجاع).
    /// لا ينزل أبدًا تحت الصفر.
    /// </summary>
    private async Task AdjustCouponUsageAsync(string? couponCode, int delta)
    {
        if (string.IsNullOrWhiteSpace(couponCode)) return;

        var normalized = couponCode.Trim().ToUpperInvariant();

        if (delta > 0)
        {
            await _context.Discounts
                .Where(d => d.Code != null && d.Code == normalized)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.UsageCount, d => d.UsageCount + 1));
        }
        else
        {
            await _context.Discounts
                .Where(d => d.Code != null && d.Code == normalized)
                .ExecuteUpdateAsync(s => s.SetProperty(
                    d => d.UsageCount,
                    d => d.UsageCount > 0 ? d.UsageCount - 1 : 0));
        }
    }

    public async Task CancelOrderAsync(int orderId, string userId)
    {
        // F-003/F-004: Atomic status check + Transaction to prevent double stock return
        await using (var transaction = await _context.Database.BeginTransactionAsync())
        {
            // P1 FIX: نلتقط الحالة القديمة قبل التحديث الذري حتى يسجل الـ History الحالة الصحيحة
            var orderInfo = await _context.Orders
                .Where(o => o.Id == orderId && o.UserId == userId)
                .Select(o => new { o.Status, o.PaymentMethod, o.IsPaid })
                .FirstOrDefaultAsync();

            if (orderInfo == null)
                throw new InvalidOperationException("الطلب غير موجود");

            var oldStatus = orderInfo.Status;

            // لا يمكن للعميل إلغاء طلب كارت مدفوع — يتطلب استردادًا من الإدارة.
            if (orderInfo.PaymentMethod == PaymentMethod.Card && orderInfo.IsPaid)
                throw new InvalidOperationException(
                    "لا يمكن إلغاء طلب مدفوع بالبطاقة — يرجى التواصل مع الدعم لاسترداد المبلغ.");

            if (oldStatus != OrderStatus.Pending && oldStatus != OrderStatus.Confirmed)
                throw new InvalidOperationException("لا يمكن إلغاء هذا الطلب — قد يكون تم إلغاؤه بالفعل أو بدأ التجهيز");

            var affected = await _context.Orders
                .Where(o => o.Id == orderId && o.UserId == userId
                    && (o.Status == OrderStatus.Pending || o.Status == OrderStatus.Confirmed)
                    && !(o.PaymentMethod == PaymentMethod.Card && o.IsPaid))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));

            if (affected == 0)
                throw new InvalidOperationException("لا يمكن إلغاء هذا الطلب — قد يكون تم إلغاؤه بالفعل أو بدأ التجهيز");

            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null)
                throw new InvalidOperationException("الطلب غير موجود");

            foreach (var item in order.Items)
            {
                await _context.ProductVariants
                    .Where(v => v.Id == item.VariantId)
                    .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, v => v.Stock + item.Quantity));
            }

            // P1 FIX: إرجاع استهلاك الكوبون (نفس معاملة إرجاع المخزون)
            await AdjustCouponUsageAsync(order.CouponCode, -1);

            _context.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = orderId,
                OldStatus = oldStatus,
                NewStatus = OrderStatus.Cancelled,
                Notes = "تم الإلغاء من قبل العميل",
                ChangedByUserId = userId
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        // P2 FIX: إبطال كاش الداشبورد بعد نجاح الـ Commit
        await _dashboardCacheService.InvalidateDashboardCacheAsync();

        // P1 FIX: الإشعارات بعد الـCommit — فشل إرسال إشعار لا يُشغّل Rollback
        // على معاملة مكتملة (كان يرمي "transaction completed" ويطمس الخطأ الأصلي).

        await _notificationService.CreateNotificationAsync(
            userId, "تم إلغاء طلبك",
            $"تم إلغاء طلبك #{orderId} بنجاح",
            NotificationType.OrderCancelled,
            $"/orders/{orderId}");

        var admins = await _userManager.GetUsersInRoleAsync("Admin");
        foreach (var admin in admins)
        {
            await _notificationService.CreateNotificationAsync(
                admin.Id,
                "إلغاء طلب من العميل",
                $"قام العميل بإلغاء الطلب #{orderId} وتم إرجاع المخزون تلقائياً",
                NotificationType.OrderCancelled,
                $"/admin/adminorders/details/{orderId}");
        }
    }

    /// <summary>
    /// P1 FIX: يعدّل CachedSalesCount لكل منتج داخل الطلب.
    /// direction = +1 عند التسليم، -1 عند التراجع عن التسليم.
    /// </summary>
    private async Task AdjustCachedSalesCountAsync(int orderId, int direction)
    {
        var perProduct = await _context.OrderItems
            .Where(oi => oi.OrderId == orderId)
            .GroupBy(oi => oi.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .ToListAsync();

        foreach (var entry in perProduct)
        {
            var productId = entry.ProductId;
            var qty = entry.Quantity;

            await _context.Products
                .Where(p => p.Id == productId)
                .ExecuteUpdateAsync(s => s.SetProperty(
                    p => p.CachedSalesCount,
                    p => direction > 0
                        ? p.CachedSalesCount + qty
                        : Math.Max(0, p.CachedSalesCount - qty)));
        }
    }
}
