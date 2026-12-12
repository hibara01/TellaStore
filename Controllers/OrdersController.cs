using Microsoft.Data.SqlClient;
using X.PagedList;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Cart;
using TellaStore.Models.ViewModels.Orders;
using TellaStore.Services;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Shipping;
using TellaStore.Settings;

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
    private readonly IPaymobService _paymobService;
    private readonly IPaymentService _paymentService;
    private readonly PaymobSettings _paymobSettings;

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
        IDashboardCacheService dashboardCacheService,
        IPaymobService paymobService,
        IPaymentService paymentService,
        IOptions<PaymobSettings> paymobSettings)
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
        _paymobService = paymobService;
        _paymentService = paymentService;
        _paymobSettings = paymobSettings.Value;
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
        ViewBag.CardPaymentAvailable = _paymobService.IsConfigured;
        ViewBag.AbandonedOrderTimeoutMinutes = _paymobSettings.AbandonedOrderTimeoutMinutes;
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
            ViewBag.CardPaymentAvailable = _paymobService.IsConfigured;
            ViewBag.AbandonedOrderTimeoutMinutes = _paymobSettings.AbandonedOrderTimeoutMinutes;
            return View(model);
        }

        if (model.PaymentMethod == PaymentMethod.Card && !_paymobService.IsConfigured)
        {
            ModelState.AddModelError(string.Empty,
                "الدفع بالبطاقة غير متاح حاليًا. يرجى اختيار الدفع عند الاستلام أو المحاولة لاحقًا.");
            model.SavedAddresses = await _context.Addresses
                .Where(a => a.UserId == userId && !a.IsDeleted).ToListAsync();
            model.Cart = await _cartService.BuildCartViewModelAsync(_discountService);
            ViewBag.CardPaymentAvailable = false;
            ViewBag.AbandonedOrderTimeoutMinutes = _paymobSettings.AbandonedOrderTimeoutMinutes;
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

            // ── الدفع بالبطاقة: إنشاء Paymob Intention ثم التحويل للبوابة ──────
            if (order.PaymentMethod == PaymentMethod.Card)
            {
                try
                {
                    var customer = await _userManager.FindByIdAsync(userId);
                    var callbackUrl = Url.Action("Callback", "Paymob", null, Request.Scheme)
                        ?? throw new InvalidOperationException("تعذر بناء رابط الـcallback");
                    var returnUrl = Url.Action("Return", "Paymob", new { orderId = order.Id }, Request.Scheme)
                        ?? throw new InvalidOperationException("تعذر بناء رابط العودة");
                    var specialReference = $"TELLA-{order.Id}-{Guid.NewGuid():N}";

                    var intention = await _paymobService.CreateIntentionAsync(
                        order,
                        customer?.Email ?? string.Empty,
                        customer?.FullName ?? "عميل",
                        model.Phone,
                        specialReference,
                        callbackUrl,
                        returnUrl);

                    if (!intention.Success ||
                        string.IsNullOrWhiteSpace(intention.IntentionId) ||
                        string.IsNullOrWhiteSpace(intention.ClientSecret))
                    {
                        _context.ChangeTracker.Clear();
                        await _paymentService.CancelUnpaidCardOrderAsync(
                            order.Id,
                            "تعذر إنشاء جلسة الدفع — أُلغي الطلب تلقائيًا",
                            notifyCustomer: false);

                        if (idempotencyCacheKey != null)
                            await _distributedCache.RemoveAsync(idempotencyCacheKey);
                        await _dashboardCacheService.InvalidateDashboardCacheAsync();

                        return await CheckoutWithErrorAsync(
                            model, userId,
                            intention.ErrorMessage ?? "تعذر إنشاء جلسة الدفع. يرجى المحاولة مرة أخرى.");
                    }

                    _context.PaymentTransactions.Add(new PaymentTransaction
                    {
                        OrderId = order.Id,
                        IntentionId = intention.IntentionId,
                        SpecialReference = specialReference,
                        Amount = order.Total,
                        Currency = _paymobSettings.Currency,
                        Status = PaymentTransactionStatus.Pending
                    });

                    order.PaymobOrderId = intention.IntentionId;
                    await _context.SaveChangesAsync();

                    return Redirect(_paymobService.BuildCheckoutUrl(intention.ClientSecret));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Card payment initialization failed for Order #{OrderId}", order.Id);

                    // لا نترك طلب كارت معلقًا بلا جلسة دفع.
                    _context.ChangeTracker.Clear();
                    try
                    {
                        await _paymentService.CancelUnpaidCardOrderAsync(
                            order.Id,
                            "فشل تجهيز الدفع — أُلغي الطلب تلقائيًا",
                            notifyCustomer: false);
                    }
                    catch (Exception cancelEx)
                    {
                        _logger.LogError(cancelEx,
                            "Failed to cancel card Order #{OrderId} after payment initialization failure",
                            order.Id);
                    }

                    if (idempotencyCacheKey != null)
                        await _distributedCache.RemoveAsync(idempotencyCacheKey);
                    await _dashboardCacheService.InvalidateDashboardCacheAsync();

                    return await CheckoutWithErrorAsync(
                        model, userId,
                        "تعذر تجهيز الدفع بالبطاقة. يرجى المحاولة مرة أخرى.");
                }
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
            ViewBag.CardPaymentAvailable = _paymobService.IsConfigured;
            ViewBag.AbandonedOrderTimeoutMinutes = _paymobSettings.AbandonedOrderTimeoutMinutes;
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

    /// <summary>يعيد صفحة الـCheckout مع خطأ مع الحفاظ على السلة والعنوان.</summary>
    private async Task<ViewResult> CheckoutWithErrorAsync(
        CheckoutViewModel model,
        string userId,
        string error)
    {
        ModelState.AddModelError(string.Empty, error);
        model.SavedAddresses = await _context.Addresses
            .Where(a => a.UserId == userId && !a.IsDeleted).ToListAsync();
        model.Cart = await _cartService.BuildCartViewModelAsync(_discountService);
        ViewBag.CardPaymentAvailable = _paymobService.IsConfigured;
        ViewBag.AbandonedOrderTimeoutMinutes = _paymobSettings.AbandonedOrderTimeoutMinutes;
        return View(model);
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
