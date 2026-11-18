using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Models.ViewModels.Cart;
using TellaStore.Models.ViewModels.Products;

namespace TellaStore.Services.Interfaces;

public interface IDiscountService
{
    Task<decimal> GetDiscountedPriceAsync(int productId, decimal originalPrice);

    /// <summary>
    /// Bulk version: loads all active discounts once and applies them in-memory.
    /// Use this instead of calling GetDiscountedPriceAsync per product to avoid N×3 DB queries.
    /// </summary>
    Task<Dictionary<int, decimal>> GetBulkDiscountedPricesAsync(IReadOnlyList<(int ProductId, int CategoryId, decimal BasePrice)> products);

    /// <summary>
    /// نسخة دقيقة للـ Variants: المفتاح هو (ProductId, BasePrice) لأن نفس المنتج قد يظهر
    /// بسعر أساس مختلف حسب PriceModifier الخاص بالـ Variant. تُستخدم في السلة والطلبات.
    /// </summary>
    Task<Dictionary<(int ProductId, decimal BasePrice), decimal>> GetBulkDiscountedPricesByPriceAsync(
        IReadOnlyList<(int ProductId, int CategoryId, decimal BasePrice)> products);

    Task<Discount?> GetActiveDiscountForProductAsync(int productId);
    Task<CouponValidationResult> ValidateCouponAsync(string? code, IReadOnlyCollection<CartItemViewModel> cartItems);
    Task<List<Discount>> GetAllDiscountsAsync();
    Task<Discount?> GetDiscountByIdAsync(int id);
    Task<Discount> CreateDiscountAsync(DiscountFormViewModel model);
    Task UpdateDiscountAsync(int id, DiscountFormViewModel model);
    Task DeleteDiscountAsync(int id);
    Task ToggleActiveAsync(int id);
}
