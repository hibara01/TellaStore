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
public class AdminDeliveryController : AdminBaseController
{
    private readonly UserManager<ApplicationUser> _userManager;
    private new readonly ILogger<AdminDeliveryController> _logger;

    public AdminDeliveryController(UserManager<ApplicationUser> userManager, ApplicationDbContext context, IDistributedCache cache, ILogger<AdminDeliveryController> logger) : base(context, cache, logger)
    {
        _userManager = userManager;
        _logger = logger;
    }

    // قائمة المندوبين مع إحصائياتهم
    public async Task<IActionResult> Index(int page = 1)
    {
        const int pageSize = 20;
        var deliveryUsers = await _userManager.GetUsersInRoleAsync("Delivery");
        var deliveryUserIds = deliveryUsers.Select(u => u.Id).ToList();

        // Batch query all assignments for the delivery users to eliminate N+1
        var allAssignments = await _context.DeliveryAssignments
            .Where(a => deliveryUserIds.Contains(a.DeliveryUserId))
            .Include(a => a.Order)
            .ToListAsync();

        var assignmentsMap = allAssignments
            .GroupBy(a => a.DeliveryUserId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var result = new List<DeliveryUserViewModel>();

        foreach (var user in deliveryUsers)
        {
            var assignments = assignmentsMap.TryGetValue(user.Id, out var list)
                ? list
                : new List<DeliveryAssignment>();

            result.Add(new DeliveryUserViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email!,
                PhoneNumber = user.PhoneNumber,
                IsActive = user.IsActive,
                IsAvailable = user.IsAvailable,
                MaxActiveOrders = Math.Max(1, user.MaxActiveOrders),
                ActiveOrderCount = assignments.Count(a =>
                    (a.Status == DeliveryAssignmentStatus.Assigned ||
                     a.Status == DeliveryAssignmentStatus.OnTheWay) &&
                    (a.Order.Status == OrderStatus.Processing ||
                     a.Order.Status == OrderStatus.Shipped)),
                CreatedAt = user.CreatedAt,
                TotalAssigned = assignments.Count,
                TotalDelivered = assignments.Count(a => a.Status == DeliveryAssignmentStatus.Delivered),
                TotalFailed = assignments.Count(a => a.Status == DeliveryAssignmentStatus.Failed),
                TotalRevenue = assignments
                    .Where(a => a.Status == DeliveryAssignmentStatus.Delivered)
                    .Sum(a => a.Order.Total)
            });
        }

        var totalCount = result.Count;
        var pagedResult = result
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        ViewBag.CurrentPage = page;
        ViewBag.TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        ViewBag.TotalCount = totalCount;
        return View(pagedResult);
    }

    // تفاصيل مندوب
    public async Task<IActionResult> Details(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = "بيانات المندوب غير مكتملة";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user == null || !await _userManager.IsInRoleAsync(user, "Delivery"))
        {
            TempData["Error"] = "لم يتم العثور على المندوب";
            return RedirectToAction(nameof(Index));
        }

        var assignments = await _context.DeliveryAssignments
            .Where(a => a.DeliveryUserId == id)
            .Include(a => a.Order).ThenInclude(o => o.User)
            .OrderByDescending(a => a.AssignedAt)
            .ToListAsync();

        ViewBag.User = user;
        return View(assignments);
    }

    // تفعيل / تعطيل مندوب
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = "بيانات المندوب غير مكتملة";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            TempData["Error"] = "لم يتم العثور على المندوب";
            return RedirectToAction(nameof(Index));
        }
        user.IsActive = !user.IsActive;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            TempData["Error"] = "تعذر تحديث حالة المندوب";
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = user.IsActive ? "تم تفعيل المندوب" : "تم تعطيل المندوب";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleAvailability(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = "بيانات المندوب غير مكتملة";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user == null || !await _userManager.IsInRoleAsync(user, "Delivery"))
        {
            TempData["Error"] = "لم يتم العثور على المندوب";
            return RedirectToAction(nameof(Index));
        }

        user.IsAvailable = !user.IsAvailable;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            TempData["Error"] = "تعذر تحديث حالة استقبال الطلبات";
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = user.IsAvailable
            ? "تم تفعيل استقبال الطلبات للمندوب"
            : "تم إيقاف استقبال الطلبات للمندوب";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateDispatchSettings(string id, bool isAvailable, int maxActiveOrders)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = "بيانات المندوب غير مكتملة";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user == null || !await _userManager.IsInRoleAsync(user, "Delivery"))
        {
            TempData["Error"] = "لم يتم العثور على المندوب";
            return RedirectToAction(nameof(Index));
        }

        if (maxActiveOrders < 1 || maxActiveOrders > 20)
        {
            TempData["Error"] = "الحد الأقصى للطلبات النشطة يجب أن يكون بين 1 و20";
            return RedirectToAction(nameof(Details), new { id });
        }

        user.IsAvailable = isAvailable;
        user.MaxActiveOrders = maxActiveOrders;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            TempData["Error"] = "تعذر حفظ إعدادات التوزيع";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "تم حفظ إعدادات التوزيع";
        return RedirectToAction(nameof(Details), new { id });
    }

    // إضافة مندوب جديد (تعيين دور Delivery لعميل موجود)
    [HttpGet]
    public IActionResult Create() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["Error"] = "أدخل بريد المستخدم أولاً";
            return RedirectToAction(nameof(Create));
        }

        var user = await _userManager.FindByEmailAsync(email);
        if (user == null)
        {
            TempData["Error"] = "المستخدم غير موجود";
            return RedirectToAction(nameof(Create));
        }
        if (await _userManager.IsInRoleAsync(user, "Admin"))
        {
            TempData["Error"] = "لا يمكن تعيين الأدمن كمندوب";
            return RedirectToAction(nameof(Create));
        }
        if (!await _userManager.IsInRoleAsync(user, "Delivery"))
        {
            if (await _userManager.IsInRoleAsync(user, "Customer"))
            {
                var removeResult = await _userManager.RemoveFromRoleAsync(user, "Customer");
                if (!removeResult.Succeeded)
                {
                    TempData["Error"] = "تعذر تحديث دور المستخدم";
                    return RedirectToAction(nameof(Create));
                }
            }

            var addResult = await _userManager.AddToRoleAsync(user, "Delivery");
            if (!addResult.Succeeded)
            {
                TempData["Error"] = "تعذر تعيين المستخدم كمندوب";
                return RedirectToAction(nameof(Create));
            }
        }
        TempData["Success"] = $"تم تعيين {user.FullName} كمندوب توصيل";
        return RedirectToAction(nameof(Index));
    }

    // إزالة دور المندوب (إرجاعه عميل)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveDeliveryRole(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = "بيانات المندوب غير مكتملة";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            TempData["Error"] = "لم يتم العثور على المندوب";
            return RedirectToAction(nameof(Index));
        }

        var removeResult = await _userManager.RemoveFromRoleAsync(user, "Delivery");
        if (!removeResult.Succeeded)
        {
            TempData["Error"] = "تعذر إزالة دور التوصيل";
            return RedirectToAction(nameof(Index));
        }

        if (!await _userManager.IsInRoleAsync(user, "Customer"))
        {
            var addResult = await _userManager.AddToRoleAsync(user, "Customer");
            if (!addResult.Succeeded)
            {
                TempData["Error"] = "تمت إزالة دور التوصيل، لكن تعذر إرجاع المستخدم كعميل";
                return RedirectToAction(nameof(Index));
            }
        }

        TempData["Success"] = "تم إزالة دور التوصيل من المندوب";
        return RedirectToAction(nameof(Index));
    }
}
