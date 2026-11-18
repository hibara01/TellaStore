using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.ViewModels.Admin;

public class ShippingSettingsViewModel
{
    [Range(0, 1_000_000, ErrorMessage = "التكلفة الافتراضية لا يمكن أن تكون سالبة")]
    public decimal DefaultCost { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "عتبة الشحن المجاني لا يمكن أن تكون سالبة")]
    public decimal FreeShippingThreshold { get; set; }

    [Required(ErrorMessage = "اسم طريقة الشحن الافتراضية مطلوب")]
    [MaxLength(100)]
    public string DefaultMethodName { get; set; } = string.Empty;

    [Range(0, 365, ErrorMessage = "المدة التقديرية يجب أن تكون بين 0 و 365 يومًا")]
    public int DefaultEstimatedDaysMin { get; set; }

    [Range(0, 365, ErrorMessage = "المدة التقديرية يجب أن تكون بين 0 و 365 يومًا")]
    public int DefaultEstimatedDaysMax { get; set; }

    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedByUserId { get; set; }
}
