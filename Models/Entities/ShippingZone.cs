using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TellaStore.Models.Entities;

/// <summary>
/// Phase 1 — منطقة شحن. المحافظات مرتبطة عبر <see cref="ShippingZoneGovernorate"/>
/// (محافظة واحدة = منطقة واحدة)، والتسعير Flat لكل منطقة.
/// </summary>
public class ShippingZone : BaseEntity
{
    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>تكلفة الشحن النهائية لهذه المنطقة (EGP).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal BaseCost { get; set; }

    public int? EstimatedDaysMin { get; set; }
    public int? EstimatedDaysMax { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>ترتيب العرض في لوحة التحكم.</summary>
    public int SortOrder { get; set; }

    // Navigation
    public ICollection<ShippingZoneGovernorate> Governorates { get; set; }
        = new List<ShippingZoneGovernorate>();

    public ICollection<ShippingMethod> Methods { get; set; } = new List<ShippingMethod>();
}
