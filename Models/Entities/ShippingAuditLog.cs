using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.Entities;

/// <summary>
/// Phase 1 — سجل تدقيق لكل تعديل على إعدادات/مناطق الشحن.
/// يُستخدم لتتبّع من عدّل ماذا ومتى.
/// </summary>
public class ShippingAuditLog
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string EntityType { get; set; } = string.Empty;

    public int? EntityId { get; set; }

    [Required, MaxLength(50)]
    public string Action { get; set; } = string.Empty;

    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }

    [MaxLength(450)]
    public string? AdminUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
