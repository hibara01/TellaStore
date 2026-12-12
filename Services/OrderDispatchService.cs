using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;
using TellaStore.Settings;

namespace TellaStore.Services;

// F-058: Extracted from OrderService — handles dispatch preparation and delivery verification
public class OrderDispatchService : IOrderDispatchService
{
    private readonly ApplicationDbContext _context;
    private readonly IDeliveryService _deliveryService;
    private readonly IDispatchLockService _dispatchLockService;
    private readonly INotificationService _notificationService;
    private readonly IOrderCancellationService _cancellationService;
    private readonly Settings.AppSettings _settings;
    private readonly IDashboardCacheService _dashboardCacheService;

    public OrderDispatchService(
        ApplicationDbContext context,
        IDeliveryService deliveryService,
        IDispatchLockService dispatchLockService,
        INotificationService notificationService,
        IOrderCancellationService cancellationService,
        IOptions<Settings.AppSettings> settings,
        IDashboardCacheService dashboardCacheService)
    {
        _context = context;
        _deliveryService = deliveryService;
        _dispatchLockService = dispatchLockService;
        _notificationService = notificationService;
        _cancellationService = cancellationService;
        _settings = settings.Value;
        _dashboardCacheService = dashboardCacheService;
    }

    public async Task PrepareOrderForDispatchAsync(int orderId, string deliveryUserId, string? notes, string adminId)
    {
        await using var dispatchLock = await _dispatchLockService.AcquireAsync();

        var order = await _context.Orders
            .Include(o => o.DeliveryAssignment)
            .FirstOrDefaultAsync(o => o.Id == orderId)
            ?? throw new InvalidOperationException("الطلب غير موجود");

        if (order.Status == OrderStatus.Cancelled ||
            order.Status == OrderStatus.Delivered)
            throw new InvalidOperationException("لا يمكن تجهيز هذا الطلب للتوصيل في حالته الحالية");

        if (order.Status == OrderStatus.Pending)
            throw new InvalidOperationException("يجب تأكيد الطلب أولاً قبل تعيين المندوب");

        // طلب الكارت لا يدخل مرحلة التجهيز/الشحن قبل تأكيد الدفع.
        if (order.PaymentMethod == PaymentMethod.Card && !order.IsPaid)
            throw new InvalidOperationException("لا يمكن تجهيز أو شحن طلب بالبطاقة قبل تأكيد الدفع.");

        var isRetry = order.Status == OrderStatus.FailedDelivery;

        if (string.IsNullOrWhiteSpace(deliveryUserId))
        {
            var candidates = await _deliveryService.GetDispatchCandidatesAsync();
            deliveryUserId = candidates.FirstOrDefault(c => c.IsEligible)?.User.Id
                ?? throw new InvalidOperationException("لا يوجد مندوب متاح الآن. أعد المحاولة بعد توفير مندوب أو اختر مندوبًا يدويًا.");
        }

        await ValidateDeliveryUserAsync(deliveryUserId);

        if (order.Status == OrderStatus.Confirmed)
        {
            await _cancellationService.UpdateOrderStatusAsync(
                orderId, OrderStatus.Processing,
                "تم الانتقال تلقائياً إلى التجهيز قبل التوصيل",
                adminId);
        }

        if (order.Status == OrderStatus.Processing ||
            order.Status == OrderStatus.Shipped ||
            order.Status == OrderStatus.FailedDelivery)
        {
            await _deliveryService.AssignOrderAsync(orderId, deliveryUserId, adminId);

            if (order.Status != OrderStatus.Shipped)
            {
                await _cancellationService.UpdateOrderStatusAsync(
                    orderId, OrderStatus.Shipped,
                    notes ?? (isRetry
                        ? "تمت إعادة محاولة التوصيل وتعيين مندوب جديد"
                        : "تم تعيين مندوب وإرسال الطلب للتوصيل"),
                    adminId);
            }
        }
    }

    public async Task<(int successCount, List<string> failedOrderIds)> BulkPrepareOrdersForDispatchAsync(List<int> orderIds, string? deliveryUserId, string? notes, string adminId, bool autoDistribute = false)
    {
        await using var dispatchLock = await _dispatchLockService.AcquireAsync();

        if (!autoDistribute)
            await ValidateDeliveryUserAsync(deliveryUserId!);

        var candidates = autoDistribute
            ? await _deliveryService.GetDispatchCandidatesAsync()
            : new List<DeliveryDispatchCandidateViewModel>();

        var successCount = 0;
        var failedOrderIds = new List<string>();
        var dispatchedOrders = new List<(int OrderId, string DeliveryUserId)>();

        // Fetch all orders in a single query
        var orders = await _context.Orders
            .Include(o => o.DeliveryAssignment)
            .Where(o => orderIds.Contains(o.Id))
            .ToListAsync();

        foreach (var order in orders)
        {
            try
            {
                if (order.Status == OrderStatus.Cancelled ||
                    order.Status == OrderStatus.Delivered)
                {
                    failedOrderIds.Add($"#{order.Id}");
                    continue;
                }

                if (order.Status == OrderStatus.Pending)
                {
                    failedOrderIds.Add($"#{order.Id}");
                    continue;
                }

                // الدفع بالبطاقة يجب أن يكتمل قبل التجهيز/الشحن.
                if (order.PaymentMethod == PaymentMethod.Card && !order.IsPaid)
                {
                    failedOrderIds.Add($"#{order.Id}");
                    continue;
                }

                var isRetry = order.Status == OrderStatus.FailedDelivery;

                string? assignedDeliveryUserId;
                if (autoDistribute)
                {
                    if (order.DeliveryAssignment != null && !isRetry)
                    {
                        assignedDeliveryUserId = order.DeliveryAssignment.DeliveryUserId;
                    }
                    else
                    {
                        var eligibleCandidates = candidates.Where(c => c.IsEligible).ToList();
                        var failedDeliveryUserId = isRetry
                            ? order.DeliveryAssignment?.DeliveryUserId
                            : null;

                        var candidate = eligibleCandidates
                            .Where(c => failedDeliveryUserId == null || c.User.Id != failedDeliveryUserId)
                            .OrderBy(c => c.ActiveOrderCount)
                            .ThenBy(c => c.LastAssignedAt ?? DateTime.MinValue)
                            .ThenBy(c => c.User.FullName)
                            .FirstOrDefault()
                            ?? eligibleCandidates
                                .OrderBy(c => c.ActiveOrderCount)
                                .ThenBy(c => c.LastAssignedAt ?? DateTime.MinValue)
                                .ThenBy(c => c.User.FullName)
                                .FirstOrDefault();

                        if (candidate == null)
                        {
                            failedOrderIds.Add($"#{order.Id}");
                            continue;
                        }

                        assignedDeliveryUserId = candidate.User.Id;
                        candidate.ActiveOrderCount++;
                        candidate.LastAssignedAt = DateTime.UtcNow;
                    }
                }
                else
                {
                    assignedDeliveryUserId = deliveryUserId;
                }

                if (string.IsNullOrWhiteSpace(assignedDeliveryUserId))
                {
                    failedOrderIds.Add($"#{order.Id}");
                    continue;
                }

                if (order.Status == OrderStatus.Confirmed)
                {
                    order.Status = OrderStatus.Processing;
                    order.StatusHistory.Add(new OrderStatusHistory
                    {
                        OldStatus = OrderStatus.Confirmed,
                        NewStatus = OrderStatus.Processing,
                        Notes = "تم الانتقال تلقائياً إلى التجهيز قبل التوصيل",
                        ChangedByUserId = adminId
                    });
                }

                if (order.Status == OrderStatus.Processing ||
                    order.Status == OrderStatus.Shipped ||
                    order.Status == OrderStatus.FailedDelivery)
                {
                    // Create or update delivery assignment
                    if (order.DeliveryAssignment == null)
                    {
                        order.DeliveryAssignment = new DeliveryAssignment
                        {
                            DeliveryUserId = assignedDeliveryUserId,
                            AssignedAt = DateTime.UtcNow,
                            Status = DeliveryAssignmentStatus.Assigned
                        };
                    }
                    else
                    {
                        // P1 FIX: إعادة تعيين كل حقول المحاولة السابقة عند إعادة الإسناد —
                        // كانت تبقى حالة Delivered/Failed وقفل المحاولات وسبب الفشل.
                        order.DeliveryAssignment.DeliveryUserId = assignedDeliveryUserId;
                        order.DeliveryAssignment.AssignedAt = DateTime.UtcNow;
                        order.DeliveryAssignment.Status = DeliveryAssignmentStatus.Assigned;
                        order.DeliveryAssignment.DeliveredAt = null;
                        order.DeliveryAssignment.FailureReason = null;
                        order.DeliveryAssignment.Notes = null;
                        order.DeliveryAssignment.ProofImageUrl = null;
                        order.DeliveryAssignment.FailedAttempts = 0;
                        order.DeliveryAssignment.LockedUntil = null;
                    }

                    if (order.Status != OrderStatus.Shipped)
                    {
                        var preShipStatus = order.Status; // F-007: Capture OldStatus BEFORE changing
                        order.Status = OrderStatus.Shipped;
                        // P1 FIX: المسار الجماعي كان يشحن الطلبات بلا DeliveryCode
                        // فيستحيل على المندوب تأكيد التسليم — يولّد الآن بنفس المولّد الموحّد.
                        order.DeliveryCode = isRetry
                            ? DeliveryCodeGenerator.Generate(_settings.DeliveryCodeLength)
                            : DeliveryCodeGenerator.GenerateFor(order, _settings);
                        order.StatusHistory.Add(new OrderStatusHistory
                        {
                            OldStatus = preShipStatus,
                            NewStatus = OrderStatus.Shipped,
                            Notes = notes ?? (isRetry
                                ? "تمت إعادة محاولة التوصيل وتعيين مندوب جديد"
                                : "تم تعيين مندوب وإرسال الطلب للتوصيل"),
                            ChangedByUserId = adminId
                        });
                    }
                }

                successCount++;
                dispatchedOrders.Add((order.Id, assignedDeliveryUserId));
            }
            catch
            {
                failedOrderIds.Add($"#{order.Id}");
            }
        }

        // Single SaveChanges for all orders
        await _context.SaveChangesAsync();

        // P2 FIX: المسار الجماعي ينتقل للشحن بدون UpdateOrderStatusAsync — أبطل الكاش هنا
        if (successCount > 0)
            await _dashboardCacheService.InvalidateDashboardCacheAsync();

        // P1 FIX: إخطار المندوب بالطلبات المُرسَلة (كان Bulk يجمع الطلبات دون أي إشعار له)
        foreach (var dispatched in dispatchedOrders)
        {
            await _notificationService.CreateNotificationAsync(
                dispatched.DeliveryUserId,
                "📦 طلب تسليم جديد",
                $"تم تعيينك لتسليم الطلب #{dispatched.OrderId}",
                NotificationType.OrderShipped,
                $"/delivery/orders/{dispatched.OrderId}");
        }

        return (successCount, failedOrderIds);
    }

    /// <summary>
    /// P1 FIX: التحقق أن المستخدم المحدد يملك دور "Delivery" قبل تعيين أي طلب له
    /// (كان ممكنًا تمرير أي userId لعملية الـ Bulk).
    /// </summary>
    private async Task ValidateDeliveryUserAsync(string deliveryUserId)
    {
        if (string.IsNullOrWhiteSpace(deliveryUserId))
            throw new InvalidOperationException("يجب اختيار مندوب توصيل");

        var deliveryUsers = await _deliveryService.GetDeliveryUsersAsync();
        if (!deliveryUsers.Any(u => u.Id == deliveryUserId))
            throw new InvalidOperationException("المستخدم المحدد ليس مندوب توصيل");
    }

    public async Task<bool> VerifyDeliveryCodeAsync(int orderId, string code, string deliveryUserId)
    {
        var order = await _context.Orders
            .Include(o => o.DeliveryAssignment)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order == null) return false;
        if (order.Status != OrderStatus.Shipped) return false;
        if (order.DeliveryAssignment == null) return false;
        if (order.DeliveryAssignment.DeliveryUserId != deliveryUserId) return false;

        code = (code ?? string.Empty).Trim();

        // Security: Check if the delivery assignment is locked due to too many failed attempts
        if (order.DeliveryAssignment.LockedUntil.HasValue && order.DeliveryAssignment.LockedUntil.Value > DateTime.UtcNow)
        {
            throw new InvalidOperationException(
                $"تم قفل هذا الطلب مؤقتاً بسبب محاولات فاشلة متكررة. تُمكنك المحاولة مرة أخرى بعد {order.DeliveryAssignment.LockedUntil.Value:HH:mm}");
        }

        if (order.DeliveryCode != code)
        {
            // P1 FIX: العدّاد والقفل يُحدَّثان في جملة SQL ذرية واحدة —
            // العدّ + القراءة + الحفظ السابق كان عرضة Lost Update تحت التزامن
            // فتُتجاوز حدود المحاولات الخمس بضغط زر متكرر.
            const int maxFailedAttempts = 5;
            var now = DateTime.UtcNow;

            await _context.DeliveryAssignments
                .Where(a => a.Id == order.DeliveryAssignment.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(a => a.FailedAttempts, a => a.FailedAttempts + 1)
                    .SetProperty(a => a.LockedUntil, a =>
                        a.FailedAttempts + 1 >= maxFailedAttempts
                            ? now.AddMinutes(15)
                            : a.LockedUntil));

            var updated = await _context.DeliveryAssignments
                .AsNoTracking()
                .Where(a => a.Id == order.DeliveryAssignment.Id)
                .Select(a => new { a.FailedAttempts, a.LockedUntil })
                .FirstAsync();

            if (updated.LockedUntil.HasValue && updated.LockedUntil.Value > now)
            {
                throw new InvalidOperationException(
                    "تم قفل هذا الطلب مؤقتاً بسبب محاولات فاشلة متكررة. تُمكنك المحاولة مرة أخرى بعد 15 دقيقة. تواصل مع الإدارة إذا واجهت مشكلة.");
            }

            return false;
        }

        order.IsCodeVerified = true;
        order.DeliveryAssignment.Status = DeliveryAssignmentStatus.Delivered;
        order.DeliveryAssignment.DeliveredAt = DateTime.UtcNow;
        order.DeliveryAssignment.FailedAttempts = 0; // Reset on success
        order.DeliveryAssignment.LockedUntil = null;

        // حفظ بيانات التعيين أولًا (الحالة نفسها تتحوّل عبر المسار الموحّد أدناه)
        await _context.SaveChangesAsync();

        // P1 FIX: التحويل لحالة Delivered يتم عبر UpdateOrderStatusAsync الموحّد
        // ليتكفل بالـ History + إشعار العميل + تحديث CachedSalesCount في مكان واحد.
        await _cancellationService.UpdateOrderStatusAsync(
            orderId, OrderStatus.Delivered,
            "تم التسليم وتأكيد الكود بنجاح",
            deliveryUserId);

        return true;
    }
}
