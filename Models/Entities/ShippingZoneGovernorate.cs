using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.Entities;

/// <summary>
/// Phase 1 — ربط محافظة واحدة بمنطقة شحن. المفتاح المركّب (ZoneId, Governorate)
/// والفهرس الفريد على المحافظة يضمنان ألا تنتمي المحافظة لأكثر من منطقة.
/// </summary>
public class ShippingZoneGovernorate
{
    public int ShippingZoneId { get; set; }
    public ShippingZone ShippingZone { get; set; } = null!;

    [Required, MaxLength(100)]
    public string Governorate { get; set; } = string.Empty;
}
