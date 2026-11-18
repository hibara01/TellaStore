using Microsoft.EntityFrameworkCore;
using X.PagedList;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;
using TellaStore.Helpers;
using TellaStore.Models.ViewModels.Products; 
namespace TellaStore.Services;

// F-059: Split into ProductService (CRUD/queries), ProductVariantService (colors/sizes), ProductImageService (upload/delete).
// ProductService delegates variant queries and image operations to the respective sub-services.
public class ProductService : IProductService
{
    private readonly ApplicationDbContext _context;
    private readonly IFileService _fileService;
    private readonly IDiscountService _discountService;
    private readonly IProductVariantService _variantService;
    private readonly IProductImageService _imageService;
    private readonly ILogger<ProductService> _logger;

    public ProductService(ApplicationDbContext context,
        IFileService fileService, IDiscountService discountService,
        IProductVariantService variantService, IProductImageService imageService,
        ILogger<ProductService> logger)
    {
        _context = context;
        _fileService = fileService;
        _discountService = discountService;
        _variantService = variantService;
        _imageService = imageService;
        _logger = logger;
    }

    /// <summary>
    /// يبني خيارات الألوان للكارد (متغيّر لكل لون + صورته) مع إجمالي المخزون وصورة ثانوية للـ crossfade.
    /// </summary>
    private static (List<ProductCardColorOption> Colors, int TotalStock, string? SecondaryImage, List<string> Sizes) BuildCardExtras(Product product)
    {
        var mainImage = product.Images?.FirstOrDefault(i => i.IsMain)?.ImageUrl
                        ?? product.Images?.FirstOrDefault()?.ImageUrl;

        var secondary = product.Images?
            .Where(i => i.ImageUrl != mainImage)
            .OrderBy(i => i.SortOrder)
            .Select(i => i.ImageUrl)
            .FirstOrDefault();

        var totalStock = product.Variants?
            .Where(v => !v.IsDeleted && v.IsActive)
            .Sum(v => v.Stock) ?? 0;

        var sizes = product.Variants?
            .Where(v => !v.IsDeleted && v.IsActive && !string.IsNullOrWhiteSpace(v.Size))
            .Select(v => v.Size)
            .Distinct()
            .OrderBy(s => s)
            .ToList() ?? new List<string>();

        // Build color options with size→variant mapping and price modifiers
        var colors = product.Variants?
            .Where(v => !v.IsDeleted && v.IsActive && !string.IsNullOrWhiteSpace(v.ColorHex))
            .GroupBy(v => v.ColorHex)
            .Select(g =>
            {
                var variantsInColor = g.Where(v => !v.IsDeleted && v.IsActive).ToList();
                var preferred = variantsInColor.FirstOrDefault(v => v.Stock > 0) ?? variantsInColor.First();
                var img = preferred.Images?.FirstOrDefault(i => i.IsMain)?.ImageUrl
                          ?? preferred.Images?.FirstOrDefault()?.ImageUrl
                          ?? mainImage;

                var sizeToVariantId = variantsInColor
                    .Where(v => !string.IsNullOrWhiteSpace(v.Size))
                    .ToDictionary(v => v.Size, v => v.Id);

                var sizeToPriceModifier = variantsInColor
                    .Where(v => !string.IsNullOrWhiteSpace(v.Size))
                    .ToDictionary(v => v.Size, v => v.PriceModifier);

                return new ProductCardColorOption
                {
                    VariantId = preferred.Id,
                    Hex = g.Key,
                    Name = g.First().Color,
                    ImageUrl = img,
                    PriceModifier = preferred.PriceModifier,
                    SizeToVariantId = sizeToVariantId,
                    SizeToPriceModifier = sizeToPriceModifier
                };
            })
            .Take(4)
            .ToList() ?? new List<ProductCardColorOption>();

        return (colors, totalStock, secondary, sizes);
    }

    public async Task<IPagedList<Product>> GetProductsAsync(
        int? categoryId, string? searchTerm, string? color, string? size,
        Season? season, decimal? minPrice, decimal? maxPrice,
        bool? isFeatured, bool includeInactive, string sortBy, int pageNumber, int pageSize,
        int? minRating = null, bool inStockOnly = false)
    {
        var query = _context.Products
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Include(p => p.Category)
            .Include(p => p.Reviews)
            .Where(p => !p.IsDeleted)
            .AsQueryable();

        // when includeInactive is false, only show active products
        if (!includeInactive)
            query = query.Where(p => p.IsActive);

        if (isFeatured.HasValue)
            query = query.Where(p => p.IsFeatured == isFeatured.Value);

        if (categoryId.HasValue)
        {
            var categoryIds = await GetDescendantCategoryIdsAsync(categoryId.Value);
            query = query.Where(p => categoryIds.Contains(p.CategoryId));
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(p => p.Name.Contains(term)
                || (p.Description != null && p.Description.Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(color))
            query = query.Where(p => p.Variants.Any(v => v.Color == color && !v.IsDeleted && v.IsActive));

        if (!string.IsNullOrWhiteSpace(size))
            query = query.Where(p => p.Variants.Any(v => v.Size == size && !v.IsDeleted && v.IsActive));

        if (season.HasValue)
            query = query.Where(p => p.Season == season || p.Season == Season.AllSeason);

        if (minPrice.HasValue)
            query = query.Where(p => p.BasePrice >= minPrice);

        if (maxPrice.HasValue)
            query = query.Where(p => p.BasePrice <= maxPrice);

        // PHASE 5 — فلتر التقييم: يعتمد على CachedAverageRating المُحسّن (audit §14 Rating).
        if (minRating.HasValue && minRating.Value > 0)
            query = query.Where(p => p.CachedAverageRating.HasValue && p.CachedAverageRating.Value >= minRating.Value);

        // PHASE 5 — فلتر التوفر: المنتجات التي بها مخزون فعلي (audit §14 Availability).
        if (inStockOnly)
            query = query.Where(p => p.Variants.Any(v => v.Stock > 0 && !v.IsDeleted && v.IsActive));

        // P2 — top_rated: استخدم CachedAverageRating (مُحدّث من ProductRatingCacheService)
        // بدل حساب Reviews.Average كـ subquery لكل صف (Full Table Scan على المراجعات).
        query = sortBy switch
        {
            "price_asc" => query.OrderBy(p => p.BasePrice),
            "price_desc" => query.OrderByDescending(p => p.BasePrice),
            "name" => query.OrderBy(p => p.Name),
            // P1 FIX: PostgreSQL يضع NULL أولًا مع DESC — ندفع المنتجات بلا تقييمات للآخر
            "top_rated" => query
                .OrderByDescending(p => p.CachedAverageRating.HasValue)
                .ThenByDescending(p => p.CachedAverageRating),
            "popular" => query.OrderByDescending(p => p.CachedSalesCount),
            "relevance" => query
                .OrderByDescending(p => !string.IsNullOrWhiteSpace(searchTerm) && p.Name.Contains(searchTerm.Trim()) ? 1 : 0)
                .ThenByDescending(p => p.CreatedAt),
            _ => query.OrderByDescending(p => p.CreatedAt)
        };

        var totalCount = await query.CountAsync();

        // P2 — AsSplitQuery: تفادي Cartesian Explosion من تعدد الـ Include للـ Collections
        // (Images + Variants + Reviews). يولّد استعلامات منفصلة بدل JOIN ضخم مكرّر.
        // AsNoTracking: آمن هنا (عرض فقط، لا تتبّع تغييرات).
        var products = await query
            .AsNoTracking()
            .AsSplitQuery()
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new StaticPagedList<Product>(products, pageNumber, pageSize, totalCount);
    }

    private async Task<HashSet<int>> GetDescendantCategoryIdsAsync(int rootId)
    {
        var categories = await _context.Categories
            .Where(c => !c.IsDeleted)
            .Select(c => new { c.Id, c.ParentCategoryId })
            .AsNoTracking()
            .ToListAsync();

        var childrenMap = categories
            .Where(c => c.ParentCategoryId.HasValue)
            .GroupBy(c => c.ParentCategoryId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(c => c.Id).ToList());

        var result = new HashSet<int> { rootId };
        var stack = new Stack<int>(new[] { rootId });
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (childrenMap.TryGetValue(current, out var kids))
            {
                foreach (var kid in kids)
                {
                    if (result.Add(kid)) stack.Push(kid);
                }
            }
        }

        return result;
    }

    public async Task<Product?> GetProductByIdAsync(int id)
        => await _context.Products
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == id);

    public async Task<Product?> GetProductBySlugAsync(string slug)
        => await _context.Products
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Include(p => p.Category)
            .Include(p => p.Reviews.Where(r => r.IsApproved))
                .ThenInclude(r => r.User)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Slug == slug && !p.IsDeleted && p.IsActive);

    public async Task<List<Product>> GetFeaturedProductsAsync(int count = 8)
        => await _context.Products
            .Where(p => !p.IsDeleted && p.IsFeatured && p.IsActive)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Include(p => p.Reviews)
            .OrderByDescending(p => p.CreatedAt)
            .AsNoTracking()
            .AsSplitQuery()
            .Take(count).ToListAsync();

    public async Task<List<Product>> GetLatestProductsAsync(int count = 8)
        => await _context.Products
            .Where(p => !p.IsDeleted && p.IsActive)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Include(p => p.Reviews)
            .OrderByDescending(p => p.CreatedAt)
            .AsNoTracking()
            .AsSplitQuery()
            .Take(count).ToListAsync();

    public async Task<List<Product>> GetRelatedProductsAsync(int productId, int count = 4)
    {
        var product = await _context.Products
            .AsNoTracking()
            .Select(p => new { p.Id, p.CategoryId })
            .FirstOrDefaultAsync(p => p.Id == productId);
        if (product == null) return new List<Product>();
        return await _context.Products
            .Where(p => !p.IsDeleted && p.CategoryId == product.CategoryId && p.Id != productId && p.IsActive)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .OrderByDescending(p => p.CreatedAt)
            .AsNoTracking()
            .AsSplitQuery()
            .Take(count).ToListAsync();
    }

    public async Task<List<Product>> GetLowStockProductsAsync(int threshold = 5)
        => await _context.Products
            .Include(p => p.Variants)
            .Where(p => p.IsActive && p.Variants
                .Any(v => !v.IsDeleted && v.IsActive && v.Stock <= threshold))
            .ToListAsync();

    public async Task<bool> IsSlugUniqueAsync(string slug, int? excludeId = null)
    {
        var query = _context.Products.Where(p => p.Slug == slug);
        if (excludeId.HasValue) query = query.Where(p => p.Id != excludeId);
        return !await query.AnyAsync();
    }

    // F-059 — Delegated to ProductVariantService
    public Task<List<string>> GetAvailableColorsAsync(int? categoryId = null)
        => _variantService.GetAvailableColorsAsync(categoryId);

    // F-059 — Delegated to ProductVariantService
    public Task<List<string>> GetAvailableSizesAsync(int? categoryId = null)
        => _variantService.GetAvailableSizesAsync(categoryId);

    public async Task<Product> CreateProductAsync(ProductFormViewModel model)
    {
        // generate slug and ensure uniqueness (with retries to avoid DB unique index conflicts)
        var baseSlug = SlugHelper.GenerateSlug(model.Name);
        var slug = baseSlug;
        int suffix = 0;
        // quick check to avoid obvious duplicates
        while (!await IsSlugUniqueAsync(slug) && suffix < 10)
        {
            suffix++;
            slug = $"{baseSlug}-{suffix}";
        }

        var product = new Product
        {
            Name = model.Name,
            Slug = slug,
            Description = model.Description,
            BasePrice = model.BasePrice,
            CategoryId = model.CategoryId,
            Season = model.Season,
            IsFeatured = model.IsFeatured,
            IsActive = model.IsActive
        };

        foreach (var v in model.Variants)
            product.Variants.Add(new ProductVariant
            {
                Color = v.Color,
                ColorHex = v.ColorHex,
                Size = v.Size,
                SizeType = v.SizeType,
                Stock = v.Stock,
                PriceModifier = v.PriceModifier,
                SKU = $"TELLA-{DateTime.UtcNow.Ticks}-{Random.Shared.Next(1000, 10000)}-{v.Color}-{v.Size}".ToUpper().Replace(" ", "-")
            });

        _context.Products.Add(product);
        // attempt save with retry in case of race condition causing duplicate slug
        int attempts = 0;
        const int maxAttempts = 5;
        while (true)
        {
            try
            {
                await _context.SaveChangesAsync();
                break;
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                attempts++;
                if (attempts >= maxAttempts)
                    throw;
                // likely duplicate slug index conflict, regenerate slug and retry
                slug = $"{baseSlug}-{DateTime.UtcNow.Ticks}";
                product.Slug = slug;
            }
        }

        // F-059 — Image upload delegated to ProductImageService
        if (model.NewImages?.Any() == true)
        {
            await _imageService.UploadProductImagesAsync(product, model.NewImages, model.MainNewImageIndex);
            await _context.SaveChangesAsync();
        }

        return product;
    }

    public async Task<Product> UpdateProductAsync(int id, ProductFormViewModel model)
    {
        var product = await _context.Products
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == id)
            ?? throw new InvalidOperationException("المنتج غير موجود");

        product.Name = model.Name;
        product.Description = model.Description;
        product.BasePrice = model.BasePrice;
        product.CategoryId = model.CategoryId;
        product.Season = model.Season;
        product.IsFeatured = model.IsFeatured;
        product.IsActive = model.IsActive;

        var keptExistingImages = product.Images
            .Where(i => model.DeleteImageIds == null || !model.DeleteImageIds.Contains(i.Id))
            .OrderBy(i => i.SortOrder)
            .ToList();

        // F-059 — Image deletion delegated to ProductImageService
        // نحذف الملفات المحلية بعد SaveChanges فقط — الـPublicIds تعود هنا
        var publicIdsToDelete = await _imageService.DeleteMarkedImagesAsync(product, model.DeleteImageIds);

        // F-059 — Image upload delegated to ProductImageService
        await _imageService.UploadProductImagesAsync(product, model.NewImages ?? new List<IFormFile>());

        // F-059 — Set main image delegated to ProductImageService
        await _imageService.SetMainImageAsync(product, model.MainImageId, model.MainNewImageIndex, keptExistingImages);

        // ── Variant Sync ──────────────────────────────────────────────────────────────
        // Collect IDs of variants submitted in the form
        var submittedIds = model.Variants
            .Where(v => v.Id.HasValue)
            .Select(v => v.Id!.Value)
            .ToHashSet();

        // Soft-delete variants not present in the submitted form
        foreach (var existing in product.Variants.Where(v => !v.IsDeleted))
        {
            if (!submittedIds.Contains(existing.Id))
                existing.IsDeleted = true;
        }

        // Update existing variants and add new ones
        foreach (var vModel in model.Variants)
        {
            if (vModel.Id.HasValue)
            {
                // Update existing
                var existing = product.Variants.FirstOrDefault(v => v.Id == vModel.Id.Value);
                if (existing != null)
                {
                    existing.Color = vModel.Color;
                    existing.ColorHex = vModel.ColorHex;
                    existing.Size = vModel.Size;
                    existing.SizeType = vModel.SizeType;
                    existing.Stock = vModel.Stock;
                    existing.PriceModifier = vModel.PriceModifier;
                    existing.IsDeleted = false;
                    existing.IsActive = true;
                }
            }
            else
            {
                // Add new variant
                product.Variants.Add(new ProductVariant
                {
                    Color = vModel.Color,
                    ColorHex = vModel.ColorHex,
                    Size = vModel.Size,
                    SizeType = vModel.SizeType,
                    Stock = vModel.Stock,
                    PriceModifier = vModel.PriceModifier,
                    IsActive = true,
                    SKU = $"TELLA-{DateTime.UtcNow.Ticks}-{Random.Shared.Next(1000, 10000)}-{vModel.Color}-{vModel.Size}"
                            .ToUpper().Replace(" ", "-")
                });
            }
        }
        // ── End Variant Sync ──────────────────────────────────────────────────────────

        await _context.SaveChangesAsync();

        // بعد نجاح الحفظ نحذف الملفات المحلية — فشل حذف ملف
        // لا يجب أن يُسقط العملية (يبقى ملف يتيم في مجلد الرفع فقط).
        foreach (var publicId in publicIdsToDelete)
        {
            try
            {
                await _fileService.DeleteImageAsync(publicId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete uploaded image {PublicId} after product update", publicId);
            }
        }

        return product;
    }

    public async Task DeleteProductAsync(int id)
    {
        var product = await _context.Products.FindAsync(id)
            ?? throw new InvalidOperationException("المنتج غير موجود");
        product.IsDeleted = true;
        await _context.SaveChangesAsync();
    }

    /// <summary>
    /// P2 — يبني كل بطاقات المنتجات دفعة واحدة باستخدام استعلام خصم موحّد (Bulk).
    /// يحل مشكلة N+1: بدل استدعاء GetDiscountedPriceAsync لكل منتج (1-3 استعلامات/منتج)،
    /// نُحمّل كل الخصومات النشطة في استعلام واحد ثم نطبّقها في الذاكرة.
    /// يحافظ على نفس ترتيب القائمة المدخلة.
    /// </summary>
    public async Task<List<ProductCardViewModel>> ToCardViewModelsAsync(IReadOnlyList<Product> products)
    {
        if (products == null || products.Count == 0)
            return new List<ProductCardViewModel>();

        // استعلام خصم موحّد واحد لكل المنتجات
        var bulkInput = products
            .Select(p => (p.Id, p.CategoryId, p.BasePrice))
            .ToList();
        var priceMap = await _discountService.GetBulkDiscountedPricesAsync(bulkInput);

        var cards = new List<ProductCardViewModel>(products.Count);
        foreach (var product in products)
        {
            var finalPrice = priceMap.TryGetValue(product.Id, out var fp) ? fp : product.BasePrice;
            var card = new ProductCardViewModel
            {
                Id = product.Id,
                Name = product.Name,
                Slug = product.Slug,
                BasePrice = product.BasePrice,
                FinalPrice = finalPrice,
                MainImageUrl = product.Images?.FirstOrDefault(i => i.IsMain)?.ImageUrl
                             ?? product.Images?.FirstOrDefault()?.ImageUrl,
                IsInStock = product.Variants?.Any(v => v.Stock > 0 && !v.IsDeleted && v.IsActive) == true,
                IsFeatured = product.IsFeatured,
                // P2 — استخدم CachedAverageRating المُحسّن بدل حساب المراجعات لكل بطاقة
                AverageRating = product.CachedAverageRating.HasValue
                    ? (double)product.CachedAverageRating.Value
                    : (product.Reviews?.Any(r => r.IsApproved) == true
                        ? product.Reviews.Where(r => r.IsApproved).Average(r => r.Rating)
                        : 0),
                ReviewCount = product.Reviews?.Count(r => r.IsApproved) ?? 0,
                ColorHexes = product.Variants?
                    .Where(v => !v.IsDeleted && v.IsActive && !string.IsNullOrWhiteSpace(v.ColorHex))
                    .Select(v => v.ColorHex)
                    .Distinct()
                    .Take(4)
                    .ToList() ?? new List<string>(),
                ColorNames = product.Variants?
                    .Where(v => !v.IsDeleted && v.IsActive && !string.IsNullOrWhiteSpace(v.ColorHex))
                    .Select(v => v.Color)
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .Distinct()
                    .Take(4)
                    .ToList() ?? new List<string>(),
                DefaultVariantId = product.Variants?
                    .Where(v => !v.IsDeleted && v.IsActive && v.Stock > 0)
                    .Select(v => (int?)v.Id)
                    .FirstOrDefault()
            };

            var extras = BuildCardExtras(product);
            card.ColorOptions = extras.Colors;
            card.TotalStock = extras.TotalStock;
            card.SecondaryImageUrl = extras.SecondaryImage;
            card.SizeOptions = extras.Sizes;
            cards.Add(card);
        }

        return cards;
    }
}
