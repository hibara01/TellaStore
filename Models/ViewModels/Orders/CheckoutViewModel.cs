using System.ComponentModel.DataAnnotations;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Cart;

namespace TellaStore.Models.ViewModels.Orders;

public class CheckoutViewModel
{
    public int? SelectedAddressId { get; set; }
    public List<Address> SavedAddresses { get; set; } = new();

    [MaxLength(200)]
    public string? NewStreet { get; set; }
    [MaxLength(100)]
    public string? NewCity { get; set; }
    [MaxLength(100)]
    public string? NewGovernorate { get; set; }
    public bool SaveNewAddress { get; set; }

    [Required(ErrorMessage = "رقم الهاتف مطلوب للتواصل معك عند التوصيل")]
    [RegularExpression(@"^01[0125][0-9]{8}$", ErrorMessage = "يرجى إدخال رقم موبايل مصري صحيح (مثال: 01012345678)")]
    public string? Phone { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    // طريقة الشحن المختارة — يتم التحقق منها server-side قبل إنشاء الطلب
    public int? SelectedShippingMethodId { get; set; }

    // طريقة الدفع — الافتراضي COD للحفاظ على السلوك الحالي
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CashOnDelivery;

    public CartViewModel Cart { get; set; } = new();

    // Idempotency Key لمنع الطلبات المكررة (Stripe/Amazon pattern)
    public string? IdempotencyKey { get; set; }
}
