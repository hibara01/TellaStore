using TellaStore.Models.Entities;

namespace TellaStore.Services.Interfaces;

/// <summary>
/// Phase 1 — مصدر إعدادات الشحن (DB-first) مع Cache وإبطال فوري بعد تعديل الأدمن.
/// </summary>
public interface IShippingConfigurationService
{
    /// <summary>يرجع الإعدادات الحالية (من الكاش أو الداتابيز، مع fallback من appsettings).</summary>
    Task<ShippingConfiguration> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>يحفظ تعديلات الأدمن ويبطل الكاش فورًا.</summary>
    Task<ShippingConfiguration> UpdateAsync(
        ShippingConfiguration configuration,
        string? adminUserId,
        CancellationToken cancellationToken = default);

    /// <summary>إبطال الكاش (يُستخدم بعد أي تغيير مباشر خارج الخدمة).</summary>
    void InvalidateCache();
}
