using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Paymob;

namespace TellaStore.Controllers;

[Route("paymob")]
public class PaymobController : Controller
{
    private readonly IPaymobService _paymobService;
    private readonly IPaymentService _paymentService;
    private readonly ICartService _cartService;
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<PaymobController> _logger;

    public PaymobController(
        IPaymobService paymobService,
        IPaymentService paymentService,
        ICartService cartService,
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ILogger<PaymobController> logger)
    {
        _paymobService = paymobService;
        _paymentService = paymentService;
        _cartService = cartService;
        _context = context;
        _userManager = userManager;
        _logger = logger;
    }

    /// <summary>
    /// المصدر الوحيد لتأكيد الدفع. لا يعتمد على أي جلسة مستخدم،
    /// ويتحقق من HMAC والمبلغ والعملة قبل أي تغيير.
    /// </summary>
    [HttpPost("callback")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Callback(CancellationToken cancellationToken)
    {
        var hmacFromQuery = Request.Query["hmac"].FirstOrDefault();
        PaymobCallbackPayload payload;

        try
        {
            if (Request.HasJsonContentType())
            {
                using var reader = new StreamReader(Request.Body);
                var body = await reader.ReadToEndAsync(cancellationToken);
                using var document = JsonDocument.Parse(body);
                payload = PaymobCallbackParser.ParseJson(document.RootElement, hmacFromQuery);
            }
            else if (Request.HasFormContentType)
            {
                var form = await Request.ReadFormAsync(cancellationToken);

                // بعض إصدارات Paymob ترسل الكائن كاملًا كـ JSON داخل حقل obj.
                var objJson = form["obj"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(objJson))
                {
                    using var document = JsonDocument.Parse(objJson);
                    payload = PaymobCallbackParser.ParseJson(
                        document.RootElement,
                        hmacFromQuery ?? form["hmac"].FirstOrDefault());
                }
                else
                {
                    payload = PaymobCallbackParser.ParseForm(form, hmacFromQuery);
                }
            }
            else
            {
                _logger.LogWarning("Paymob callback rejected: unsupported content type");
                return BadRequest();
            }
        }
        catch (JsonException)
        {
            _logger.LogWarning("Paymob callback rejected: invalid JSON body");
            return BadRequest();
        }

        if (payload.Data == null)
        {
            _logger.LogWarning("Paymob callback rejected: missing required fields");
            return BadRequest();
        }

        if (!_paymobService.ValidateHmac(payload.HmacFields, payload.Hmac))
        {
            _logger.LogWarning(
                "Paymob callback rejected: invalid HMAC for transaction {TransactionId}",
                payload.Data.TransactionId);
            return Unauthorized();
        }

        try
        {
            var outcome = await _paymentService.ProcessPaymobCallbackAsync(
                payload.Data, cancellationToken);

            _logger.LogInformation(
                "Paymob callback handled: {Outcome} for transaction {TransactionId}",
                outcome, payload.Data.TransactionId);

            return Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Paymob callback processing failed for transaction {TransactionId}",
                payload.Data.TransactionId);

            // 500 يجعل Paymob يعيد المحاولة لاحقًا (مناسب للأعطال المؤقتة).
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// صفحة العودة من Paymob — للقراءة فقط من قاعدة البيانات.
    /// لا تؤكد الدفع أبدًا؛ التأكيد مسؤولية الـ callback فقط.
    /// </summary>
    [HttpGet("return")]
    [Authorize]
    public async Task<IActionResult> Return(int? orderId, CancellationToken cancellationToken)
    {
        var userId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(userId))
            return Challenge();

        Order? order = null;

        if (orderId.HasValue)
        {
            order = await _context.Orders
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    o => o.Id == orderId.Value && o.UserId == userId,
                    cancellationToken);
        }

        // احتياطي: Paymob قد يضيف merchant_order_id أو order في الـ query.
        if (order == null)
        {
            var merchantReference = Request.Query["merchant_order_id"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(merchantReference))
            {
                order = await _context.Orders
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        o => o.UserId == userId &&
                             o.PaymentTransactions.Any(p => p.SpecialReference == merchantReference),
                        cancellationToken);
            }
        }

        if (order == null)
        {
            var paymobOrderId = Request.Query["order"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(paymobOrderId))
            {
                order = await _context.Orders
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        o => o.UserId == userId &&
                             o.PaymentTransactions.Any(p => p.ProviderOrderId == paymobOrderId),
                        cancellationToken);
            }
        }

        if (order == null)
        {
            TempData["Error"] = "لم يتم العثور على الطلب المرتبط بعملية الدفع.";
            return RedirectToAction("MyOrders", "Orders");
        }

        // السياق الوحيد المتاح لمسح سلة العميل بعد الدفع.
        // لو فشل الدفع أو أُلغي الطلب، نُبقي السلة ليتمكن العميل من إعادة المحاولة.
        var latestPaymentStatus = await _context.PaymentTransactions
            .AsNoTracking()
            .Where(p => p.OrderId == order.Id)
            .OrderByDescending(p => p.Id)
            .Select(p => (PaymentTransactionStatus?)p.Status)
            .FirstOrDefaultAsync(cancellationToken);

        var paymentFailed = !order.IsPaid &&
            (order.Status == OrderStatus.Cancelled ||
             latestPaymentStatus == PaymentTransactionStatus.Failed);

        if (!paymentFailed)
            _cartService.ClearCart();

        TempData["PaymentNotice"] = order.IsPaid
            ? "تم تأكيد الدفع بنجاح."
            : paymentFailed
                ? "لم تكتمل عملية الدفع. يمكنك إعادة المحاولة من جديد."
                : "تم استلام طلبك. سيتم تأكيده بعد أن تؤكد بوابة الدفع العملية.";

        return RedirectToAction("Confirmation", "Orders", new { orderId = order.Id });
    }
}
