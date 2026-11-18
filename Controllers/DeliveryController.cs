using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;

namespace TellaStore.Controllers;

[Authorize(Roles = "Delivery")]
[Route("delivery")]
public class DeliveryController : Controller
{
    private readonly IDeliveryService _deliveryService;
    private readonly IOrderService _orderService;
    private readonly UserManager<ApplicationUser> _userManager;

    public DeliveryController(IDeliveryService deliveryService,
        IOrderService orderService, UserManager<ApplicationUser> userManager)
    {
        _deliveryService = deliveryService;
        _orderService = orderService;
        _userManager = userManager;
    }

    [HttpGet("")]
    [HttpGet("index")]
    public async Task<IActionResult> Index()
    {
        var userId = _userManager.GetUserId(User)!;
        return View(await _deliveryService.GetAssignedOrdersAsync(userId));
    }

    [HttpPost("availability/toggle")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleAvailability()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        user.IsAvailable = !user.IsAvailable;
        var result = await _userManager.UpdateAsync(user);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? (user.IsAvailable ? "تم تفعيل استقبال الطلبات الجديدة ✓" : "تم إيقاف استقبال الطلبات الجديدة")
            : "تعذر تحديث حالة الاستقبال، حاول مرة أخرى";

        return RedirectToAction(nameof(Index));
    }

    [HttpGet("orders/{id}")]
    public async Task<IActionResult> OrderDetails(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        var order = await _orderService.GetOrderByIdAsync(id);
        if (order == null) return NotFound();

        // Security: ensure this order is assigned to the current delivery person
        if (order.DeliveryAssignment?.DeliveryUserId != userId)
            return Forbid();

        return View(order);
    }

    [HttpPost("orders/{orderId}/verify"), ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyCode(int orderId, string code)
    {
        var userId = _userManager.GetUserId(User)!;
        var order = await _orderService.GetOrderByIdAsync(orderId);
        if (order == null) return NotFound();
        if (order.DeliveryAssignment?.DeliveryUserId != userId) return Forbid();

        try
        {
            var success = await _orderService.VerifyDeliveryCodeAsync(orderId, code, userId);

            TempData[success ? "Success" : "Error"] = success
                ? "تم تأكيد التسليم بنجاح ✓"
                : "الكود غير صحيح، يرجى التحقق من العميل مرة أخرى";

            return RedirectToAction(nameof(OrderDetails), new { id = orderId });
        }
        catch (InvalidOperationException ex)
        {
            // Handle lockout due to too many failed attempts
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(OrderDetails), new { id = orderId });
        }
    }

    [HttpPost("orders/{orderId}/report-failed"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ReportFailed(int orderId, string reason)
    {
        var userId = _userManager.GetUserId(User)!;
        
        var order = await _orderService.GetOrderByIdAsync(orderId);
        if (order?.DeliveryAssignment?.DeliveryUserId != userId)
            return Forbid();

        try
        {
            await _deliveryService.ReportFailedDeliveryAsync(orderId, userId, reason);
            TempData["Warning"] = "تم تسجيل فشل التسليم وإشعار المدير";
        }
        catch (InvalidOperationException ex)
        {
            // مثال: الطلب لم يعد في حالة "تم الشحن"
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }
}
