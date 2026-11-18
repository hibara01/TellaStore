using Microsoft.Data.SqlClient;
using X.PagedList;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Cart;
using TellaStore.Models.ViewModels.Orders;
using TellaStore.Services;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Shipping;

namespace TellaStore.Controllers;

[Authorize]
[Route("orders")]
// F-042/F-043: TODO — Move remaining DbContext queries and business logic to OrderService
public class OrdersController : Controller
{
    private readonly IOrderService _orderService;
    private readonly ICartService _cartService;
    private readonly IDiscountService _discountService;
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IShippingService _shippingService;  // P4
    private readonly ITaxService _taxService;            // P4
    private readonly ILogger<OrdersController> _logger;
    private readonly IDistributedCache _distributedCache;
    private readonly IDashboardCacheService _dashboardCacheService;

    public OrdersController(
        IOrderService orderService,
        ICartService cartService,
        IDiscountService discountService,
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IShippingService shippingService,
        ITaxService taxService,
        ILogger<OrdersController> logger,
        IDistributedCache distributedCache,
        IDashboardCacheService dashboardCacheService)
    {
        _orderService = orderService;
        _cartService = cartService;
        _discountService = discountService;
        _context = context;
        _userManager = userManager;
        _shippingService = shippingService;
        _taxService = taxService;
        _logger = logger;
        _distributedCache = distributedCache;
        _dashboardCacheService = dashboardCacheService;
    }

    [HttpGet("checkout")]
    public async Task<IActionResult> Checkout()
    {
        if (_cartService.IsEmpty()) return RedirectToAction("Index", "Cart");

        var userId = _userManager.GetUserId(User)!;
        var cartModel = await _cartService.BuildCartViewModelAsync(_discountService);
        var model = new CheckoutViewModel
        {
            SavedAddresses = await _context.Addresses
                .Where(a => a.UserId == userId && !a.IsDeleted).ToListAsync(),
            Cart = cartModel
        };
        return View(model);
    }

    // P4 — تقدير الشحن والضريبة حيًّا في صفحة الـ checkout.
    // يستقبل إمّا SelectedAddressId (محفوظ) أو Governorate (عنوان جديد) ويعيد التكاليف.
    [HttpGet("shipping-estimate")]
    public async Task<IActionResult> ShippingEstimate(
        [FromQuery] int? addressId,
        [FromQuery] string? governorate,
        [FromQuery] int? shippingMethodId)
    {
        if (_cartService.IsEmpty())
            return Json(new { success = false, message = "السلة فارغة" });

        string? gov = governorate;
        if (addressId.HasValue)
        {
            var userId = _userManager.GetUserId(User)!;
            var addr = await _context.Addresses
                .FirstOrDefaultAsync(a => a.Id == addressId.Value && a.UserId == userId && !a.IsDeleted);
            gov = addr?.Governorate;
        }

        var cartModel = await _cartService.BuildCartViewModelAsync(_discountService);

        // حساب موحّد للضريبة يراعي TaxShipping/PricesIncludeTax (مطابق لمنطق CreateOrderAsync).
        var amountAfterDiscount = Math.Max(0, cartModel.SubTotal - cartModel.DiscountAmount);
        var methods = await _shippingService.GetAvailableMethodsAsync(gov, amountAfterDiscount);

        var selected = shippingMethodId.HasValue
            ? methods.FirstOrDefault(m => m.Id == shippingMethodId.Value)
            : null;
        selected ??= methods.FirstOrDefault();

        if (selected == null)
            return Json(new { success = false, message = "تعذر تحديد طريقة شحن متاحة لهذا العنوان." });

        var tax = _taxService.CalculateCheckoutTax(amountAfterDiscount, selected.Cost);
        var grandTotal = Math.Max(0, amountAfterDiscount + selected.Cost + tax.TaxAddedToTotal);

        return Json(new
        {
            success = true,
            shippingCost = selected.Cost,
            shippingMethodName = selected.Name,
            shippingMethodId = selected.Id,
            shippingDescription = selected.Description,
            estimatedDaysMin = selected.EstimatedDaysMin,
            estimatedDaysMax = selected.EstimatedDaysMax,
            isFreeShipping = selected.IsFree,
            selectedMethodId = selected.Id,
            methodAdjusted = shippingMethodId.HasValue && selected.Id != shippingMethodId.Value,
            methods = methods.Select(m => new
            {
                id = m.Id,
                name = m.Name,
                description = m.Description,
                cost = m.Cost,
                estimatedDaysMin = m.EstimatedDaysMin,
                estimatedDaysMax = m.EstimatedDaysMax,
                isFree = m.IsFree,
                isFallback = m.IsFallback
            }),
            taxAmount = tax.TaxAmount,
            taxAddedToTotal = tax.TaxAddedToTotal,
            taxRate = tax.Rate,
            taxableAmount = tax.TaxableAmount,
            discountAmount = cartModel.DiscountAmount,
            subTotal = cartModel.SubTotal,
            grandTotal
        });
    }

    [HttpPost("checkout"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout(CheckoutViewModel model)
    {
        var userId = _userManager.GetUserId(User)!;

        if (!model.SelectedAddressId.HasValue)
        {
            if (string.IsNullOrWhiteSpace(model.NewStreet) ||
                string.IsNullOrWhiteSpace(model.NewCity) ||
                string.IsNullOrWhiteSpace(model.NewGovernorate))
            {
                ModelState.AddModelError(string.Empty, "يرجى تحديد عنوان التوصيل");
            }
            else if (!EgyptGovernorates.IsValid(model.NewGovernorate))
            {
                ModelState.AddModelError(nameof(model.NewGovernorate),
                    "يرجى اختيار محافظة صحيحة من القائمة.");
            }
            else
            {
                model.NewGovernorate = EgyptGovernorates.TryGetCanonical(model.NewGovernorate)!;
            }
        }

        if (!ModelState.IsValid)
        {
            model.SavedAddresses = await _context.Addresses
                .Where(a => a.UserId == userId && !a.IsDeleted).ToListAsync();
            model.Cart = await _cartService.BuildCartViewModelAsync(_discountService);
            return View(model);
        }

        // ── Idempotency Check (Stripe/Amazon pattern) ────────────────────────────
        // منع الطلبات المكررة: مسار سريع عبر الكاش + قيد فريد (UserId, IdempotencyKey)
        // على مستوى قاعدة البيانات يضمن عدم الإنشاء المزدوج حتى تحت التزامن.
        var idempotencyCacheKey = !string.IsNullOrWhiteSpace(model.IdempotencyKey)
            ? $"checkout:{userId}:{model.IdempotencyKey.Trim()}"
            : null;

        if (idempotencyCacheKey != null)
        {
            var cachedOrderId = await _distributedCache.GetStringAsync(idempotencyCacheKey);
            if (int.TryParse(cachedOrderId, out var existingOrderId))
            {
                return RedirectToAction(nameof(Confirmation), new { orderId = existingOrderId });
            }
        }

        try
        {
            var order = await _orderService.CreateOrderAsync(model, userId);

            // P2 FIX: طلب جديد = تغيّر في إحصائيات الداشبورد — أبطل الكاش فورًا
            await _dashboardCacheService.InvalidateDashboardCacheAsync();

            // احفظ الـ Idempotency Key في الكاش لمدة 10 دقائق (تسريع المسار السعيد فقط)
            if (idempotencyCacheKey != null)
            {
                await _distributedCache.SetStringAsync(idempotencyCacheKey, order.Id.ToString(),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10) });
            }

            // ── الدفع عند الاستلام ────────────────────────────────────────────
            return RedirectToAction(nameof(Confirmation), new { orderId = order.Id });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            model.SavedAddresses = await _context.Addresses
                .Where(a => a.UserId == userId && !a.IsDeleted).ToListAsync();
            model.Cart = await _cartService.BuildCartViewModelAsync(_discountService);
            return View(model);
        }
        catch (DbUpdateException ex) when (IsIdempotencyKeyViolation(ex) && idempotencyCacheKey != null)
        {
            // P1 FIX: ضغطتان متزامنتان بنفس المفتاح — الطلب الأول فاز بالقيد الفريد،
            // نُرجع الطلب الموجود بدل 500.
            var existing = await _context.Orders
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.UserId == userId && o.IdempotencyKey == model.IdempotencyKey!.Trim());

            if (existing != null)
            {
                _logger.LogInformation(
                    "Duplicate checkout submission for user {UserId} — returning existing Order #{OrderId}",
                    userId, existing.Id);
                return RedirectToAction(nameof(Confirmation), new { orderId = existing.Id });
            }
            throw;
        }
    }

    /// <summary>يفرّق قيد التفرد الخاص بمفتاح الـIdempotency عن أي خطأ DB آخر.</summary>
    private static bool IsIdempotencyKeyViolation(DbUpdateException ex)
        => ex.InnerException is SqlException sql
           && (sql.Number == 2601 || sql.Number == 2627)
           && sql.Message.Contains("IX_Orders_UserId_IdempotencyKey", StringComparison.OrdinalIgnoreCase);

    [HttpGet("confirmation/{orderId}")]
    public async Task<IActionResult> Confirmation(int orderId)
    {
        var userId = _userManager.GetUserId(User)!;
        var order = await _orderService.GetOrderByIdAsync(orderId);
        if (order == null || order.UserId != userId) return NotFound();
        return View(order);
    }

    [HttpGet("myorders")]
    // P1 FIX: تبويبات الحالة تفلتر فعليًا + الإحصائيات من استعلام تجميعي واحد
    public async Task<IActionResult> MyOrders(string? status, int page = 1)
    {
        var userId = _userManager.GetUserId(User)!;
        var activeStatus = string.IsNullOrWhiteSpace(status) ? "all" : status.Trim().ToLowerInvariant();

        var counts = await _orderService.GetUserOrderStatusCountsAsync(userId);
        var pendingStatuses = new[] { OrderStatus.Pending };
        var activeStatuses = new[] { OrderStatus.Confirmed, OrderStatus.Processing, OrderStatus.Shipped };
        var deliveredStatuses = new[] { OrderStatus.Delivered };
        var cancelledStatuses = new[] { OrderStatus.Cancelled, OrderStatus.FailedDelivery };

        ViewBag.AllCount = counts.Values.Sum();
        ViewBag.PendingCount = pendingStatuses.Sum(s => counts.GetValueOrDefault(s));
        ViewBag.ActiveCount = activeStatuses.Sum(s => counts.GetValueOrDefault(s));
        ViewBag.DeliveredCount = deliveredStatuses.Sum(s => counts.GetValueOrDefault(s));
        ViewBag.CancelledCount = cancelledStatuses.Sum(s => counts.GetValueOrDefault(s));

        // اختيار مجموعة الحالات المفلترة حسب التبويب النشط
        IReadOnlyCollection<OrderStatus>? filterStatuses = activeStatus switch
        {
            "pending"   => pendingStatuses,
            "active"    => activeStatuses,
            "delivered" => deliveredStatuses,
            "cancelled" => cancelledStatuses,
            _           => null
        };

        var pageSize = 10;
        var pagedResult = await _orderService.GetUserOrdersAsync(userId, page, pageSize, filterStatuses);

        ViewBag.ActiveStatus = activeStatus;
        return View(pagedResult);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Details(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        var order = await _orderService.GetOrderByIdAsync(id);
        if (order == null || order.UserId != userId) return NotFound();

        return View(order);
    }

    [HttpPost("{id}/cancel"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        try
        {
            var userId = _userManager.GetUserId(User)!;
            await _orderService.CancelOrderAsync(id, userId);
            TempData["Success"] = "تم إلغاء الطلب بنجاح";
        }
        catch (InvalidOperationException ex)
        {
            // Business logic errors are safe to show to user
            TempData["Error"] = ex.Message;
        }
        catch (Exception ex)
        {
            // F-045: Log the exception details for debugging
            _logger.LogError(ex, "Error cancelling order #{OrderId}", id);
            TempData["Error"] = "حدث خطأ أثناء إلغاء الطلب. يرجى المحاولة مرة أخرى أو التواصل مع الدعم.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }
}
