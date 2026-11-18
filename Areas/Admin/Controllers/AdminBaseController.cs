using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using TellaStore.Data;
using TellaStore.Models.Entities;

namespace TellaStore.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public abstract class AdminBaseController : Controller, IExceptionFilter
{
    protected readonly ApplicationDbContext _context;
    protected readonly ILogger<AdminBaseController> _logger;
    // P3 (S2) — هاجرت من IMemoryCache إلى IDistributedCache لمشاركة الحالة عبر الـ Instances.
    private readonly IDistributedCache? _cache;

    protected AdminBaseController(ApplicationDbContext context, IDistributedCache cache, ILogger<AdminBaseController> logger)
    {
        _context = context;
        _cache = cache;
        _logger = logger;
    }

    private const string PendingOrdersCountKey = "admin:pending-orders-count";

    public override async Task OnActionExecutionAsync(
        ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // Only fetch pending orders count for admin pages that display it (Dashboard, Orders)
        // This avoids unnecessary database queries on other admin pages
        var controller = context.RouteData.Values["controller"]?.ToString();
        var action = context.RouteData.Values["action"]?.ToString();
        
        bool shouldFetchCount = (controller == "AdminDashboard" && action == "Index") ||
                               (controller == "AdminOrders" && action == "Index");

        if (shouldFetchCount)
        {
            // PostgreSQL لا يدعم concurrent operations على نفس الـ DbContext — تحقق من الكاش أولاً.
            // P3: قيمة بسيطة (عدد) نخزّنها كنص UTF8. مدة 30 ثانية (نفس السلوك السابق).
            var cachedBytes = _cache == null ? null : await _cache.GetAsync(PendingOrdersCountKey);
            int pendingCount = -1;
            if (cachedBytes != null && int.TryParse(System.Text.Encoding.UTF8.GetString(cachedBytes), out var parsed))
            {
                pendingCount = parsed;
            }

            if (pendingCount < 0)
            {
                pendingCount = await _context.Orders.CountAsync(o => o.Status == OrderStatus.Pending);
                if (_cache != null)
                {
                    try
                    {
                        await _cache.SetAsync(PendingOrdersCountKey,
                            System.Text.Encoding.UTF8.GetBytes(pendingCount.ToString()),
                            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30) });
                    }
                    catch
                    {
                        // فشل الكتابة لا يكسر العرض.
                    }
                }
            }
            ViewBag.PendingOrdersCount = pendingCount;
        }

        await next();
    }

    public void OnException(ExceptionContext context)
    {
        if (context.ExceptionHandled)
            return;

        _logger.LogError(context.Exception, "Unhandled exception in {Controller}/{Action}", 
            context.RouteData.Values["controller"], context.RouteData.Values["action"]);

        context.ExceptionHandled = true;

        if (Request.Headers["X-Requested-With"].ToString() == "XMLHttpRequest" ||
            Request.Headers.Accept.Any(h => h?.Contains("application/json") == true))
        {
            context.Result = Json(new
            {
                success = false,
                message = "حدث خطأ غير متوقع. حاول مرة أخرى."
            });
            Response.StatusCode = StatusCodes.Status500InternalServerError;
            return;
        }

        TempData["Error"] = "حدث خطأ غير متوقع. حاول مرة أخرى، وإذا استمرت المشكلة راجع البيانات المدخلة.";
        context.Result = RedirectToAction("Index", "AdminDashboard", new { area = "Admin" });
    }
}
