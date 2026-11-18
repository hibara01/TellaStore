using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.ViewModels.Admin;

public class ShippingPreviewViewModel
{
    [Required(ErrorMessage = "اختر المحافظة")]
    public string? Governorate { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "المبلغ يجب أن يكون صفرًا أو أكثر")]
    public decimal AmountAfterDiscount { get; set; }

    public decimal? Cost { get; set; }
    public string? MethodName { get; set; }
    public int? EstimatedDaysMin { get; set; }
    public int? EstimatedDaysMax { get; set; }
}
