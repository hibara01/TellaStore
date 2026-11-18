using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TellaStore.Models.Entities;

/// <summary>
/// P4 — طريقة شحن ضمن منطقة معيّنة (مثلاً: "توصيل عادي"/"توصيل سريع").
/// تسمح بتعدد خيارات الشحن لكل منطقة، كلٌ بتكلفته.
/// </summary>
public class ShippingMethod : BaseEntity
{
    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>وصف مختصر يُعرض للعميل (اختياري).</summary>
    [MaxLength(300)]
    public string? Description { get; set; }

    /// <summary>المنطقة التي تنطبق عليها هذه الطريقة.</summary>
    public int? ShippingZoneId { get; set; }
    public ShippingZone? ShippingZone { get; set; }

    /// <summary>
    /// تكلفة هذه الطريقة (EGP). تُضاف لـ BaseCost الخاصة بالمنطقة.
    /// لو كانت الطريقة تعرّف التكلفة الكاملة (Zone == null)، تُستخدم مباشرة.
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal Cost { get; set; }

    /// <summary>المدة التقديرية بالأيام (اختياري، للعرض فقط).</summary>
    public int? EstimatedDaysMin { get; set; }
    public int? EstimatedDaysMax { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}
