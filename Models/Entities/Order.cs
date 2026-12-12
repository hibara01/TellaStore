using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TellaStore.Models.Entities;

public class Order : BaseEntity
{
    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    // IMPORTANT: Shipping address is COPIED at order time
    // This ensures past orders are not affected by future address changes
    [Required, MaxLength(200)]
    public string ShippingStreet { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string ShippingCity { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string ShippingGovernorate { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? ShippingNotes { get; set; }

    [MaxLength(20)]
    public string? CustomerPhone { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal SubTotal { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal DiscountAmount { get; set; } = 0;

    [MaxLength(50)]
    public string? CouponCode { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal CouponDiscountAmount { get; set; } = 0;

    // ── P4: Shipping & Tax ─────────────────────────────────────────────────────
    // أعمدة قابلة للـ null للتوافق مع الطلبات القديمة (قبل Phase 4). الطلبات الجديدة
    // تُملأ دائمًا (بقيمة 0 على الأقل). الـ Total الآن = SubTotal - Discount + ShippingCost + TaxAmount.
    [Column(TypeName = "decimal(18,2)")]
    public decimal? ShippingCost { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal? TaxAmount { get; set; }

    /// <summary>نسبة الضريبة المطبّقة وقت الطلب (%) — للأرشفة حتى لو تغيّرت لاحقًا.</summary>
    [Column(TypeName = "decimal(5,2)")]
    public decimal? TaxRateApplied { get; set; }

    /// <summary>طريقة الشحن المختارة (نص حر للأرشفة، لا FK صلب).</summary>
    [MaxLength(150)]
    public string? ShippingMethodName { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Total { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    // ── الدفع ──────────────────────────────────────────────────────────────────
    // الافتراضي COD حتى تبقى الطلبات القديمة والمسارات الحالية كما هي.
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CashOnDelivery;

    /// <summary>هل تم تأكيد دفع الطلب؟ لا يُضبط إلا من callback Paymob المُتحقق منه.</summary>
    public bool IsPaid { get; set; } = false;

    /// <summary>مرجع Paymob (Intention ID عند الإنشاء، ثم Order ID بعد الـ callback).</summary>
    [MaxLength(100)]
    public string? PaymobOrderId { get; set; }

    public DateTime? PaidAt { get; set; }

    // P1 FIX: مفتاح Idempotency مُرسَل من صفحة الـCheckout — قيد فريد (User+Key)
    // على مستوى قاعدة البيانات يمنع إنشاء طلبين لنفس الضغطة حتى تحت التزامن.
    [MaxLength(64)]
    public string? IdempotencyKey { get; set; }

    // كود التسليم — يظهر للعميل ويدخله المندوب لتأكيد التسليم.
    // الطول الافتراضي 4 (AppSettings.DeliveryCodeLength، الحد الأقصى 8).
    [MaxLength(8)]
    public string? DeliveryCode { get; set; }
    public bool IsCodeVerified { get; set; } = false;

    [MaxLength(500)]
    public string? AdminNotes { get; set; }

    // Navigation
    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    public DeliveryAssignment? DeliveryAssignment { get; set; }
    public ICollection<OrderStatusHistory> StatusHistory { get; set; } = new List<OrderStatusHistory>();
    public ICollection<PaymentTransaction> PaymentTransactions { get; set; } = new List<PaymentTransaction>();
}
