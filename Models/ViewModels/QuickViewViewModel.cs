namespace TellaStore.Models.ViewModels;

public class QuickViewViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? OriginalPrice { get; set; }
    public string Description { get; set; } = string.Empty;
    public string MainImage { get; set; } = string.Empty;
    public List<string> Images { get; set; } = new();
    public List<string> Colors { get; set; } = new();
    public List<string> Sizes { get; set; } = new();
    public bool InStock { get; set; }
    public int? VariantId { get; set; }
}
