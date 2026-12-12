using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;

namespace TellaStore.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class AdminOrdersController : AdminBaseController
{
    private readonly IOrderService _orderService;
    private readonly IDeliveryService _deliveryService;
    private readonly IShippingService _shippingService;
    private readonly ITaxService _taxService;
    private new readonly ILogger<AdminOrdersController> _logger;

    // الانتقالات المسموح بها فقط — مصفوفة ثابتة تمنع أي تغيير غير منطقي
    // Key = الحالة الحالية، Value = الحالات المسموح بالانتقال إليها
    private static readonly Dictionary<OrderStatus, OrderStatus[]> AllowedTransitions = new()
    {
        [OrderStatus.Pending]       = [OrderStatus.Confirmed, OrderStatus.Cancelled],
        [OrderStatus.Confirmed]     = [OrderStatus.Processing, OrderStatus.Cancelled],
        [OrderStatus.Processing]    = [OrderStatus.Shipped, OrderStatus.Cancelled],
        [OrderStatus.Shipped]       = [OrderStatus.Delivered, OrderStatus.FailedDelivery],
        [OrderStatus.Delivered]     = [],   // نهائية — لا يمكن تغييرها
        [OrderStatus.Cancelled]     = [],   // نهائية — لا يمكن تغييرها
        [OrderStatus.FailedDelivery]= [OrderStatus.Shipped, OrderStatus.Cancelled]
    };

    public AdminOrdersController(
        IOrderService orderService,
        IDeliveryService deliveryService,
        IShippingService shippingService,
        ITaxService taxService,
        ApplicationDbContext context,
        IDistributedCache cache,
        ILogger<AdminOrdersController> logger)
        : base(context, cache, logger)
    {
        _orderService = orderService;
        _deliveryService = deliveryService;
        _shippingService = shippingService;
        _taxService = taxService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(OrderStatus? status, string? search, DateTime? from, DateTime? to, int page = 1)
    {
        var orders = await _orderService.GetAllOrdersAsync(status, search ?? string.Empty, page, 20, from, to);
        ViewBag.CurrentStatus = status;
        ViewBag.Search = search;
        ViewBag.From = from?.ToString("yyyy-MM-dd");
        ViewBag.To = to?.ToString("yyyy-MM-dd");
        var dispatchCandidates = await _deliveryService.GetDispatchCandidatesAsync();
        ViewBag.DeliveryUsers = dispatchCandidates.Select(c => c.User).ToList();
        ViewBag.DispatchCandidates = dispatchCandidates;

        var counts = await _context.Orders
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count);

        ViewBag.PendingCount = counts.GetValueOrDefault(OrderStatus.Pending);
        ViewBag.ConfirmedCount = counts.GetValueOrDefault(OrderStatus.Confirmed);
        ViewBag.ProcessingCount = counts.GetValueOrDefault(OrderStatus.Processing);
        ViewBag.ShippedCount = counts.GetValueOrDefault(OrderStatus.Shipped);
        ViewBag.DeliveredCount = counts.GetValueOrDefault(OrderStatus.Delivered);
        ViewBag.CancelledCount = counts.GetValueOrDefault(OrderStatus.Cancelled);

        return View(orders);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var order = await _orderService.GetOrderByIdAsync(id);
        if (order == null) return NotFound();

        var dispatchCandidates = await _deliveryService.GetDispatchCandidatesAsync();
        ViewBag.DeliveryUsers = dispatchCandidates.Select(c => c.User).ToList();
        ViewBag.DispatchCandidates = dispatchCandidates;
        var failedCourierId = order.Status == OrderStatus.FailedDelivery
            ? order.DeliveryAssignment?.DeliveryUserId
            : null;
        ViewBag.RecommendedDeliveryUserId =
            dispatchCandidates.FirstOrDefault(c => c.IsEligible && c.User.Id != failedCourierId)?.User.Id
            ?? dispatchCandidates.FirstOrDefault(c => c.IsEligible)?.User.Id;

        // FIX #6: ابعت للـ View الانتقالات المسموح بها فقط عشان يعرضها
        ViewBag.AllowedNextStatuses = AllowedTransitions.TryGetValue(order.Status, out var allowed)
            ? allowed
            : Array.Empty<OrderStatus>();

        var amountAfterDiscount = Math.Max(0, order.SubTotal - order.DiscountAmount);
        ViewBag.OrderShippingMethods = await _shippingService.GetAvailableMethodsAsync(
            order.ShippingGovernorate, amountAfterDiscount);
        ViewBag.CanOverrideShipping = CanOverrideShipping(order);
        ViewBag.OrderAmountAfterDiscount = amountAfterDiscount;

        return View(order);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> OverrideShipping(OrderShippingOverrideViewModel model)
    {
        var order = await _context.Orders
            .FirstOrDefaultAsync(o => o.Id == model.OrderId && !o.IsDeleted);

        if (order == null) return NotFound();

        if (!CanOverrideShipping(order))
        {
            TempData["Error"] = "لا يمكن تعديل شحن هذا الطلب بعد بدء الشحن أو التسليم.";
            return RedirectToAction(nameof(Details), new { id = order.Id });
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" | ", ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .Where(m => !string.IsNullOrWhiteSpace(m)));
            return RedirectToAction(nameof(Details), new { id = order.Id });
        }

        var amountAfterDiscount = Math.Max(0, order.SubTotal - order.DiscountAmount);
        var methodName = model.ShippingMethodName.Trim();

        if (model.ShippingMethodId.HasValue)
        {
            var methods = await _shippingService.GetAvailableMethodsAsync(
                order.ShippingGovernorate, amountAfterDiscount);
            var method = methods.FirstOrDefault(m => m.Id == model.ShippingMethodId.Value);

            if (method == null)
            {
                TempData["Error"] = "طريقة الشحن المختارة غير متاحة لمحافظة هذا الطلب.";
                return RedirectToAction(nameof(Details), new { id = order.Id });
            }

            methodName = method.Name;
        }

        if (string.IsNullOrWhiteSpace(methodName))
        {
            TempData["Error"] = "اسم طريقة الشحن مطلوب.";
            return RedirectToAction(nameof(Details), new { id = order.Id });
        }

        var oldValues = new
        {
            order.ShippingMethodName,
            order.ShippingCost,
            order.TaxAmount,
            order.TaxRateApplied,
            order.Total
        };

        var tax = _taxService.CalculateCheckoutTax(amountAfterDiscount, model.ShippingCost);

        order.ShippingMethodName = methodName;
        order.ShippingCost = model.ShippingCost;
        order.TaxAmount = tax.TaxAmount;
        order.TaxRateApplied = tax.Rate;
        order.Total = Math.Max(0, amountAfterDiscount + model.ShippingCost + tax.TaxAddedToTotal);
        order.UpdatedAt = DateTime.UtcNow;

        _context.ShippingAuditLogs.Add(new ShippingAuditLog
        {
            EntityType = "OrderShipping",
            EntityId = order.Id,
            Action = "Override",
            OldValuesJson = JsonSerializer.Serialize(oldValues),
            NewValuesJson = JsonSerializer.Serialize(new
            {
                order.ShippingMethodName,
                order.ShippingCost,
                order.TaxAmount,
                order.TaxRateApplied,
                order.Total,
                model.Reason
            }),
            AdminUserId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
            CreatedAt = DateTime.UtcNow
        });

        await _context.SaveChangesAsync();

        TempData["Success"] = "تم تعديل شحن الطلب وإعادة حساب الإجمالي.";
        return RedirectToAction(nameof(Details), new { id = order.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmOrder(int orderId, string? notes)
    {
        var adminId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value;
        var order = await FetchOrderOrSetError(orderId);
        if (order == null) return NotFound();

        if (order.Status != OrderStatus.Pending)
        {
            TempData["Error"] = "لا يمكن تأكيد هذا الطلب لأن حالته الحالية لا تسمح بذلك";
            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        if (order.PaymentMethod == PaymentMethod.Card && !order.IsPaid)
        {
            TempData["Error"] = "لا يمكن تأكيد طلب بالبطاقة قبل تأكيد الدفع.";
            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        try
        {
            await _orderService.UpdateOrderStatusAsync(orderId, OrderStatus.Confirmed, notes ?? "تم تأكيد الطلب", adminId);
            TempData["Success"] = "تم تأكيد الطلب بنجاح";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id = orderId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ShipOrder(int orderId, string deliveryUserId, string? notes)
    {
        var adminId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value;
        var order = await FetchOrderOrSetError(orderId);
        if (order == null) return NotFound();

        if (order.Status != OrderStatus.Confirmed &&
            order.Status != OrderStatus.Processing &&
            order.Status != OrderStatus.FailedDelivery)
        {
            TempData["Error"] = "لا يمكن شحن هذا الطلب في حالته الحالية";
            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        if (order.PaymentMethod == PaymentMethod.Card && !order.IsPaid)
        {
            TempData["Error"] = "لا يمكن شحن طلب بالبطاقة قبل تأكيد الدفع.";
            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        try
        {
            var isRetry = order.Status == OrderStatus.FailedDelivery;
            await _orderService.PrepareOrderForDispatchAsync(orderId, deliveryUserId, notes, adminId);
            TempData["Success"] = isRetry
                ? "تمت إعادة إرسال الطلب للمندوب بنجاح"
                : "تم شحن الطلب وإشعار المندوب";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id = orderId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelOrder(int orderId, string? notes)
    {
        var adminId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value;
        var order = await FetchOrderOrSetError(orderId);
        if (order == null) return NotFound();

        var cancellableStatuses = new[] { OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Processing };
        if (!cancellableStatuses.Contains(order.Status))
        {
            TempData["Error"] = "لا يمكن إلغاء الطلب بعد الشحن";
            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        if (order.PaymentMethod == PaymentMethod.Card && order.IsPaid)
        {
            TempData["Error"] = "لا يمكن إلغاء طلب مدفوع بالبطاقة — يجب استرداد المبلغ أولاً.";
            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        try
        {
            await _orderService.UpdateOrderStatusAsync(orderId, OrderStatus.Cancelled, notes ?? "تم إلغاء من قبل الإدارة", adminId);
            TempData["Success"] = "تم إلغاء الطلب";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id = orderId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignDelivery(int orderId, string deliveryUserId)
    {
        if (string.IsNullOrWhiteSpace(deliveryUserId))
        {
            TempData["Error"] = "اختر مندوب توصيل أولاً";
            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        var adminId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value;
        try
        {
            await _orderService.PrepareOrderForDispatchAsync(orderId, deliveryUserId, "تم تجهيز الطلب للتوصيل", adminId);
            TempData["Success"] = "تم تعيين المندوب وتجهيز الطلب للتوصيل";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id = orderId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkAssignDelivery(List<int> orderIds, string? deliveryUserId, bool autoDistribute, string? note, OrderStatus? status, string? search, int page = 1)
    {
        if (orderIds == null || !orderIds.Any())
        {
            TempData["Error"] = "اختر طلبًا واحدًا على الأقل";
            return RedirectToAction(nameof(Index), new { status, search, page });
        }

        if (!autoDistribute && string.IsNullOrWhiteSpace(deliveryUserId))
        {
            TempData["Error"] = "اختر مندوب توصيل أولاً أو فعّل التوزيع التلقائي";
            return RedirectToAction(nameof(Index), new { status, search, page });
        }

        var adminId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value;
        try
        {
            var (successCount, failedOrderIds) = await _orderService.BulkPrepareOrdersForDispatchAsync(
                orderIds.Distinct().ToList(), deliveryUserId, note, adminId, autoDistribute);

            if (successCount > 0)
                TempData["Success"] = $"تم تعيين مندوب لعدد {successCount} طلب/طلبات بنجاح";

            if (failedOrderIds.Any())
                TempData["Error"] = $"لم تتم تجهيز {string.Join(", ", failedOrderIds)} للتوصيل";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Index), new { status, search, page });
    }

    // FIX #6: UpdateStatus مع validation كاملة على الانتقالات المسموح بها
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(int orderId, OrderStatus newStatus, string? note)
    {
        var adminId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value;
        var order = await FetchOrderOrSetError(orderId);
        if (order == null) return NotFound();

        // تحقق من أن الانتقال مسموح به
        if (!IsStatusTransitionAllowed(order.Status, newStatus))
        {
            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        try
        {
            await _orderService.UpdateOrderStatusAsync(
                orderId, newStatus,
                note ?? $"تم تغيير الحالة تدويًا إلى {newStatus}",
                adminId);
            TempData["Success"] = "تم تحديث حالة الطلب بنجاح";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id = orderId });
    }

    private static bool CanOverrideShipping(Order order) =>
        order.PaymentMethod != PaymentMethod.Card &&
        order.Status is OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Processing;

    // F-064: Extracted helper - fetches order or returns null
    private async Task<Order?> FetchOrderOrSetError(int orderId)
    {
        var order = await _orderService.GetOrderByIdAsync(orderId);
        if (order == null)
            TempData["Error"] = "الطلب غير موجود";
        return order;
    }

    // F-064: Extracted helper - validates status transition
    private bool IsStatusTransitionAllowed(OrderStatus currentStatus, OrderStatus newStatus)
    {
        if (!AllowedTransitions.TryGetValue(currentStatus, out var allowedStatuses) ||
            !allowedStatuses.Contains(newStatus))
        {
            var allowedNames = allowedStatuses != null && allowedStatuses.Length > 0
                ? string.Join("، ", allowedStatuses.Select(s => s.ToString()))
                : "لا يوجد";
            TempData["Error"] =
                $"لا يمكن تغيير الحالة من \"{currentStatus}\" إلى \"{newStatus}\". " +
                $"الانتقالات المسموح بها: {allowedNames}";
            return false;
        }
        return true;
    }
}
