using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Models.ViewModels.Cart;
using TellaStore.Models.ViewModels.Products;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

public class DiscountService : IDiscountService
{
    private readonly ApplicationDbContext _context;

    public DiscountService(ApplicationDbContext context)
    {
        _context = context;
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // Single-product discount lookup (used on product details page, cart refresh)
    // ────────────────────────────────────────────────────────────────────────────────

    public async Task<decimal> GetDiscountedPriceAsync(int productId, decimal originalPrice)
    {
        var discount = await GetActiveDiscountForProductAsync(productId);
        if (discount == null) return originalPrice;

        var discountedPrice = discount.Type == DiscountType.Percentage
            ? Math.Round(originalPrice * (1 - discount.Value / 100), 2)
            : originalPrice - discount.Value;

        return Math.Max(0, discountedPrice);
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // Bulk discount lookup — ONE DB round-trip for an entire product list page.
    // Fixes the N×3 query problem that occurred when building card view models.
    // Priority: Product-specific > Category-specific > Store-wide
    // ────────────────────────────────────────────────────────────────────────────────

    public async Task<Dictionary<int, decimal>> GetBulkDiscountedPricesAsync(
        IReadOnlyList<(int ProductId, int CategoryId, decimal BasePrice)> products)
    {
        var result = new Dictionary<int, decimal>();
        if (products == null || !products.Any()) return result;

        var byPrice = await GetBulkDiscountedPricesByPriceAsync(products);

        foreach (var (productId, _, basePrice) in products)
        {
            if (byPrice.TryGetValue((productId, basePrice), out var discounted))
                result[productId] = discounted;
            else
                result.TryAdd(productId, basePrice);
        }

        return result;
    }

    // P1 FIX: نسخة مفتاحها (ProductId, BasePrice) — تعالج اختلاف PriceModifier بين
    // الـ Variants لنفس المنتج، وتختار أفضل خصم لكل سعر فعلي وليس لأول عنصر عشوائي.
    public async Task<Dictionary<(int ProductId, decimal BasePrice), decimal>> GetBulkDiscountedPricesByPriceAsync(
        IReadOnlyList<(int ProductId, int CategoryId, decimal BasePrice)> products)
    {
        var result = new Dictionary<(int ProductId, decimal BasePrice), decimal>();
        if (products == null || !products.Any()) return result;

        var now = DateTime.UtcNow;
        var productIds  = products.Select(p => p.ProductId).Distinct().ToList();

        // Load ALL active automatic discounts in ONE query
        var allDiscounts = await _context.Discounts
            .Where(d => d.IsActive && !d.IsDeleted &&
                        d.StartDate <= now && d.EndDate >= now &&
                        (d.Code == null || d.Code == string.Empty))
            .ToListAsync();

        var productIdsSet  = new HashSet<int>(productIds);
        var productDiscounts = allDiscounts
            .Where(d => d.Target == DiscountTarget.Product && d.ProductId.HasValue && productIdsSet.Contains(d.ProductId.Value))
            .GroupBy(d => d.ProductId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var categoryDiscounts = allDiscounts
            .Where(d => d.Target == DiscountTarget.Category && d.CategoryId.HasValue)
            .GroupBy(d => d.CategoryId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var storeDiscounts = allDiscounts
            .Where(d => d.Target == DiscountTarget.AllStore)
            .ToList();

        // Apply priority in-memory — no further DB calls.
        // لكل (منتج، سعر أساس) نختار الخصم الذي يعطي أقل سعر نهائي لذلك السعر تحديدًا.
        foreach (var (productId, categoryId, basePrice) in products)
        {
            List<Discount> candidates;
            if (productDiscounts.TryGetValue(productId, out var pd))
                candidates = pd;
            else if (categoryDiscounts.TryGetValue(categoryId, out var cd))
                candidates = cd;
            else
                candidates = storeDiscounts;

            var best = candidates
                .OrderBy(d => ApplyDiscount(d, basePrice))
                .FirstOrDefault();

            result[(productId, basePrice)] = ApplyDiscount(best, basePrice);
        }

        return result;
    }

    private static decimal ApplyDiscount(Discount? discount, decimal originalPrice)
    {
        if (discount == null) return originalPrice;

        var discounted = discount.Type == DiscountType.Percentage
            ? Math.Round(originalPrice * (1 - discount.Value / 100), 2)
            : originalPrice - discount.Value;

        return Math.Max(0, discounted);
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // Active discount lookup for a single product (used in OrderService & cart)
    // ────────────────────────────────────────────────────────────────────────────────

    // F-030: Merged 3 sequential queries into a single query
    public async Task<Discount?> GetActiveDiscountForProductAsync(int productId)
    {
        var now = DateTime.UtcNow;

        var product = await _context.Products
            .AsNoTracking()
            .Select(p => new { p.Id, p.BasePrice, p.CategoryId })
            .FirstOrDefaultAsync(p => p.Id == productId);

        if (product == null) return null;

        // F-030: Single query for all applicable discounts (Product + Category + Store-wide)
        var allDiscounts = await _context.Discounts
            .AsNoTracking()
            .Where(d => d.IsActive && !d.IsDeleted && d.StartDate <= now && d.EndDate >= now
                && (d.Code == null || d.Code == string.Empty)
                && (d.Target == DiscountTarget.Product && d.ProductId == productId
                    || (d.Target == DiscountTarget.Category && d.CategoryId == product.CategoryId)
                    || d.Target == DiscountTarget.AllStore))
            .ToListAsync();

        if (!allDiscounts.Any()) return null;

        // Priority: Product > Category > Store-wide, then best price within each tier
        var best = allDiscounts
            .OrderBy(d => d.Target == DiscountTarget.Product ? 0
                        : d.Target == DiscountTarget.Category ? 1 : 2)
            .ThenBy(d => ApplyDiscount(d, product.BasePrice))
            .First();

        return best;
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // Coupon validation
    // ────────────────────────────────────────────────────────────────────────────────

    public async Task<CouponValidationResult> ValidateCouponAsync(
        string? code, IReadOnlyCollection<CartItemViewModel> cartItems)
    {
        if (string.IsNullOrWhiteSpace(code))
            return new CouponValidationResult { IsValid = false, Message = "كود الخصم فارغ" };

        // Normalize before DB lookup to avoid case-sensitivity issues
        code = code.Trim().ToUpperInvariant();

        var now = DateTime.UtcNow;
        var coupon = await _context.Discounts
            .FirstOrDefaultAsync(d => d.Code != null &&
                                     d.Code.ToUpper() == code &&
                                     d.IsActive &&
                                     !d.IsDeleted &&
                                     d.StartDate <= now &&
                                     d.EndDate >= now);

        if (coupon == null)
            return new CouponValidationResult { IsValid = false, Message = "كود الخصم غير صالح أو منتهي" };

        // Check if coupon has reached max usage limit
        if (coupon.MaxUsageCount.HasValue && coupon.UsageCount >= coupon.MaxUsageCount.Value)
            return new CouponValidationResult { IsValid = false, Message = "لقد تم استنفاد هذا الكوبون" };

        // P1 FIX (توحيد الحساب): الكوبون يُحسب دائمًا على الإجمالي بعد الخصومات
        // التلقائية (FinalPrice) — نفس الأساس الذي يستخدمه OrderCreationService بالضبط،
        // حتى لا يرى العميل مبلغًا ويُخصم منه مبلغ آخر.
        // ملاحظة: حدّ الحد الأدنى للطلب يُقاس على السعر الأصلي قبل أي خصم.
        var cartTotalBeforeDiscounts = cartItems.Sum(i => i.UnitPrice * i.Quantity);
        if (coupon.MinimumOrderAmount > 0 && cartTotalBeforeDiscounts < coupon.MinimumOrderAmount)
            return new CouponValidationResult
            {
                IsValid = false,
                Message = $"الحد الأدنى للطلب هو {coupon.MinimumOrderAmount} جنيه"
            };

        // Determine which cart items the coupon actually applies to.
        HashSet<int>? eligibleProductIds = null;

        if (coupon.Target == DiscountTarget.Product && coupon.ProductId.HasValue)
        {
            eligibleProductIds = cartItems
                .Where(i => i.ProductId == coupon.ProductId.Value)
                .Select(i => i.ProductId)
                .ToHashSet();

            if (eligibleProductIds.Count == 0)
                return new CouponValidationResult
                {
                    IsValid = false,
                    Message = "كود الخصم لا ينطبق على أي منتج في سلة التسوق"
                };
        }
        else if (coupon.Target == DiscountTarget.Category && coupon.CategoryId.HasValue)
        {
            var productIdsInCart = cartItems.Select(i => i.ProductId).Distinct().ToList();
            var categoryProductIds = await _context.Products
                .Where(p => productIdsInCart.Contains(p.Id) && p.CategoryId == coupon.CategoryId.Value)
                .Select(p => p.Id)
                .ToListAsync();

            eligibleProductIds = categoryProductIds.ToHashSet();

            if (eligibleProductIds.Count == 0)
                return new CouponValidationResult
                {
                    IsValid = false,
                    Message = "كود الخصم لا ينطبق على أي منتج في سلة التسوق"
                };
        }

        var eligibleSubtotal = eligibleProductIds == null
            ? cartItems.Sum(i => i.FinalPrice * i.Quantity)
            : cartItems
                .Where(i => eligibleProductIds.Contains(i.ProductId))
                .Sum(i => i.FinalPrice * i.Quantity);

        if (eligibleSubtotal <= 0)
            return new CouponValidationResult
            {
                IsValid = false,
                Message = "لا يوجد مبلغ صالح لتطبيق الخصم عليه"
            };

        // Percentage coupons apply only to eligible items; fixed coupons are capped
        // at the eligible subtotal so the discount never exceeds the products it covers.
        var discountAmount = coupon.Type == DiscountType.Percentage
            ? Math.Round(eligibleSubtotal * coupon.Value / 100, 2)
            : coupon.Value;

        discountAmount = Math.Max(0, Math.Min(discountAmount, eligibleSubtotal));

        return new CouponValidationResult
        {
            IsValid = true,
            Code = code,
            Message = "تم تطبيق كود الخصم بنجاح",
            DiscountAmount = discountAmount,
            DiscountId = coupon.Id
        };
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // CRUD
    // ────────────────────────────────────────────────────────────────────────────────

    public async Task<List<Discount>> GetAllDiscountsAsync()
        => await _context.Discounts
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync();

    public async Task<Discount?> GetDiscountByIdAsync(int id)
        => await _context.Discounts.FindAsync(id);

    public async Task<Discount> CreateDiscountAsync(DiscountFormViewModel model)
    {
        var startDate = EnsureUtc(model.StartDate ?? DateTime.UtcNow);
        var endDate = EnsureUtc(model.EndDate ?? startDate.AddDays(7));

        if (endDate <= startDate)
            throw new InvalidOperationException("تاريخ نهاية الخصم يجب أن يكون بعد تاريخ البداية");

        var discount = new Discount
        {
            Name = model.Name,
            Code = string.IsNullOrWhiteSpace(model.Code)
                ? null
                : model.Code.Trim().ToUpperInvariant(),
            Type = model.Type,
            Value = model.Value,
            Target = model.Target,
            ProductId = model.ProductId,
            CategoryId = model.CategoryId,
            StartDate = startDate,
            EndDate = endDate,
            MinimumOrderAmount = model.MinimumOrderAmount,
            MaxUsageCount = model.MaxUsageCount,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _context.Discounts.Add(discount);
        await _context.SaveChangesAsync();
        return discount;
    }

    public async Task UpdateDiscountAsync(int id, DiscountFormViewModel model)
    {
        var discount = await _context.Discounts.FindAsync(id)
            ?? throw new InvalidOperationException("الخصم غير موجود");

        var startDate = EnsureUtc(model.StartDate ?? discount.StartDate);
        var endDate = EnsureUtc(model.EndDate ?? discount.EndDate);

        if (endDate <= startDate)
            throw new InvalidOperationException("تاريخ نهاية الخصم يجب أن يكون بعد تاريخ البداية");

        discount.Name = model.Name;
        discount.Code = string.IsNullOrWhiteSpace(model.Code)
            ? null
            : model.Code.Trim().ToUpperInvariant();
        discount.Type = model.Type;
        discount.Value = model.Value;
        discount.Target = model.Target;
        discount.ProductId = model.ProductId;
        discount.CategoryId = model.CategoryId;
        discount.StartDate = startDate;
        discount.EndDate = endDate;
        discount.MinimumOrderAmount = model.MinimumOrderAmount;
        discount.MaxUsageCount = model.MaxUsageCount;
        discount.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
    }

    public async Task DeleteDiscountAsync(int id)
    {
        var discount = await _context.Discounts.FindAsync(id)
            ?? throw new InvalidOperationException("الخصم غير موجود");

        discount.IsDeleted = true;
        discount.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    public async Task ToggleActiveAsync(int id)
    {
        var discount = await _context.Discounts.FindAsync(id)
            ?? throw new InvalidOperationException("الخصم غير موجود");

        discount.IsActive = !discount.IsActive;
        discount.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    /// <summary>
    /// توحيد تواريخ الخصومات إلى UTC — قيم datetime-local من الـAdmin تُربط كـ
    /// Unspecified وتُعامل كـUTC هنا حتى لا تختلط الأنواع في مقارنات التواريخ.
    /// </summary>
    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
