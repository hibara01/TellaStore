using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TellaStore.Models.Entities;

/// <summary>
/// Phase 1 — إعدادات الشحن العامة (صف واحد Id = 1).
/// تُدار من لوحة الأدمن، ويُستخدم <see cref="Settings.ShippingSettings"/> كـ fallback فقط
/// عند عدم وجود الصف في قاعدة البيانات.
/// </summary>
public class ShippingConfiguration
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    /// <summary>تكلفة الشحن الافتراضية عند عدم وجود Zone مطابقة (EGP).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal DefaultCost { get; set; }

    /// <summary>عتبة الشحن المجاني بعد الخصم (0 = معطّل).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal FreeShippingThreshold { get; set; }

    [Required, MaxLength(100)]
    public string DefaultMethodName { get; set; } = string.Empty;

    public int DefaultEstimatedDaysMin { get; set; }
    public int DefaultEstimatedDaysMax { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [MaxLength(450)]
    public string? UpdatedByUserId { get; set; }
}
