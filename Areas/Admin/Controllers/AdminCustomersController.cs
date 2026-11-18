using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;

namespace TellaStore.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class AdminCustomersController : AdminBaseController
{
    private readonly UserManager<ApplicationUser> _userManager;
    private new readonly ILogger<AdminCustomersController> _logger;

    public AdminCustomersController(UserManager<ApplicationUser> userManager, ApplicationDbContext context, IDistributedCache cache, ILogger<AdminCustomersController> logger)
        : base(context, cache, logger)
    {
        _userManager = userManager;
        _logger = logger;
    }

    public async Task<IActionResult> Index(string? search, string? filter, int page = 1)
    {
        const int pageSize = 20;
        // Use database query instead of memory filtering for better performance
        var customerIds = (await _userManager.GetUsersInRoleAsync("Customer")).Select(u => u.Id).ToList();
        
        var query = _context.Users
            .Where(u => customerIds.Contains(u.Id));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchLower = search.ToLower();
            query = query.Where(u =>
                u.FullName.ToLower().Contains(searchLower) ||
                (u.Email != null && u.Email.ToLower().Contains(searchLower)) ||
                (u.PhoneNumber != null && u.PhoneNumber.Contains(search))
            );
        }

        if (filter == "active")
            query = query.Where(u => u.IsActive);
        else if (filter == "inactive")
            query = query.Where(u => !u.IsActive);

        var totalCount = await query.CountAsync();
        var customers = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var customerIdsFiltered = customers.Select(c => c.Id).ToList();
        var orderStats = await _context.Orders
            .Where(o => customerIdsFiltered.Contains(o.UserId))
            .GroupBy(o => o.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                OrdersCount = g.Count(),
                TotalSpent = g.Where(o => o.Status == OrderStatus.Delivered).Sum(o => o.Total)
            })
            .ToDictionaryAsync(x => x.UserId, x => x);

        var result = new List<CustomerViewModel>();
        foreach (var user in customers)
        {
            int ordersCount = 0;
            decimal totalSpent = 0;

            if (orderStats.TryGetValue(user.Id, out var stats))
            {
                ordersCount = stats.OrdersCount;
                totalSpent = stats.TotalSpent;
            }

            result.Add(new CustomerViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email!,
                PhoneNumber = user.PhoneNumber,
                IsActive = user.IsActive,
                CreatedAt = user.CreatedAt,
                OrdersCount = ordersCount,
                TotalSpent = totalSpent
            });
        }

        // P1 FIX: إحصائيات حقيقية من DB (كانت تُحسب من الصفحة المعروضة فقط)
        ViewBag.TotalCustomers = customerIds.Count;
        ViewBag.ActiveCustomers = await _context.Users
            .CountAsync(u => customerIds.Contains(u.Id) && u.IsActive);
        ViewBag.NewThisMonth = await _context.Users
            .CountAsync(u => customerIds.Contains(u.Id) && u.CreatedAt >= DateTime.UtcNow.AddDays(-30));

        ViewBag.Search = search;
        ViewBag.ShowInactive = filter;
        ViewBag.CurrentPage = page;
        ViewBag.TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        ViewBag.TotalCount = totalCount;
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> Details(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = "بيانات العميل غير مكتملة";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            TempData["Error"] = "لم يتم العثور على العميل";
            return RedirectToAction(nameof(Index));
        }

        var orders = await _context.Orders
            .Where(o => o.UserId == id)
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        var addresses = await _context.Addresses
            .Where(a => a.UserId == id && !a.IsDeleted)
            .ToListAsync();

        ViewBag.User = user;
        ViewBag.Orders = orders;
        ViewBag.Addresses = addresses;
        ViewBag.TotalSpent = orders
            .Where(o => o.Status == OrderStatus.Delivered)
            .Sum(o => o.Total);
        ViewBag.OrdersCount = orders.Count;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = "بيانات العميل غير مكتملة";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            TempData["Error"] = "لم يتم العثور على العميل";
            return RedirectToAction(nameof(Index));
        }

        if (await _userManager.IsInRoleAsync(user, "Admin"))
        {
            TempData["Error"] = "لا يمكن تعطيل حساب الأدمن";
            return RedirectToAction(nameof(Index));
        }

        user.IsActive = !user.IsActive;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            TempData["Error"] = "تعذر تحديث حالة الحساب";
            return RedirectToAction(nameof(Index));
        }

        if (!user.IsActive)
            await _userManager.UpdateSecurityStampAsync(user);

        TempData["Success"] = user.IsActive ? "تم تفعيل الحساب" : "تم تعطيل الحساب";
        return RedirectToAction(nameof(Index));
    }

    // FIX #13 — Soft Delete بدل Hard Delete لحماية البيانات التاريخية
    // بنعطل الحساب ونخفي البيانات بدل ما نحذفها نهائياً من قاعدة البيانات
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = "بيانات العميل غير مكتملة";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            TempData["Error"] = "لم يتم العثور على العميل";
            return RedirectToAction(nameof(Index));
        }

        if (await _userManager.IsInRoleAsync(user, "Admin"))
        {
            TempData["Error"] = "لا يمكن حذف حساب الأدمن";
            return RedirectToAction(nameof(Index));
        }

        // التحقق من وجود طلبات جارية
        var hasActiveOrders = await _context.Orders
            .AnyAsync(o => o.UserId == id &&
                o.Status != OrderStatus.Delivered &&
                o.Status != OrderStatus.Cancelled);

        if (hasActiveOrders)
        {
            TempData["Error"] = "لا يمكن حذف العميل لديه طلبات جارية";
            return RedirectToAction(nameof(Index));
        }

        // FIX #13 — Soft Delete: تعطيل الحساب وإخفاء البيانات الشخصية
        // بدل الحذف النهائي الذي يكسر الـ Foreign Keys ويفقد التاريخ
        user.IsActive = false;
        user.FirstName = "حساب";
        user.LastName = "محذوف";
        user.PhoneNumber = null;

        // إخفاء الإيميل مع الاحتفاظ بـ ID فريد حتى لا يتعارض مع حسابات أخرى
        var deletedEmail = $"deleted_{user.Id}@deleted.internal";
        user.Email = deletedEmail;
        user.NormalizedEmail = deletedEmail.ToUpperInvariant();

        // منع تسجيل الدخول نهائياً
        user.LockoutEnd = DateTimeOffset.MaxValue;
        user.LockoutEnabled = true;

        // إلغاء كل الـ Sessions الحالية
        await _userManager.UpdateSecurityStampAsync(user);

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            TempData["Error"] = "تعذر حذف الحساب: " + string.Join(", ", updateResult.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = "تم حذف بيانات الحساب بنجاح مع الاحتفاظ بالتاريخ";
        return RedirectToAction(nameof(Index));
    }
}
