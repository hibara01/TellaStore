namespace TellaStore.Models.ViewModels.Cart;

public class CouponValidationResult
{
    public bool IsValid { get; set; }
    public string? Code { get; set; }
    public string Message { get; set; } = string.Empty;
    public int? DiscountId { get; set; }
    public decimal DiscountAmount { get; set; }
}
