using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

public class DeliveryService : IDeliveryService
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly INotificationService _notificationService;
    private readonly IDashboardCacheService _dashboardCacheService;

    public DeliveryService(ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        INotificationService notificationService,
        IDashboardCacheService dashboardCacheService)
    {
        _context = context;
        _userManager = userManager;
        _notificationService = notificationService;
        _dashboardCacheService = dashboardCacheService;
    }

    public async Task<DeliveryAssignment> AssignOrderAsync(int orderId,
        string deliveryUserId, string adminId)
    {
        var order = await _context.Orders
            .Include(o => o.DeliveryAssignment)
            .FirstOrDefaultAsync(o => o.Id == orderId)
            ?? throw new InvalidOperationException("الطلب غير موجود");

        if (order.Status != OrderStatus.Processing &&
            order.Status != OrderStatus.Shipped &&
            order.Status != OrderStatus.FailedDelivery)
            throw new InvalidOperationException("يمكن تعيين المندوب في مرحلة التجهيز أو الشحن أو إعادة المحاولة فقط");

        DeliveryAssignment assignment;
        if (order.DeliveryAssignment != null)
        {
            assignment = order.DeliveryAssignment;
            assignment.DeliveryUserId = deliveryUserId;
            assignment.Status = DeliveryAssignmentStatus.Assigned;
            assignment.AssignedAt = DateTime.UtcNow;
            assignment.DeliveredAt = null;
            assignment.Notes = null;
            assignment.ProofImageUrl = null;
            assignment.FailureReason = null;
            // P2 FIX: إعادة تعيين حالة القفل/المحاولات عند إعادة الإسناد —
            // كانت تبقى من محاولة فاشلة سابقة فيظل المندوب الجديد مقفولًا.
            assignment.FailedAttempts = 0;
            assignment.LockedUntil = null;
        }
        else
        {
            assignment = new DeliveryAssignment
            {
                OrderId = orderId,
                DeliveryUserId = deliveryUserId,
                Status = DeliveryAssignmentStatus.Assigned
            };
            _context.DeliveryAssignments.Add(assignment);
        }
        await _context.SaveChangesAsync();

        var notifMessage = order.Status == OrderStatus.Shipped
            ? $"تم تعيينك لتسليم الطلب #{orderId} — جاهز للتسليم الآن"
            : $"تم تعيينك لتسليم الطلب #{orderId} — سيتم إخطارك عند الشحن";

        await _notificationService.CreateNotificationAsync(
            deliveryUserId,
            "📦 طلب تسليم جديد",
            notifMessage,
            NotificationType.OrderShipped,
            $"/delivery/orders/{orderId}");

        return assignment;
    }

    public async Task<bool> ReportFailedDeliveryAsync(int orderId,
        string deliveryUserId, string reason)
    {
        var assignment = await _context.DeliveryAssignments
            .FirstOrDefaultAsync(a => a.OrderId == orderId && a.DeliveryUserId == deliveryUserId);

        if (assignment == null) return false;

        var order = await _context.Orders
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order == null) return false;

        // P1 FIX: "فشل التسليم" نتيجة محاولة توصيل — لا يُسمح بها إلا لطلب
        // في حالة "تم الشحن". قبل الفحص كان مندوب لديه إسناد سابق (حتى لو
        // Delivered/Cancelled) قادرًا على قلب الحالة النهائية إلى FailedDelivery.
        if (order.Status != OrderStatus.Shipped)
            throw new InvalidOperationException(
                "لا يمكن تسجيل فشل التسليم إلا لطلب في حالة \"تم الشحن\".");

        assignment.Status = DeliveryAssignmentStatus.Failed;
        assignment.FailureReason = reason;

        var oldStatus = order.Status;
        order.Status = OrderStatus.FailedDelivery;
        _context.OrderStatusHistories.Add(new OrderStatusHistory
        {
            OrderId = orderId,
            OldStatus = oldStatus,
            NewStatus = OrderStatus.FailedDelivery,
            Notes = $"فشل التسليم — السبب: {reason}",
            ChangedByUserId = deliveryUserId
        });

        await _context.SaveChangesAsync();

        // P2 FIX: تغيّرت حالة الطلب إلى FailedDelivery — أبطل كاش الداشبورد
        await _dashboardCacheService.InvalidateDashboardCacheAsync();

        var admins = await _userManager.GetUsersInRoleAsync("Admin");
        foreach (var admin in admins)
            await _notificationService.CreateNotificationAsync(
                admin.Id,
                "⚠️ فشل التسليم",
                $"فشل تسليم الطلب #{orderId} — السبب: {reason}",
                NotificationType.NewOrder,
                $"/admin/adminorders/details/{orderId}");

        return true;
    }

    public async Task<List<Order>> GetAssignedOrdersAsync(string deliveryUserId)
        => await _context.DeliveryAssignments
            .Where(a => a.DeliveryUserId == deliveryUserId
                && a.Status != DeliveryAssignmentStatus.Delivered)
            .Include(a => a.Order).ThenInclude(o => o.Items)
            .Include(a => a.Order).ThenInclude(o => o.User)
            .Select(a => a.Order)
            .ToListAsync();

    public async Task<List<ApplicationUser>> GetDeliveryUsersAsync()
        => (await _userManager.GetUsersInRoleAsync("Delivery"))
            .Where(u => u.IsActive)
            .OrderBy(u => u.FirstName)
            .ThenBy(u => u.LastName)
            .ToList();

    public async Task<List<DeliveryDispatchCandidateViewModel>> GetDispatchCandidatesAsync()
    {
        var deliveryUsers = (await _userManager.GetUsersInRoleAsync("Delivery"))
            .Where(u => u.IsActive)
            .ToList();

        if (deliveryUsers.Count == 0)
            return [];

        var deliveryUserIds = deliveryUsers.Select(u => u.Id).ToList();

        var activeAssignments = await _context.DeliveryAssignments
            .Where(a => deliveryUserIds.Contains(a.DeliveryUserId)
                && (a.Status == DeliveryAssignmentStatus.Assigned
                    || a.Status == DeliveryAssignmentStatus.OnTheWay)
                && (a.Order.Status == OrderStatus.Processing
                    || a.Order.Status == OrderStatus.Shipped))
            .Select(a => new { a.DeliveryUserId, a.AssignedAt })
            .ToListAsync();

        var activeCounts = activeAssignments
            .GroupBy(a => a.DeliveryUserId)
            .ToDictionary(g => g.Key, g => g.Count());

        var lastAssignedAt = await _context.DeliveryAssignments
            .Where(a => deliveryUserIds.Contains(a.DeliveryUserId))
            .GroupBy(a => a.DeliveryUserId)
            .Select(g => new
            {
                DeliveryUserId = g.Key,
                LastAssignedAt = (DateTime?)g.Max(a => a.AssignedAt)
            })
            .ToDictionaryAsync(x => x.DeliveryUserId, x => x.LastAssignedAt);

        return deliveryUsers
            .Select(user => new DeliveryDispatchCandidateViewModel
            {
                User = user,
                ActiveOrderCount = activeCounts.GetValueOrDefault(user.Id),
                MaxActiveOrders = Math.Max(1, user.MaxActiveOrders),
                LastAssignedAt = lastAssignedAt.GetValueOrDefault(user.Id)
            })
            .OrderByDescending(c => c.IsEligible)
            .ThenBy(c => c.ActiveOrderCount)
            .ThenBy(c => c.LastAssignedAt ?? DateTime.MinValue)
            .ThenBy(c => c.User.FullName)
            .ToList();
    }
}
