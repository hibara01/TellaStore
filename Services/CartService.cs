using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Models.ViewModels.Cart;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

public class CartService : ICartService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ApplicationDbContext _context;
    private readonly IDiscountService _discountService;
    private readonly ILogger<CartService> _logger;
    private const string CartKey = "tella_cart";
    private const string CouponKey = "tella_coupon_code";

    public CartService(IHttpContextAccessor httpContextAccessor, ApplicationDbContext context,
        IDiscountService discountService, ILogger<CartService> logger)
    {
        _httpContextAccessor = httpContextAccessor;
        _context = context;
        _discountService = discountService;
        _logger = logger;
    }

    private ISession Session => _httpContextAccessor.HttpContext!.Session;

    private List<CartItemViewModel> LoadCart()
    {
        var json = Session.GetString(CartKey);
        if (string.IsNullOrEmpty(json))
            return new List<CartItemViewModel>();

        // F-024: Wrap deserialize in try-catch to prevent crash on corrupted session
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<CartItemViewModel>>(json)
                ?? new List<CartItemViewModel>();
        }
        catch (System.Text.Json.JsonException)
        {
            // Session data is corrupted — return empty cart instead of crashing
            return new List<CartItemViewModel>();
        }
    }

    private void SaveCart(List<CartItemViewModel> cart)
        => Session.SetString(CartKey, System.Text.Json.JsonSerializer.Serialize(cart));

    public void AddItem(int productId, int variantId, string productName,
        string color, string colorHex, string size, decimal originalPrice,
        decimal finalPrice, int quantity, string imageUrl)
    {
        var cart = LoadCart();
        var existing = cart.FirstOrDefault(i => i.VariantId == variantId);

        if (existing != null)
            existing.Quantity += quantity;
        else
            cart.Add(new CartItemViewModel
            {
                ProductId = productId,
                VariantId = variantId,
                ProductName = productName,
                Color = color,
                ColorHex = colorHex,
                Size = size,
                UnitPrice = originalPrice,
                FinalPrice = finalPrice,
                Quantity = quantity,
                ImageUrl = imageUrl
            });

        SaveCart(cart);
    }

    public void RemoveItem(int variantId)
    {
        var cart = LoadCart();
        cart.RemoveAll(i => i.VariantId == variantId);
        SaveCart(cart);
    }

    public void UpdateQuantity(int variantId, int quantity)
    {
        if (quantity <= 0) { RemoveItem(variantId); return; }
        var cart = LoadCart();
        var item = cart.FirstOrDefault(i => i.VariantId == variantId);
        if (item != null) {
            // F-056: Check stock before updating
            var variant = _context.ProductVariants.AsNoTracking().FirstOrDefault(v => v.Id == variantId && !v.IsDeleted);
            if (variant != null && quantity > variant.Stock) quantity = variant.Stock;
            item.Quantity = quantity; SaveCart(cart);
        }
    }

    public List<CartItemViewModel> GetCart() => LoadCart();

    public void SetCouponCode(string code)
        => Session.SetString(CouponKey, code.Trim().ToUpperInvariant());
    public string? GetCouponCode() => Session.GetString(CouponKey);
    public void ClearCoupon() => Session.Remove(CouponKey);
    public void ClearCart()
    {
        Session.Remove(CartKey);
        ClearCoupon();
    }

    public int GetItemCount() => LoadCart().Sum(i => i.Quantity);
    public bool IsEmpty() => !LoadCart().Any();

    public async Task<CartViewModel> BuildCartViewModelAsync(IDiscountService discountService)
    {
        var items = LoadCart();

        if (!items.Any())
        {
            return new CartViewModel
            {
                Items = items,
                SubTotal = 0,
                AutomaticDiscountAmount = 0,
                CouponDiscountAmount = 0,
                DiscountAmount = 0
            };
        }

        // FIX #10 — التحقق من الـ Variants المحذوفة أو غير النشطة وإزالتها من السلة
        var variantIds = items.Select(i => i.VariantId).ToList();
        var activeVariantIds = await _context.ProductVariants
            .Where(v => variantIds.Contains(v.Id) && !v.IsDeleted && v.IsActive
                     && !v.Product.IsDeleted && v.Product.IsActive)
            .Select(v => v.Id)
            .ToListAsync();

        var removedCount = items.RemoveAll(i => !activeVariantIds.Contains(i.VariantId));
        if (removedCount > 0)
        {
            // حفظ السلة بعد إزالة المنتجات غير المتاحة
            SaveCart(items);
        }

        if (!items.Any())
        {
            return new CartViewModel
            {
                Items = items,
                SubTotal = 0,
                AutomaticDiscountAmount = 0,
                CouponDiscountAmount = 0,
                DiscountAmount = 0,
                CouponMessage = removedCount > 0 ? "تم إزالة بعض المنتجات غير المتاحة من سلتك" : null
            };
        }

        // P1 FIX: تحديث UnitPrice من قاعدة البيانات (السعر الأساس + PriceModifier للـ Variant)
        // بدل الاعتماد على سعر قديم محفوظ في الـ Session.
        var variantInfo = await _context.ProductVariants
            .AsNoTracking()
            .Where(v => variantIds.Contains(v.Id))
            .Select(v => new
            {
                v.Id,
                v.ProductId,
                v.PriceModifier,
                CategoryId = v.Product.CategoryId,
                v.Product.BasePrice,
                v.Stock
            })
            .ToDictionaryAsync(v => v.Id);

        // P1 FIX: ضبط الكميات على المخزون الحالي — المخزون كان ينقص بعد الإضافة
        // فتصل السلة للـCheckout بكمية تفشل هناك. الآن تُقلّص الكمية أو يُزال الصنف.
        var removedForStock = 0;
        var clampedForStock = 0;

        foreach (var item in items)
        {
            if (!variantInfo.TryGetValue(item.VariantId, out var info)) continue;

            item.UnitPrice = info.BasePrice + info.PriceModifier;

            if (info.Stock <= 0)
            {
                item.Quantity = 0;
                removedForStock++;
            }
            else if (item.Quantity > info.Stock)
            {
                item.Quantity = info.Stock;
                clampedForStock++;
            }
        }

        if (removedForStock > 0)
            items.RemoveAll(i => i.Quantity <= 0);

        if (!items.Any())
        {
            SaveCart(items);
            return new CartViewModel
            {
                Items = items,
                SubTotal = 0,
                AutomaticDiscountAmount = 0,
                CouponDiscountAmount = 0,
                DiscountAmount = 0,
                CouponMessage = "تم إزالة منتجات نفد مخزونها من سلتك"
            };
        }

        // رسالة توضيحية عند أي تعديل تلقائي على السلة
        var stockNoticeParts = new List<string>();
        if (removedCount > 0) stockNoticeParts.Add("تم إزالة بعض المنتجات غير المتاحة من سلتك");
        if (removedForStock > 0) stockNoticeParts.Add("تمت إزالة منتجات نفد مخزونها");
        if (clampedForStock > 0) stockNoticeParts.Add("تم تعديل كمية بعض المنتجات حسب المخزون المتاح");
        var stockNotice = stockNoticeParts.Count > 0 ? string.Join(" — ", stockNoticeParts) : null;

        var bulkInput = items
            .Where(i => variantInfo.ContainsKey(i.VariantId))
            .Select(i => (
                ProductId: i.ProductId,
                CategoryId: variantInfo[i.VariantId].CategoryId,
                BasePrice: i.UnitPrice
            ))
            .Distinct()
            .ToList();

        // استعلام واحد فقط لكل الخصومات — مفتاح دقيق (ProductId, BasePrice) لدعم Variants بأسعار مختلفة
        var discountedPrices = await discountService.GetBulkDiscountedPricesByPriceAsync(bulkInput);

        foreach (var item in items)
        {
            item.FinalPrice = discountedPrices.GetValueOrDefault(
                (item.ProductId, item.UnitPrice), item.UnitPrice);
        }

        // حفظ الأسعار المحدثة في الـ Session
        SaveCart(items);

        var automaticDiscountAmount = items.Sum(i => (i.UnitPrice - i.FinalPrice) * i.Quantity);
        var couponCode = GetCouponCode();
        var couponResult = await discountService.ValidateCouponAsync(couponCode, items);

        // لو الكوبون بقى غير صالح (انتهى أو وصل الحد) امسحه من الـ Session
        if (!string.IsNullOrWhiteSpace(couponCode) && !couponResult.IsValid)
            ClearCoupon();

        var couponDiscount = couponResult.IsValid ? couponResult.DiscountAmount : 0;

        return new CartViewModel
        {
            Items = items,
            SubTotal = items.Sum(i => i.UnitPrice * i.Quantity),
            AutomaticDiscountAmount = automaticDiscountAmount,
            CouponDiscountAmount = couponDiscount,
            DiscountAmount = automaticDiscountAmount + couponDiscount,
            CouponCode = couponResult.IsValid ? couponResult.Code : null,
            CouponMessage = stockNotice != null
                ? $"{stockNotice} — {couponResult.Message}"
                : couponResult.Message
        };
    }

    // F-043: Move business logic from CartController.AddToCart to CartService
    public async Task<AddToCartResult> AddToCartAsync(int variantId, int quantity)
    {
        try
        {
            var variant = await _context.ProductVariants
                .Include(v => v.Product).ThenInclude(p => p.Images)
                .FirstOrDefaultAsync(v => v.Id == variantId && !v.IsDeleted && v.IsActive);

            if (variant == null)
                return new AddToCartResult(false, "المنتج غير موجود", 0);

            if (quantity <= 0)
                return new AddToCartResult(false, "يجب إضافة كمية أكبر من صفر", 0);

            if (variant.Stock < quantity)
                return new AddToCartResult(false, $"الكمية المطلوبة غير متاحة. المتاح: {variant.Stock}", 0);

            var existingCartItem = GetCart().FirstOrDefault(i => i.VariantId == variantId);
            var existingQty = existingCartItem?.Quantity ?? 0;
            var totalRequested = existingQty + quantity;

            if (totalRequested > variant.Stock)
                return new AddToCartResult(false,
                    $"الكمية الإجمالية ({totalRequested}) تتجاوز المتاح ({variant.Stock} قطعة). في السلة: {existingQty}", 0);

            var originalPrice = variant.Product.BasePrice + variant.PriceModifier;
            var finalPrice = await _discountService.GetDiscountedPriceAsync(variant.ProductId, originalPrice);
            var mainImage = variant.Product.Images.FirstOrDefault(i => i.IsMain)?.ImageUrl
                ?? variant.Product.Images.FirstOrDefault()?.ImageUrl ?? string.Empty;

            AddItem(variant.ProductId, variant.Id, variant.Product.Name,
                variant.Color, variant.ColorHex, variant.Size, originalPrice, finalPrice, quantity, mainImage);

            var model = await BuildCartViewModelAsync(_discountService);
            return new AddToCartResult(
                true,
                "تم إضافة المنتج للسلة ✓",
                GetItemCount(),
                model.Total,
                model.SubTotal,
                model.DiscountAmount,
                model.CouponDiscountAmount,
                model.CouponCode);
        }
        catch (Exception ex)
        {
            // SEC7/B1 — لا نُسرّب رسائل الاستثناء الداخلية للعميل (تسريب معلومات).
            // نرجع رسالة عامة للمستخدم مع تسجيل التفاصيل للـOps.
            _logger.LogError(ex, "AddToCartAsync failed for variant {VariantId}", variantId);
            return new AddToCartResult(false, "حدث خطأ غير متوقع أثناء إضافة المنتج للسلة. حاول مرة أخرى.", 0);
        }
    }

    // F-043: Move business logic from CartController.UpdateQuantity to CartService
    public async Task<UpdateQuantityResult> UpdateQuantityAsync(int variantId, int quantity)
    {
        var variant = await _context.ProductVariants
            .FirstOrDefaultAsync(v => v.Id == variantId && !v.IsDeleted && v.IsActive);

        if (variant == null)
            return new UpdateQuantityResult(false, "المنتج لم يعد متاحًا", 0, 0, 0, 0, 0, null, 0);

        if (quantity > variant.Stock)
            return new UpdateQuantityResult(false, "الكمية المطلوبة غير متاحة", 0, 0, 0, 0, 0, null, 0);

        UpdateQuantity(variantId, quantity);
        var model = await BuildCartViewModelAsync(_discountService);
        var item = model.Items.FirstOrDefault(i => i.VariantId == variantId);

        return new UpdateQuantityResult(
            true,
            string.Empty,
            GetItemCount(),
            model.Total,
            model.SubTotal,
            model.DiscountAmount,
            model.CouponDiscountAmount,
            model.CouponCode,
            item?.TotalPrice ?? 0
        );
    }
}
