using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;
using TellaStore.Settings;

namespace TellaStore.Services;

/// <summary>
/// Phase 1 — إعدادات الشحن في الداتابيز أولًا، والـ appsettings fallback فقط.
/// التعديل من لوحة الأدمن لا يحتاج Restart: يُحدَّث الصف ويُبطَل الكاش فورًا.
/// </summary>
public class ShippingConfigurationService : IShippingConfigurationService
{
    private const string CacheKey = "shipping:configuration:v1";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    private readonly ApplicationDbContext _context;
    private readonly IOptions<ShippingSettings> _fallbackSettings;
    private readonly IMemoryCache _cache;

    public ShippingConfigurationService(
        ApplicationDbContext context,
        IOptions<ShippingSettings> fallbackSettings,
        IMemoryCache cache)
    {
        _context = context;
        _fallbackSettings = fallbackSettings;
        _cache = cache;
    }

    public async Task<ShippingConfiguration> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(CacheKey, out ShippingConfiguration? cached) && cached != null)
            return Clone(cached);

        var configuration = await _context.ShippingConfigurations
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == ShippingConfiguration.SingletonId, cancellationToken);

        configuration ??= BuildFallback();

        _cache.Set(CacheKey, Clone(configuration), CacheDuration);
        return configuration;
    }

    public async Task<ShippingConfiguration> UpdateAsync(
        ShippingConfiguration configuration,
        string? adminUserId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _context.ShippingConfigurations
            .FirstOrDefaultAsync(c => c.Id == ShippingConfiguration.SingletonId, cancellationToken);

        if (entity == null)
        {
            entity = new ShippingConfiguration { Id = ShippingConfiguration.SingletonId };
            _context.ShippingConfigurations.Add(entity);
        }

        entity.DefaultCost = Math.Max(0, configuration.DefaultCost);
        entity.FreeShippingThreshold = Math.Max(0, configuration.FreeShippingThreshold);
        entity.DefaultMethodName = string.IsNullOrWhiteSpace(configuration.DefaultMethodName)
            ? _fallbackSettings.Value.DefaultMethodName
            : configuration.DefaultMethodName.Trim();
        entity.DefaultEstimatedDaysMin = Math.Max(0, configuration.DefaultEstimatedDaysMin);
        entity.DefaultEstimatedDaysMax = Math.Max(entity.DefaultEstimatedDaysMin, configuration.DefaultEstimatedDaysMax);
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = adminUserId;

        await _context.SaveChangesAsync(cancellationToken);
        InvalidateCache();

        return Clone(entity);
    }

    public void InvalidateCache() => _cache.Remove(CacheKey);

    private ShippingConfiguration BuildFallback()
    {
        var settings = _fallbackSettings.Value;
        return new ShippingConfiguration
        {
            Id = ShippingConfiguration.SingletonId,
            DefaultCost = settings.DefaultCost,
            FreeShippingThreshold = settings.FreeShippingThreshold,
            DefaultMethodName = string.IsNullOrWhiteSpace(settings.DefaultMethodName)
                ? "توصيل قياسي"
                : settings.DefaultMethodName,
            DefaultEstimatedDaysMin = settings.DefaultEstimatedDaysMin,
            DefaultEstimatedDaysMax = settings.DefaultEstimatedDaysMax,
            UpdatedAt = DateTime.UtcNow
        };
    }

    private static ShippingConfiguration Clone(ShippingConfiguration source) => new()
    {
        Id = source.Id,
        DefaultCost = source.DefaultCost,
        FreeShippingThreshold = source.FreeShippingThreshold,
        DefaultMethodName = source.DefaultMethodName,
        DefaultEstimatedDaysMin = source.DefaultEstimatedDaysMin,
        DefaultEstimatedDaysMax = source.DefaultEstimatedDaysMax,
        UpdatedAt = source.UpdatedAt,
        UpdatedByUserId = source.UpdatedByUserId
    };
}
