namespace TellaStore.Models.ViewModels.Products;

public class ProductCardColorOption
{
    public int VariantId { get; set; }
    public string Hex { get; set; } = "#000000";
    public string Name { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public decimal PriceModifier { get; set; } = 0;
    public Dictionary<string, int> SizeToVariantId { get; set; } = new(); // size → variantId
    public Dictionary<string, decimal> SizeToPriceModifier { get; set; } = new(); // size → priceModifier
}
