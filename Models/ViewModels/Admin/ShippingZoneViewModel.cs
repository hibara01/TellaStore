using System.ComponentModel.DataAnnotations;
using TellaStore.Services.Shipping;

namespace TellaStore.Models.ViewModels.Admin;

public class ShippingZoneViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "اسم المنطقة مطلوب")]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 1_000_000, ErrorMessage = "سعر الشحن لا يمكن أن يكون سالبًا")]
    public decimal BaseCost { get; set; }

    [Range(0, 365, ErrorMessage = "المدة التقديرية يجب أن تكون بين 0 و 365 يومًا")]
    public int? EstimatedDaysMin { get; set; }

    [Range(0, 365, ErrorMessage = "المدة التقديرية يجب أن تكون بين 0 و 365 يومًا")]
    public int? EstimatedDaysMax { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }

    public List<string> SelectedGovernorates { get; set; } = new();

    public IReadOnlyList<string> AvailableGovernorates => EgyptGovernorates.All;
}
