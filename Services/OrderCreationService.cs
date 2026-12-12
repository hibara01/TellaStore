using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Cart;
using TellaStore.Models.ViewModels.Orders;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Shipping;
using TellaStore.Settings;

namespace TellaStore.Services;

// F-058: Extracted from OrderService — handles order creation only
public class OrderCreationService : IOrderCreationService
{
    private readonly ApplicationDbContext _context;
    private readonly ICartService _cartService;
    private readonly IDiscountService _discountService;
    private readonly INotificationService _notificationService;
    private readonly AppSettings _settings;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IShippingService _shippingService;  // P4
    private readonly ITaxService _taxService;            // P4
    private readonly ILogger<OrderCreationService> _logger;

    public OrderCreationService(
        ApplicationDbContext context,
        ICartService cartService,
        IDiscountService discountService,
        INotificationService notificationService,
        IOptions<AppSettings> settings,
        UserManager<ApplicationUser> userManager,
        IShippingService shippingService,
        ITaxService taxService,
        ILogger<OrderCreationService> logger)
    {
        _context = context;
        _cartService = cartService;
        _discountService = discountService;
        _notificationService = notificationService;
        _settings = settings.Value;
        _userManager = userManager;
        _shippingService = shippingService;
        _taxService = taxService;
        _logger = logger;
    }

    public async Task<Order> CreateOrderAsync(CheckoutViewModel model, string userId)
    {
        var cartItems = _cartService.GetCart();
        if (!cartItems.Any())
            throw new InvalidOperationException("سلة التسوق فارغة");

        // ── Pre-flight stock check ──────────────────────────────────────────────
        // F-025: Bulk pre-flight stock check — single query instead of N+1
        var variantIds = cartItems.Select(c => c.VariantId).ToList();
        var stockCheck = await _context.ProductVariants
            .AsNoTracking()
            .Where(v => variantIds.Contains(v.Id) && !v.IsDeleted && v.IsActive && v.Product.IsActive)
            .Select(v => new { v.Id, v.Stock, v.Product.Name, v.Color, v.Size })
            .ToListAsync();

        foreach (var item in cartItems)
        {
            var v = stockCheck.FirstOrDefault(s => s.Id == item.VariantId)
                ?? throw new InvalidOperationException($"المنتج غير موجود: {item.ProductName}");

            if (v.Stock < item.Quantity)
                throw new InvalidOperationException(
                    $"الكمية المطلوبة من {item.ProductName} ({item.Color} - {item.Size}) غير متاحة. المتاح: {v.Stock}");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var committed = false;
        try
        {
            var user = await _userManager.FindByIdAsync(userId);

            string street, city, governorate;

            if (model.SelectedAddressId.HasValue)
            {
                // P0 FIX (IDOR): لا يكفي العثور على العنوان بالـId — لازم يكون
                // ملك المستخدم صاحب الطلب وغير محذوف، وإلا يستطيع أي مستخدم
                // استخدام عنوان غيره في طلبه.
                var address = await _context.Addresses
                    .FirstOrDefaultAsync(a => a.Id == model.SelectedAddressId.Value
                        && a.UserId == userId
                        && !a.IsDeleted)
                    ?? throw new InvalidOperationException("العنوان غير موجود");
                street = address.Street;
                city = address.City;
                governorate = address.Governorate;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(model.NewStreet) ||
                    string.IsNullOrWhiteSpace(model.NewCity) ||
                    string.IsNullOrWhiteSpace(model.NewGovernorate))
                    throw new InvalidOperationException("يرجى إدخال عنوان التوصيل كاملاً");

                var canonicalGovernorate = EgyptGovernorates.TryGetCanonical(model.NewGovernorate);
                if (canonicalGovernorate == null)
                    throw new InvalidOperationException("يرجى اختيار محافظة صحيحة من القائمة");

                street = model.NewStreet!;
                city = model.NewCity!;
                governorate = canonicalGovernorate;

                if (model.SaveNewAddress)
                {
                    var existingCount = await _context.Addresses
                        .CountAsync(a => a.UserId == userId && !a.IsDeleted);

                    if (existingCount < _settings.MaxAddressesPerUser)
                    {
                        _context.Addresses.Add(new Address
                        {
                            UserId = userId,
                            Label = "عنوان جديد",
                            Street = street,
                            City = city,
                            Governorate = governorate
                        });
                    }
                }
            }

            decimal subTotal = 0;
            decimal automaticDiscountAmount = 0;
            var orderItems = new List<OrderItem>();

            // FIX #4 — تجميع IDs الخصومات التلقائية فقط (بدون الكوبون)
            // سنحدد couponDiscountId لاحقاً ونستثنيه من هذه القائمة
            var automaticAppliedDiscountIds = new HashSet<int>();

            // F-025: Bulk load all variants + products + images in a single query
            var bulkVariants = await _context.ProductVariants
                .Include(v => v.Product).ThenInclude(p => p.Images)
                .Where(v => variantIds.Contains(v.Id) && !v.IsDeleted && v.IsActive && v.Product.IsActive)
                .ToListAsync();

            // F-025: Bulk load all discounts in one query — مفتاح (ProductId, BasePrice)
            // لدقة أسعار الـ Variants المختلفة لنفس المنتج (P1 FIX)
            var bulkProducts = bulkVariants
                .Select(v => (v.ProductId, v.Product.CategoryId, v.Product.BasePrice + v.PriceModifier))
                .Distinct()
                .ToList();
            var bulkPrices = await _discountService.GetBulkDiscountedPricesByPriceAsync(bulkProducts);

            // F-025: Bulk load active discounts for UsageCount tracking
            // P1 FIX: يشمل الآن خصومات التصنيف (كانت تُطبَّق على السعر بدون احتساب استخدامها)
            var productIds = bulkVariants.Select(v => v.ProductId).Distinct().ToList();
            var categoryIds = bulkVariants.Select(v => v.Product.CategoryId).Distinct().ToList();
            var now = DateTime.UtcNow;
            var allActiveDiscounts = await _context.Discounts
                .AsNoTracking()
                .Where(d => d.IsActive && !d.IsDeleted && d.StartDate <= now && d.EndDate >= now
                    && (d.Code == null || d.Code == string.Empty)
                    && ((d.Target == DiscountTarget.Product && d.ProductId != null && productIds.Contains(d.ProductId.Value))
                        || (d.Target == DiscountTarget.Category && d.CategoryId != null && categoryIds.Contains(d.CategoryId.Value))
                        || d.Target == DiscountTarget.AllStore))
                .ToListAsync();

            foreach (var item in cartItems)
            {
                var variant = bulkVariants.First(v => v.Id == item.VariantId);
                var originalPrice = variant.Product.BasePrice + variant.PriceModifier;
                var finalPrice = bulkPrices.GetValueOrDefault((variant.ProductId, originalPrice), originalPrice);

                // P1 FIX: تحديث أسعار عناصر السلة المحسوبة فعلًا — يستخدمها ValidateCouponAsync
                // كأساس لحساب الكوبون، فيتطابق المعروض في السلة مع المخصوم في الطلب تمامًا.
                item.UnitPrice = originalPrice;
                item.FinalPrice = finalPrice;

                // F-025: Find active discount from pre-loaded list instead of N+1 query
                // P1 FIX: نفس ترتيب الأفضلية المستخدم في التسعير (منتج > تصنيف > المتجر)
                var activeDiscount = allActiveDiscounts
                    .FirstOrDefault(d => d.Target == DiscountTarget.Product && d.ProductId == variant.ProductId)
                    ?? allActiveDiscounts.FirstOrDefault(d => d.Target == DiscountTarget.Category && d.CategoryId == variant.Product.CategoryId)
                    ?? allActiveDiscounts.FirstOrDefault(d => d.Target == DiscountTarget.AllStore);

                if (activeDiscount != null && finalPrice < originalPrice)
                    automaticAppliedDiscountIds.Add(activeDiscount.Id);

                subTotal += originalPrice * item.Quantity;
                automaticDiscountAmount += (originalPrice - finalPrice) * item.Quantity;

                var mainImage = variant.Product.Images
                    .FirstOrDefault(i => i.IsMain)?.ImageUrl
                    ?? variant.Product.Images.FirstOrDefault()?.ImageUrl
                    ?? string.Empty;

                orderItems.Add(new OrderItem
                {
                    ProductId = variant.ProductId,
                    VariantId = variant.Id,
                    ProductName = variant.Product.Name,
                    Color = variant.Color,
                    Size = variant.Size,
                    ImageUrl = mainImage,
                    UnitPrice = finalPrice,
                    Quantity = item.Quantity
                });
            }

            // ── التحقق من الكوبون ──────────────────────────────────────────────────
            // P1 FIX: ValidateCouponAsync أصبح يحسب الكوبون على (FinalPrice) أي بعد الخصومات
            // التلقائية مباشرة — نفس ما تم تحديثه في عناصر السلة أعلاه. لا حاجة لأي إعادة حساب هنا.
            var couponResult = await _discountService.ValidateCouponAsync(_cartService.GetCouponCode(), cartItems);
            var couponDiscountAmount = couponResult.IsValid ? couponResult.DiscountAmount : 0;

            // FIX #4 — استثناء معرف الكوبون من قائمة الخصومات التلقائية
            // لمنع حساب UsageCount مرتين للكوبون لو كان خصماً على نفس المنتج
            if (couponResult.IsValid && couponResult.DiscountId.HasValue)
                automaticAppliedDiscountIds.Remove(couponResult.DiscountId.Value);

            // FIX #3 / D1-4.4 — Atomic increment للخصومات التلقائية عبر ExecuteUpdateAsync
            // استبدال الـ Raw SQL (صياغة SQL Server غير متوافقة مع PostgreSQL) بـ EF Core
            // المتوافق مع أي Provider والآمن من الـ Race Condition
            foreach (var discountId in automaticAppliedDiscountIds)
            {
                await _context.Discounts
                    .Where(d => d.Id == discountId && !d.IsDeleted)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.UsageCount, d => d.UsageCount + 1));
            }

            // FIX #3 — Atomic increment للكوبون بـ Raw SQL كمان
            if (couponResult.IsValid && couponResult.DiscountId.HasValue)
            {
                var couponId = couponResult.DiscountId.Value;

                // F-005: Atomic coupon increment — condition + update in single ExecuteUpdateAsync
                var couponAffected = await _context.Discounts
                    .Where(d => d.Id == couponId && !d.IsDeleted && d.IsActive
                        && (!d.MaxUsageCount.HasValue || d.UsageCount < d.MaxUsageCount.Value))
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.UsageCount, d => d.UsageCount + 1));

                if (couponAffected == 0)
                {
                    couponDiscountAmount = 0;
                    couponResult = new CouponValidationResult
                    {
                        IsValid = false,
                        Message = "انتهت صلاحية الكوبون"
                    };
                }
            }

            var discountAmount = automaticDiscountAmount + couponDiscountAmount;

            // ── P4: Shipping + Tax ──────────────────────────────────────────────────
            // حساب موحّد يراعي TaxSettings:TaxShipping (هل يخضع الشحن للضريبة)
            // وPricesIncludeTax (هل الأسعار شاملة الضريبة أصلًا).
            var amountAfterDiscount = Math.Max(0, subTotal - discountAmount);
            var availableShippingMethods = await _shippingService.GetAvailableMethodsAsync(
                governorate, amountAfterDiscount);

            ShippingMethodOption? selectedShippingMethod = null;
            if (model.SelectedShippingMethodId.HasValue)
            {
                selectedShippingMethod = availableShippingMethods
                    .FirstOrDefault(m => m.Id == model.SelectedShippingMethodId.Value);

                if (selectedShippingMethod == null)
                    throw new InvalidOperationException(
                        "طريقة الشحن المختارة غير متاحة لهذا العنوان. يرجى اختيار طريقة أخرى.");
            }

            selectedShippingMethod ??= availableShippingMethods.FirstOrDefault()
                ?? throw new InvalidOperationException("تعذر تحديد طريقة شحن متاحة لهذا العنوان.");

            var taxResult = _taxService.CalculateCheckoutTax(
                amountAfterDiscount, selectedShippingMethod.Cost);

            var paymentMethod = Enum.IsDefined(typeof(PaymentMethod), model.PaymentMethod)
                ? model.PaymentMethod
                : PaymentMethod.CashOnDelivery;

            var order = new Order
            {
                UserId = userId,
                ShippingStreet = street,
                ShippingCity = city,
                ShippingGovernorate = governorate,
                ShippingNotes = model.Notes,
                CustomerPhone = model.Phone,
                SubTotal = subTotal,
                DiscountAmount = discountAmount,
                CouponCode = couponResult.IsValid ? couponResult.Code : null,
                CouponDiscountAmount = couponDiscountAmount,
                ShippingCost = selectedShippingMethod.Cost,
                TaxAmount = taxResult.TaxAmount,
                TaxRateApplied = taxResult.Rate,
                ShippingMethodName = selectedShippingMethod.Name,
                Total = Math.Max(0, amountAfterDiscount + selectedShippingMethod.Cost + taxResult.TaxAddedToTotal),
                Status = OrderStatus.Pending,
                PaymentMethod = paymentMethod,
                IsPaid = false,
                IdempotencyKey = string.IsNullOrWhiteSpace(model.IdempotencyKey) ? null : model.IdempotencyKey.Trim(),
                Items = orderItems
            };

            _context.Orders.Add(order);
            await _context.SaveChangesAsync();

            // ── Atomic stock deduction ──────────────────────────────────────────────
            // D1/4.4 — استبدال الـ Raw SQL غير المتوافق مع PostgreSQL بـ ExecuteUpdateAsync
            foreach (var item in cartItems)
            {
                // F-008: Read expected stock before deduction for optimistic concurrency check
                var expectedStock = await _context.ProductVariants
                    .AsNoTracking()
                    .Where(v => v.Id == item.VariantId && !v.IsDeleted)
                    .Select(v => v.Stock)
                    .FirstOrDefaultAsync();

                var affected = await _context.ProductVariants
                    .Where(v => v.Id == item.VariantId
                        && v.Stock == expectedStock
                        && v.Stock >= item.Quantity
                        && !v.IsDeleted)
                    .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, v => v.Stock - item.Quantity));

                if (affected == 0)
                {
                    await transaction.RollbackAsync();
                    throw new InvalidOperationException(
                        $"نفدت الكمية المطلوبة من {item.ProductName} ({item.Color} - {item.Size}) للتو. يرجى تحديث السلة والمحاولة مجدداً.");
                }

                var updatedVariant = await _context.ProductVariants
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.Id == item.VariantId);

                if (updatedVariant != null && updatedVariant.Stock <= _settings.LowStockThreshold)
                {
                    var product = await _context.Products.FindAsync(updatedVariant.ProductId);
                    if (product != null)
                        await _notificationService.NotifyAdminLowStockAsync(
                            product.Id,
                            $"{product.Name} ({updatedVariant.Color} - {updatedVariant.Size})",
                            updatedVariant.Stock);
                }
            }

            _context.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                OldStatus = OrderStatus.Pending,
                NewStatus = OrderStatus.Pending,
                Notes = paymentMethod == PaymentMethod.Card
                    ? "تم إنشاء الطلب — بانتظار تأكيد الدفع بالبطاقة"
                    : "تم إنشاء الطلب — في انتظار تأكيد الأدمن",
                ChangedByUserId = userId
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            committed = true;

            // ملاحظة: هذه الخطوات بعد الـ commit — فشلها لا يجب أن يلغي الطلب المنشأ،
            // لذلك داخلها try/catch مستقل ونكتفي بالتسجيل عند الفشل.
            // طلبات الكارت: نؤجل مسح السلة وإشعار الأدمن حتى تأكيد الدفع في الـ callback
            // (السلة session ولن تكون متاحة هناك، لذلك تُمسح في صفحة العودة).
            if (paymentMethod == PaymentMethod.CashOnDelivery)
            {
                try
                {
                    _cartService.ClearCart();
                    await _notificationService.NotifyAdminNewOrderAsync(order.Id, user?.FullName ?? "عميل");
                }
                catch (Exception postCommitEx)
                {
                    _logger.LogError(postCommitEx,
                        "Post-commit side effects failed for Order #{OrderId} (order is still created)", order.Id);
                }
            }

            return order;
        }
        catch
        {
            // P1 FIX: لا نستدعي Rollback بعد Commit ناجح — كان يفشل ويخفي الخطأ الأصلي
            if (!committed)
                await transaction.RollbackAsync();
            throw;
        }
    }
}
