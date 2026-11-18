using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.Entities;

public class ProductImage : BaseEntity
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int? VariantId { get; set; }
    public ProductVariant? Variant { get; set; }

    [Required]
    // E8: رفع MaxLength للـ ImageUrls من 1024 إلى 2048
    [MaxLength(2048)]
    public string ImageUrl { get; set; } = string.Empty;    // Local URL (/uploads/...) or external URL

    public string? PublicId { get; set; }                   // Relative local path (needed for deletion)

    public bool IsMain { get; set; } = false;
    public int SortOrder { get; set; } = 0;
}
