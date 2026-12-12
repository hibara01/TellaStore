using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TellaStore.Models.Entities;

/// <summary>
/// محاولة دفع واحدة مرتبطة بطلب. تُنشأ عند إنشاء Paymob Intention،
/// ثم تُحدَّث فقط من callback المُتحقق منه (HMAC).
/// </summary>
public class PaymentTransaction : BaseEntity
{
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    /// <summary>معرّف Paymob Intention الذي أُنشئ لهذه المحاولة.</summary>
    [MaxLength(100)]
    public string? IntentionId { get; set; }

    /// <summary>
    /// مرجعنا الخاص الذي نرسله إلى Paymob كـ special_reference.
    /// الـ callback يعيده في order.merchant_order_id، وبفضله نربط الدفعة بالطلب.
    /// </summary>
    [Required, MaxLength(100)]
    public string SpecialReference { get; set; } = string.Empty;

    /// <summary>معرّف Order لدى Paymob — يصل أول مرة مع الـ callback.</summary>
    [MaxLength(100)]
    public string? ProviderOrderId { get; set; }

    /// <summary>معرّف المعاملة لدى Paymob (obj.id).</summary>
    [MaxLength(100)]
    public string? ProviderTransactionId { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    [Required, MaxLength(3)]
    public string Currency { get; set; } = "EGP";

    public PaymentTransactionStatus Status { get; set; } = PaymentTransactionStatus.Pending;

    [MaxLength(500)]
    public string? FailureReason { get; set; }

    public DateTime? PaidAt { get; set; }
}
