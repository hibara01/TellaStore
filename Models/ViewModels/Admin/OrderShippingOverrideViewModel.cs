using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.ViewModels.Admin;

public class OrderShippingOverrideViewModel
{
    [Required]
    public int OrderId { get; set; }

    public int? ShippingMethodId { get; set; }

    [Required(ErrorMessage = "اسم طريقة الشحن مطلوب")]
    [MaxLength(150)]
    public string ShippingMethodName { get; set; } = string.Empty;

    [Range(0, 1_000_000, ErrorMessage = "تكلفة الشحن لا يمكن أن تكون سالبة")]
    public decimal ShippingCost { get; set; }

    [Required(ErrorMessage = "سبب تعديل الشحن مطلوب للتدقيق")]
    [MaxLength(500)]
    public string Reason { get; set; } = string.Empty;
}
