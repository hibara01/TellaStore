using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Shipping;

namespace TellaStore.Services;

/// <summary>
/// Phase 1/2 — حساب الشحن حسب المحافظة وطريقة الشحن.
/// المصدر: ShippingZoneGovernorates + ShippingMethods + ShippingConfiguration (DB-first).
/// منطق المطابقة:
///   1) اقرأ إعدادات الشحن (Cache + DB + fallback).
///   2) ابحث عن المنطقة النشطة التي تحتوي المحافظة (بعد تطبيع عربي).
///   3) طرق الشحن الخاصة بالمنطقة تُضاف تكلفتها إلى BaseCost، والطرق العامة تستخدم Cost مباشرة.
///   4) لو مفيش طرق نشطة، نرجع خيارًا افتراضيًا واحدًا بسعر المنطقة/الإعدادات.
///   5) عتبة الشحن المجاني تُقارن بالمبلغ بعد الخصم.
/// </summary>
public class ShippingService : IShippingService
{
    private readonly ApplicationDbContext _context;
    private readonly IShippingConfigurationService _configurationService;
    private readonly ILogger<ShippingService> _logger;

    public ShippingService(
        ApplicationDbContext context,
        IShippingConfigurationService configurationService,
        ILogger<ShippingService> logger)
    {
        _context = context;
        _configurationService = configurationService;
        _logger = logger;
    }

    public async Task<ShippingQuote> CalculateShippingAsync(
        string? governorate,
        decimal amountAfterDiscount)
    {
        var methods = await GetAvailableMethodsAsync(governorate, amountAfterDiscount);
        var selected = methods.FirstOrDefault();

        if (selected == null)
        {
            var configuration = await _configurationService.GetAsync();
            return BuildFallbackQuote(configuration);
        }

        return new ShippingQuote(
            selected.Cost,
            selected.IsFree ? "شحن مجاني" : selected.Name,
            selected.EstimatedDaysMin,
            selected.EstimatedDaysMax,
            selected.Id,
            selected.Description,
            selected.IsFree);
    }

    public async Task<IReadOnlyList<ShippingMethodOption>> GetAvailableMethodsAsync(
        string? governorate,
        decimal amountAfterDiscount)
    {
        var configuration = await _configurationService.GetAsync();
        var normalizedGov = EgyptGovernorates.Normalize(governorate);
        var isFree = configuration.FreeShippingThreshold > 0
            && amountAfterDiscount >= configuration.FreeShippingThreshold;

        if (string.IsNullOrEmpty(normalizedGov))
            return new[] { BuildFallbackOption(configuration, isFree) };

        try
        {
            var governorates = await _context.ShippingZoneGovernorates
                .AsNoTracking()
                .Include(g => g.ShippingZone)
                .Where(g => g.ShippingZone.IsActive)
                .ToListAsync();

            var match = governorates.FirstOrDefault(g =>
                string.Equals(
                    EgyptGovernorates.Normalize(g.Governorate),
                    normalizedGov,
                    StringComparison.OrdinalIgnoreCase));

            if (match == null)
            {
                _logger.LogWarning(
                    "No active shipping zone found for governorate '{Governorate}'; using default shipping methods.",
                    governorate);
                return new[] { BuildFallbackOption(configuration, isFree) };
            }

            var zone = match.ShippingZone;
            var zoneMin = zone.EstimatedDaysMin ?? configuration.DefaultEstimatedDaysMin;
            var zoneMax = zone.EstimatedDaysMax ?? configuration.DefaultEstimatedDaysMax;

            var zoneMethods = await _context.ShippingMethods
                .AsNoTracking()
                .Where(m => m.IsActive && m.ShippingZoneId == zone.Id)
                .OrderBy(m => m.SortOrder)
                .ThenBy(m => m.Id)
                .ToListAsync();

            var methods = zoneMethods.Count > 0
                ? zoneMethods
                : await _context.ShippingMethods
                    .AsNoTracking()
                    .Where(m => m.IsActive && m.ShippingZoneId == null)
                    .OrderBy(m => m.SortOrder)
                    .ThenBy(m => m.Id)
                    .ToListAsync();

            if (methods.Count == 0)
                return new[] { BuildZoneFallbackOption(configuration, zone, zoneMin, zoneMax, isFree) };

            return methods.Select(method =>
            {
                var cost = method.ShippingZoneId.HasValue
                    ? zone.BaseCost + method.Cost
                    : method.Cost;

                return new ShippingMethodOption(
                    method.Id,
                    method.Name,
                    method.Description,
                    isFree ? 0m : Math.Max(0, cost),
                    method.EstimatedDaysMin ?? zoneMin,
                    method.EstimatedDaysMax ?? zoneMax,
                    isFree);
            }).ToList();
        }
        catch (Exception ex)
        {
            // جدول الشحن قد لا يكون مُهاجرًا بعد — لا نكسر الـ Checkout، نعتمد على fallback.
            _logger.LogWarning(ex,
                "Shipping lookup failed for governorate '{Governorate}'; using default cost.",
                governorate);
        }

        return new[] { BuildFallbackOption(configuration, isFree) };
    }

    private static ShippingQuote BuildFallbackQuote(
        ShippingConfiguration configuration) => new(
        Math.Max(0, configuration.DefaultCost),
        configuration.DefaultMethodName,
        configuration.DefaultEstimatedDaysMin,
        configuration.DefaultEstimatedDaysMax,
        IsFree: Math.Max(0, configuration.DefaultCost) == 0);

    private static ShippingMethodOption BuildFallbackOption(
        ShippingConfiguration configuration,
        bool isFree) => new(
        Id: null,
        configuration.DefaultMethodName,
        Description: null,
        isFree ? 0m : Math.Max(0, configuration.DefaultCost),
        configuration.DefaultEstimatedDaysMin,
        configuration.DefaultEstimatedDaysMax,
        IsFree: isFree,
        IsFallback: true);

    private static ShippingMethodOption BuildZoneFallbackOption(
        ShippingConfiguration configuration,
        ShippingZone zone,
        int? estimatedDaysMin,
        int? estimatedDaysMax,
        bool isFree) => new(
        Id: null,
        configuration.DefaultMethodName,
        Description: null,
        isFree ? 0m : Math.Max(0, zone.BaseCost),
        estimatedDaysMin,
        estimatedDaysMax,
        IsFree: isFree,
        IsFallback: true);
}
