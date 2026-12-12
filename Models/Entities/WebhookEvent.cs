using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.Entities;

/// <summary>
/// سجل Webhook مُتحقق منه — المفتاح الفريد EventKey يضمن معالجة كل حدث مرة واحدة
/// حتى لو أعاد المزوّد إرساله أو وصلت نسختان متزامنتان.
/// لا نحتفظ بالـ payload الكامل حفاظًا على البيانات الشخصية.
/// </summary>
public class WebhookEvent : BaseEntity
{
    [Required, MaxLength(200)]
    public string EventKey { get; set; } = string.Empty;

    [Required, MaxLength(50)]
    public string Provider { get; set; } = "Paymob";

    [MaxLength(50)]
    public string EventType { get; set; } = "TRANSACTION";

    public int? OrderId { get; set; }

    [MaxLength(100)]
    public string? ProviderOrderId { get; set; }

    [MaxLength(100)]
    public string? ProviderTransactionId { get; set; }

    public bool Processed { get; set; }

    [MaxLength(200)]
    public string? ProcessingResult { get; set; }

    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
}
