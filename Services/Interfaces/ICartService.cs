using TellaStore.Models.ViewModels.Cart;

namespace TellaStore.Services.Interfaces;

public interface ICartService
{
    void AddItem(int productId, int variantId, string productName,
                 string color, string colorHex, string size,
                 decimal originalPrice, decimal finalPrice, int quantity, string imageUrl);
    void RemoveItem(int variantId);
    void UpdateQuantity(int variantId, int quantity);
    List<CartItemViewModel> GetCart();
    void SetCouponCode(string code);
    string? GetCouponCode();
    void ClearCoupon();
    void ClearCart();
    int GetItemCount();
    bool IsEmpty();

    /// <summary>
    /// تبني الـ CartViewModel الكامل مع:
    /// - إزالة المنتجات المحذوفة أو غير النشطة (FIX #10)
    /// - تحديث الأسعار بـ Bulk query واحدة بدل N×3 queries (FIX #6)
    /// - حساب الخصومات والكوبون
    /// </summary>
    Task<CartViewModel> BuildCartViewModelAsync(IDiscountService discountService);

    // F-043: Move business logic from CartController to CartService
    Task<AddToCartResult> AddToCartAsync(int variantId, int quantity);
    Task<UpdateQuantityResult> UpdateQuantityAsync(int variantId, int quantity);
}

    public record AddToCartResult(bool Success, string Message, int CartCount, decimal CartTotal = 0, decimal CartSubTotal = 0, decimal CartDiscount = 0, decimal CouponDiscountAmount = 0, string? CouponCode = null);
public record UpdateQuantityResult(bool Success, string Message, int CartCount, decimal CartTotal, decimal CartSubTotal, decimal CartDiscount, decimal CouponDiscountAmount, string? CouponCode, decimal ItemTotal);
