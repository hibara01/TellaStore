using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.ViewModels.Admin;

/// <summary>
/// ViewModel for creating/editing categories to prevent Mass Assignment attacks.
/// Only contains the fields that should be editable from the admin form.
/// </summary>
public class CategoryFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "اسم القسم مطلوب")]
    [MaxLength(100, ErrorMessage = "اسم القسم لا يجب أن يتجاوز 100 حرف")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(100, ErrorMessage = "الرابط المختصر لا يجب أن يتجاوز 100 حرف")]
    public string? Slug { get; set; }

    [MaxLength(500, ErrorMessage = "الوصف لا يجب أن يتجاوز 500 حرف")]
    public string? Description { get; set; }

    public string? ImageUrl { get; set; }

    public int? ParentCategoryId { get; set; }

    public int SortOrder { get; set; } = 0;

    public bool IsActive { get; set; } = true;
}
