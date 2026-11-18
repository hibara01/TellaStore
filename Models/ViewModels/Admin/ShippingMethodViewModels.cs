using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.ViewModels.Admin;

public class ShippingMethodViewModel
{
    public int Id { get; set; }
    public int? ShippingZoneId { get; set; }
    public string ZoneName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Cost { get; set; }
    public int? EstimatedDaysMin { get; set; }
    public int? EstimatedDaysMax { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }
}

public class ShippingMethodFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "اختر منطقة الشحن")]
    public int? ShippingZoneId { get; set; }

    [Required(ErrorMessage = "اسم طريقة الشحن مطلوب")]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? Description { get; set; }

    [Range(0, 1_000_000, ErrorMessage = "التكلفة الإضافية لا يمكن أن تكون سالبة")]
    public decimal Cost { get; set; }

    [Range(0, 365, ErrorMessage = "المدة التقديرية يجب أن تكون بين 0 و 365 يومًا")]
    public int? EstimatedDaysMin { get; set; }

    [Range(0, 365, ErrorMessage = "المدة التقديرية يجب أن تكون بين 0 و 365 يومًا")]
    public int? EstimatedDaysMax { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }

    public IReadOnlyList<ShippingZoneOption> AvailableZones { get; set; } = Array.Empty<ShippingZoneOption>();
}

public sealed record ShippingZoneOption(int Id, string Name);
