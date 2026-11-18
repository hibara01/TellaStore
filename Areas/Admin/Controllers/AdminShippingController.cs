using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Shipping;

namespace TellaStore.Areas.Admin.Controllers;

/// <summary>
/// Phase 1 — إدارة الشحن: المناطق، المحافظات، الأسعار، ETA، والشحن المجاني.
/// كل القيم DB-first وتظهر فورًا بعد الحفظ بدون Restart.
/// </summary>
public class AdminShippingController : AdminBaseController
{
    private readonly IShippingService _shippingService;
    private readonly IShippingConfigurationService _configurationService;
    private new readonly ILogger<AdminShippingController> _logger;

    public AdminShippingController(
        ApplicationDbContext context,
        IDistributedCache cache,
        ILogger<AdminShippingController> logger,
        IShippingService shippingService,
        IShippingConfigurationService configurationService)
        : base(context, cache, logger)
    {
        _shippingService = shippingService;
        _configurationService = configurationService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var zones = await _context.ShippingZones
            .AsNoTracking()
            .Include(z => z.Governorates)
            .OrderBy(z => z.SortOrder)
            .ThenBy(z => z.Id)
            .ToListAsync();

        var configuration = await _configurationService.GetAsync();
        var recentAudit = await _context.ShippingAuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Take(10)
            .ToListAsync();

        var auditUserIds = recentAudit
            .Where(a => !string.IsNullOrWhiteSpace(a.AdminUserId))
            .Select(a => a.AdminUserId!)
            .Distinct()
            .ToList();

        ViewBag.Settings = configuration;
        ViewBag.RecentAudit = recentAudit;
        ViewBag.AdminNames = auditUserIds.Count == 0
            ? new Dictionary<string, string>()
            : await _context.Users
                .AsNoTracking()
                .Where(u => auditUserIds.Contains(u.Id))
                .ToDictionaryAsync(
                    u => u.Id,
                    u => string.IsNullOrWhiteSpace(u.FullName) ? (u.Email ?? u.Id) : u.FullName);
        ViewBag.Governorates = EgyptGovernorates.All;

        return View(zones.Select(ToViewModel).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Settings()
    {
        var configuration = await _configurationService.GetAsync();
        return View(ToSettingsViewModel(configuration));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(ShippingSettingsViewModel model)
    {
        if (model.DefaultEstimatedDaysMin > model.DefaultEstimatedDaysMax)
            ModelState.AddModelError(nameof(model.DefaultEstimatedDaysMax),
                "أقصى مدة توصيل يجب أن تكون أكبر من أو تساوي أقل مدة");

        if (!ModelState.IsValid)
            return View(model);

        var oldConfiguration = await _configurationService.GetAsync();

        var updated = await _configurationService.UpdateAsync(new ShippingConfiguration
        {
            DefaultCost = model.DefaultCost,
            FreeShippingThreshold = model.FreeShippingThreshold,
            DefaultMethodName = model.DefaultMethodName,
            DefaultEstimatedDaysMin = model.DefaultEstimatedDaysMin,
            DefaultEstimatedDaysMax = model.DefaultEstimatedDaysMax
        }, CurrentUserId);

        await LogAuditAsync(
            "ShippingConfiguration",
            ShippingConfiguration.SingletonId,
            "Update",
            ToAuditValues(oldConfiguration),
            ToAuditValues(updated));

        _logger.LogInformation("Shipping configuration updated by admin {AdminUserId}.", CurrentUserId);
        TempData["Success"] = "تم حفظ إعدادات الشحن وتطبيقها فورًا.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> CreateZone()
    {
        var nextSortOrder = await _context.ShippingZones
            .IgnoreQueryFilters()
            .Select(z => (int?)z.SortOrder)
            .MaxAsync() ?? -1;

        return View(new ShippingZoneViewModel
        {
            IsActive = true,
            SortOrder = nextSortOrder + 1,
            EstimatedDaysMin = 2,
            EstimatedDaysMax = 5
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateZone(ShippingZoneViewModel model)
    {
        await ValidateZoneAsync(model, excludeZoneId: null);

        if (!ModelState.IsValid)
            return View(model);

        var zone = new ShippingZone
        {
            Name = model.Name.Trim(),
            BaseCost = model.BaseCost,
            EstimatedDaysMin = model.EstimatedDaysMin,
            EstimatedDaysMax = model.EstimatedDaysMax,
            IsActive = model.IsActive,
            SortOrder = model.SortOrder,
            Governorates = model.SelectedGovernorates
                .Select(g => new ShippingZoneGovernorate { Governorate = g })
                .ToList()
        };

        _context.ShippingZones.Add(zone);
        await _context.SaveChangesAsync();

        // كل منطقة جديدة تبدأ بطريقة شحن قياسية قابلة للتعديل، بدون تغيير سعرها.
        var configuration = await _configurationService.GetAsync();
        _context.ShippingMethods.Add(new ShippingMethod
        {
            ShippingZoneId = zone.Id,
            Name = configuration.DefaultMethodName,
            Cost = 0m,
            EstimatedDaysMin = zone.EstimatedDaysMin,
            EstimatedDaysMax = zone.EstimatedDaysMax,
            IsActive = true,
            SortOrder = 0
        });
        await _context.SaveChangesAsync();

        await LogAuditAsync("ShippingZone", zone.Id, "Create", null, ToAuditValues(zone));

        _logger.LogInformation("Shipping zone {ZoneId} created by admin {AdminUserId}.", zone.Id, CurrentUserId);
        TempData["Success"] = "تمت إضافة منطقة الشحن بنجاح.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> EditZone(int id)
    {
        var zone = await _context.ShippingZones
            .AsNoTracking()
            .Include(z => z.Governorates)
            .FirstOrDefaultAsync(z => z.Id == id);

        if (zone == null) return NotFound();

        return View(ToViewModel(zone));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditZone(int id, ShippingZoneViewModel model)
    {
        var zone = await _context.ShippingZones
            .Include(z => z.Governorates)
            .FirstOrDefaultAsync(z => z.Id == id);

        if (zone == null) return NotFound();

        await ValidateZoneAsync(model, excludeZoneId: id);

        if (!ModelState.IsValid)
            return View(model);

        var oldValues = ToAuditValues(zone);

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            // حذف الروابط القديمة أولًا حتى لا يصطدم الفهرس الفريد عند نقل محافظة بين منطقتين.
            _context.ShippingZoneGovernorates.RemoveRange(zone.Governorates);
            await _context.SaveChangesAsync();

            zone.Name = model.Name.Trim();
            zone.BaseCost = model.BaseCost;
            zone.EstimatedDaysMin = model.EstimatedDaysMin;
            zone.EstimatedDaysMax = model.EstimatedDaysMax;
            zone.IsActive = model.IsActive;
            zone.SortOrder = model.SortOrder;
            zone.Governorates = model.SelectedGovernorates
                .Select(g => new ShippingZoneGovernorate { Governorate = g })
                .ToList();

            await _context.SaveChangesAsync();

            await LogAuditAsync("ShippingZone", zone.Id, "Update", oldValues, ToAuditValues(zone));
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Shipping zone {ZoneId} updated by admin {AdminUserId}.", zone.Id, CurrentUserId);
        TempData["Success"] = "تم تحديث منطقة الشحن بنجاح.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleZone(int id)
    {
        var zone = await _context.ShippingZones
            .Include(z => z.Governorates)
            .FirstOrDefaultAsync(z => z.Id == id);

        if (zone == null) return NotFound();

        var oldValues = ToAuditValues(zone);
        zone.IsActive = !zone.IsActive;
        await _context.SaveChangesAsync();

        await LogAuditAsync("ShippingZone", zone.Id, "Toggle", oldValues, ToAuditValues(zone));

        _logger.LogInformation("Shipping zone {ZoneId} set to active={IsActive} by admin {AdminUserId}.",
            zone.Id, zone.IsActive, CurrentUserId);
        TempData["Success"] = zone.IsActive
            ? "تم تفعيل منطقة الشحن."
            : "تم تعطيل منطقة الشحن — لن تُستخدم في حساب الشحن.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Methods(int? zoneId)
    {
        var methods = await _context.ShippingMethods
            .AsNoTracking()
            .Include(m => m.ShippingZone)
            .Where(m => !zoneId.HasValue || m.ShippingZoneId == zoneId.Value)
            .ToListAsync();

        ViewBag.Zones = await GetZoneOptionsAsync();
        ViewBag.SelectedZoneId = zoneId;

        return View(methods
            .OrderBy(m => m.ShippingZone?.SortOrder ?? int.MaxValue)
            .ThenBy(m => m.SortOrder)
            .ThenBy(m => m.Id)
            .Select(ToMethodViewModel)
            .ToList());
    }

    [HttpGet]
    public async Task<IActionResult> CreateMethod(int? zoneId)
    {
        var zones = await GetZoneOptionsAsync();
        if (zones.Count == 0)
        {
            TempData["Error"] = "أضف منطقة شحن أولًا قبل إضافة طرق الشحن.";
            return RedirectToAction(nameof(CreateZone));
        }

        var selectedZone = zones.FirstOrDefault(z => z.Id == zoneId) ?? zones[0];
        var zone = await _context.ShippingZones
            .AsNoTracking()
            .FirstOrDefaultAsync(z => z.Id == selectedZone.Id);

        var nextSortOrder = await _context.ShippingMethods
            .IgnoreQueryFilters()
            .Where(m => m.ShippingZoneId == selectedZone.Id)
            .Select(m => (int?)m.SortOrder)
            .MaxAsync() ?? -1;

        return View(new ShippingMethodFormViewModel
        {
            ShippingZoneId = selectedZone.Id,
            IsActive = true,
            SortOrder = nextSortOrder + 1,
            EstimatedDaysMin = zone?.EstimatedDaysMin ?? 2,
            EstimatedDaysMax = zone?.EstimatedDaysMax ?? 5,
            AvailableZones = zones
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateMethod(ShippingMethodFormViewModel model)
    {
        await PopulateMethodFormAsync(model);
        await ValidateMethodAsync(model, excludeMethodId: null);

        if (!ModelState.IsValid)
            return View(model);

        var method = new ShippingMethod
        {
            ShippingZoneId = model.ShippingZoneId,
            Name = model.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
            Cost = model.Cost,
            EstimatedDaysMin = model.EstimatedDaysMin,
            EstimatedDaysMax = model.EstimatedDaysMax,
            IsActive = model.IsActive,
            SortOrder = model.SortOrder
        };

        _context.ShippingMethods.Add(method);
        await _context.SaveChangesAsync();

        await LogAuditAsync("ShippingMethod", method.Id, "Create", null, ToAuditValues(method));

        _logger.LogInformation("Shipping method {MethodId} created by admin {AdminUserId}.",
            method.Id, CurrentUserId);
        TempData["Success"] = "تمت إضافة طريقة الشحن بنجاح.";
        return RedirectToAction(nameof(Methods), new { zoneId = method.ShippingZoneId });
    }

    [HttpGet]
    public async Task<IActionResult> EditMethod(int id)
    {
        var method = await _context.ShippingMethods
            .AsNoTracking()
            .Include(m => m.ShippingZone)
            .FirstOrDefaultAsync(m => m.Id == id);

        if (method == null) return NotFound();

        return View(ToMethodFormViewModel(method, await GetZoneOptionsAsync()));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditMethod(int id, ShippingMethodFormViewModel model)
    {
        var method = await _context.ShippingMethods
            .FirstOrDefaultAsync(m => m.Id == id);

        if (method == null) return NotFound();

        await PopulateMethodFormAsync(model);
        await ValidateMethodAsync(model, excludeMethodId: id);

        if (!ModelState.IsValid)
            return View(model);

        var oldValues = ToAuditValues(method);

        method.ShippingZoneId = model.ShippingZoneId;
        method.Name = model.Name.Trim();
        method.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        method.Cost = model.Cost;
        method.EstimatedDaysMin = model.EstimatedDaysMin;
        method.EstimatedDaysMax = model.EstimatedDaysMax;
        method.IsActive = model.IsActive;
        method.SortOrder = model.SortOrder;
        method.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        await LogAuditAsync("ShippingMethod", method.Id, "Update", oldValues, ToAuditValues(method));

        _logger.LogInformation("Shipping method {MethodId} updated by admin {AdminUserId}.",
            method.Id, CurrentUserId);
        TempData["Success"] = "تم تحديث طريقة الشحن بنجاح.";
        return RedirectToAction(nameof(Methods), new { zoneId = method.ShippingZoneId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleMethod(int id)
    {
        var method = await _context.ShippingMethods
            .FirstOrDefaultAsync(m => m.Id == id);

        if (method == null) return NotFound();

        var oldValues = ToAuditValues(method);
        method.IsActive = !method.IsActive;
        method.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        await LogAuditAsync("ShippingMethod", method.Id, "Toggle", oldValues, ToAuditValues(method));

        TempData["Success"] = method.IsActive
            ? "تم تفعيل طريقة الشحن."
            : "تم تعطيل طريقة الشحن — لن تظهر للعملاء.";
        return RedirectToAction(nameof(Methods), new { zoneId = method.ShippingZoneId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMethod(int id)
    {
        var method = await _context.ShippingMethods
            .FirstOrDefaultAsync(m => m.Id == id);

        if (method == null) return NotFound();

        var oldValues = ToAuditValues(method);
        method.IsDeleted = true;
        method.IsActive = false;
        method.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        await LogAuditAsync("ShippingMethod", method.Id, "Delete", oldValues, ToAuditValues(method));

        TempData["Success"] = "تم حذف طريقة الشحن.";
        return RedirectToAction(nameof(Methods), new { zoneId = method.ShippingZoneId });
    }

    [HttpGet]
    public async Task<IActionResult> Preview(string? governorate, decimal amountAfterDiscount = 0)
    {
        var quote = await _shippingService.CalculateShippingAsync(governorate, amountAfterDiscount);
        return Json(new
        {
            success = true,
            governorate,
            amountAfterDiscount,
            cost = quote.Cost,
            methodName = quote.MethodName,
            estimatedDaysMin = quote.EstimatedDaysMin,
            estimatedDaysMax = quote.EstimatedDaysMax
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Preview(ShippingPreviewViewModel model)
    {
        if (!ModelState.IsValid)
            return Json(new { success = false, message = "بيانات المعاينة غير صالحة." });

        var quote = await _shippingService.CalculateShippingAsync(
            model.Governorate, model.AmountAfterDiscount);

        return Json(new
        {
            success = true,
            governorate = model.Governorate,
            amountAfterDiscount = model.AmountAfterDiscount,
            cost = quote.Cost,
            methodName = quote.MethodName,
            estimatedDaysMin = quote.EstimatedDaysMin,
            estimatedDaysMax = quote.EstimatedDaysMax
        });
    }

    private async Task ValidateZoneAsync(ShippingZoneViewModel model, int? excludeZoneId)
    {
        model.SelectedGovernorates = (model.SelectedGovernorates ?? new List<string>())
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Select(g => EgyptGovernorates.TryGetCanonical(g) ?? g.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (model.SelectedGovernorates.Count == 0)
            ModelState.AddModelError(nameof(model.SelectedGovernorates),
                "يجب اختيار محافظة واحدة على الأقل لهذه المنطقة.");

        var unknown = model.SelectedGovernorates
            .Where(g => !EgyptGovernorates.IsValid(g))
            .ToList();

        if (unknown.Count > 0)
            ModelState.AddModelError(nameof(model.SelectedGovernorates),
                $"محافظات غير معروفة: {string.Join("، ", unknown)}");

        if (model.EstimatedDaysMin.HasValue && model.EstimatedDaysMax.HasValue
            && model.EstimatedDaysMin > model.EstimatedDaysMax)
        {
            ModelState.AddModelError(nameof(model.EstimatedDaysMax),
                "أقصى مدة توصيل يجب أن تكون أكبر من أو تساوي أقل مدة");
        }

        var assignedElsewhere = await _context.ShippingZoneGovernorates
            .AsNoTracking()
            .Where(g => !excludeZoneId.HasValue || g.ShippingZoneId != excludeZoneId.Value)
            .Select(g => g.Governorate)
            .ToListAsync();

        var normalizedAssigned = assignedElsewhere
            .Select(EgyptGovernorates.Normalize)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var governorate in model.SelectedGovernorates)
        {
            if (normalizedAssigned.Contains(EgyptGovernorates.Normalize(governorate)))
            {
                ModelState.AddModelError(nameof(model.SelectedGovernorates),
                    $"المحافظة «{governorate}» مرتبطة بالفعل بمنطقة شحن أخرى.");
            }
        }
    }

    private async Task<List<ShippingZoneOption>> GetZoneOptionsAsync() =>
        await _context.ShippingZones
            .AsNoTracking()
            .OrderBy(z => z.SortOrder)
            .ThenBy(z => z.Id)
            .Select(z => new ShippingZoneOption(z.Id, z.Name))
            .ToListAsync();

    private async Task PopulateMethodFormAsync(ShippingMethodFormViewModel model)
    {
        model.AvailableZones = await GetZoneOptionsAsync();
    }

    private async Task ValidateMethodAsync(ShippingMethodFormViewModel model, int? excludeMethodId)
    {
        if (model.ShippingZoneId.HasValue)
        {
            var zoneExists = await _context.ShippingZones
                .AsNoTracking()
                .AnyAsync(z => z.Id == model.ShippingZoneId.Value);

            if (!zoneExists)
                ModelState.AddModelError(nameof(model.ShippingZoneId), "منطقة الشحن غير موجودة.");
        }

        if (model.EstimatedDaysMin.HasValue && model.EstimatedDaysMax.HasValue
            && model.EstimatedDaysMin > model.EstimatedDaysMax)
        {
            ModelState.AddModelError(nameof(model.EstimatedDaysMax),
                "أقصى مدة توصيل يجب أن تكون أكبر من أو تساوي أقل مدة");
        }

        if (!string.IsNullOrWhiteSpace(model.Name) && model.ShippingZoneId.HasValue)
        {
            var normalizedName = model.Name.Trim();
            var duplicateExists = await _context.ShippingMethods
                .AsNoTracking()
                .AnyAsync(m => m.ShippingZoneId == model.ShippingZoneId.Value
                    && m.Name == normalizedName
                    && (!excludeMethodId.HasValue || m.Id != excludeMethodId.Value));

            if (duplicateExists)
                ModelState.AddModelError(nameof(model.Name),
                    "توجد طريقة شحن بنفس الاسم في هذه المنطقة.");
        }
    }

    private string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task LogAuditAsync(
        string entityType,
        int? entityId,
        string action,
        object? oldValues,
        object? newValues)
    {
        _context.ShippingAuditLogs.Add(new ShippingAuditLog
        {
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            OldValuesJson = oldValues == null ? null : JsonSerializer.Serialize(oldValues),
            NewValuesJson = newValues == null ? null : JsonSerializer.Serialize(newValues),
            AdminUserId = CurrentUserId,
            CreatedAt = DateTime.UtcNow
        });

        await _context.SaveChangesAsync();
    }

    private static ShippingZoneViewModel ToViewModel(ShippingZone zone) => new()
    {
        Id = zone.Id,
        Name = zone.Name,
        BaseCost = zone.BaseCost,
        EstimatedDaysMin = zone.EstimatedDaysMin,
        EstimatedDaysMax = zone.EstimatedDaysMax,
        IsActive = zone.IsActive,
        SortOrder = zone.SortOrder,
        SelectedGovernorates = zone.Governorates
            .Select(g => g.Governorate)
            .OrderBy(g => g)
            .ToList()
    };

    private static ShippingMethodViewModel ToMethodViewModel(ShippingMethod method) => new()
    {
        Id = method.Id,
        ShippingZoneId = method.ShippingZoneId,
        ZoneName = method.ShippingZone?.Name ?? "—",
        Name = method.Name,
        Description = method.Description,
        Cost = method.Cost,
        EstimatedDaysMin = method.EstimatedDaysMin,
        EstimatedDaysMax = method.EstimatedDaysMax,
        IsActive = method.IsActive,
        SortOrder = method.SortOrder
    };

    private static ShippingMethodFormViewModel ToMethodFormViewModel(
        ShippingMethod method,
        IReadOnlyList<ShippingZoneOption> zones) => new()
    {
        Id = method.Id,
        ShippingZoneId = method.ShippingZoneId,
        Name = method.Name,
        Description = method.Description,
        Cost = method.Cost,
        EstimatedDaysMin = method.EstimatedDaysMin,
        EstimatedDaysMax = method.EstimatedDaysMax,
        IsActive = method.IsActive,
        SortOrder = method.SortOrder,
        AvailableZones = zones
    };

    private static object ToAuditValues(ShippingMethod method) => new
    {
        method.ShippingZoneId,
        ZoneName = method.ShippingZone?.Name,
        method.Name,
        method.Description,
        method.Cost,
        method.EstimatedDaysMin,
        method.EstimatedDaysMax,
        method.IsActive,
        method.SortOrder,
        method.IsDeleted
    };

    private static ShippingSettingsViewModel ToSettingsViewModel(ShippingConfiguration configuration) => new()
    {
        DefaultCost = configuration.DefaultCost,
        FreeShippingThreshold = configuration.FreeShippingThreshold,
        DefaultMethodName = configuration.DefaultMethodName,
        DefaultEstimatedDaysMin = configuration.DefaultEstimatedDaysMin,
        DefaultEstimatedDaysMax = configuration.DefaultEstimatedDaysMax,
        UpdatedAt = configuration.UpdatedAt,
        UpdatedByUserId = configuration.UpdatedByUserId
    };

    private static object ToAuditValues(ShippingZone zone) => new
    {
        zone.Name,
        zone.BaseCost,
        zone.EstimatedDaysMin,
        zone.EstimatedDaysMax,
        zone.IsActive,
        zone.SortOrder,
        Governorates = zone.Governorates.Select(g => g.Governorate).OrderBy(g => g).ToArray()
    };

    private static object ToAuditValues(ShippingConfiguration configuration) => new
    {
        configuration.DefaultCost,
        configuration.FreeShippingThreshold,
        configuration.DefaultMethodName,
        configuration.DefaultEstimatedDaysMin,
        configuration.DefaultEstimatedDaysMax
    };
}
