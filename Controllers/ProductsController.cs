using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.OutputCaching;
using X.PagedList;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Products;
using TellaStore.Services.Interfaces;

namespace TellaStore.Controllers;

[AllowAnonymous]
// F-042: TODO — Move remaining DbContext queries to ProductService
public class ProductsController : Controller
{
    private readonly IProductService _productService;
    private readonly IDiscountService _discountService;
    private readonly IWishlistService _wishlistService;
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public ProductsController(IProductService productService, IDiscountService discountService,
        IWishlistService wishlistService, ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _productService = productService;
        _discountService = discountService;
        _wishlistService = wishlistService;
        _context = context;
        _userManager = userManager;
    }

    // P2 — Output Cache على قائمة المنتجات: نسخة لكل مجموعة فلاتر + Cookie (جلسة المستخدم)

    public async Task<IActionResult> Index([FromQuery] ProductFilterViewModel filter)
    {
        if (!string.IsNullOrEmpty(filter.CategorySlug) && !filter.CategoryId.HasValue)
        {
            var cat = await _context.Categories
                .FirstOrDefaultAsync(c => c.Slug == filter.CategorySlug && !c.IsDeleted);
            if (cat != null)
            {
                filter.CategoryId = cat.Id;
            }
            else
            {
                // Category not found - return empty result instead of showing all products
                var emptyModel = new ProductListViewModel
                {
                    Products = new StaticPagedList<ProductCardViewModel>(new List<ProductCardViewModel>(), 1, 12, 0),
                    Filter = filter,
                    Categories = await _context.Categories
                        .Where(c => !c.IsDeleted && c.IsActive).OrderBy(c => c.SortOrder).ToListAsync(),
                    AvailableColors = new List<string>(),
                    AvailableSizes = new List<string>()
                };
                return View(emptyModel);
            }
        }

        var productEntities = await _productService.GetProductsAsync(
            filter.CategoryId, filter.SearchTerm, filter.Color, filter.Size,
            filter.Season, filter.MinPrice, filter.MaxPrice,
            filter.IsFeatured, false, filter.SortBy, filter.Page, 12,
            filter.MinRating, filter.InStockOnly);

        var userId = _userManager.GetUserId(User);
        var wishlistIds = userId != null
            ? await _wishlistService.GetWishlistProductIdsAsync(userId)
            : new HashSet<int>();

        // P2 — N+1 fix: بناء كل البطاقات بـ استعلام خصم موحّد واحد بدل N×3 استعلامات
        var cardList = await _productService.ToCardViewModelsAsync(productEntities.ToList());
        foreach (var card in cardList)
            card.IsInWishlist = wishlistIds.Contains(card.Id);

        var pagedCards = new StaticPagedList<ProductCardViewModel>(
            cardList,
            productEntities.PageNumber,
            productEntities.PageSize,
            productEntities.TotalItemCount);

        var model = new ProductListViewModel
        {
            Products = pagedCards,
            Filter = filter,
            Categories = await _context.Categories
                .Where(c => !c.IsDeleted && c.IsActive).OrderBy(c => c.SortOrder).ToListAsync(),
            AvailableColors = await _productService.GetAvailableColorsAsync(filter.CategoryId),
            AvailableSizes = await _productService.GetAvailableSizesAsync(filter.CategoryId)
        };

        return View(model);
    }

    // PHASE 5 — Autocomplete للبحث (audit §14 Search): اقتراحات فورية بأقل استعلام.
    // يعتمد على Contains (سيُحسَّن لاحقاً بـ full-text عند تفعيل pg_trgm)؛ AsNoTracking + Top 8.
    [HttpGet("products/search-suggest")]
    public async Task<IActionResult> SearchSuggest([FromQuery] string term)
    {
        if (string.IsNullOrWhiteSpace(term) || term.Trim().Length < 2)
            return Json(Array.Empty<object>());

        var termTrimmed = term.Trim();

        var results = await _context.Products
            .Where(p => !p.IsDeleted && p.IsActive
                && (p.Name.Contains(termTrimmed)
                    || (p.Description != null && p.Description.Contains(termTrimmed))))
            .OrderByDescending(p => p.CachedAverageRating.HasValue)
            .ThenByDescending(p => p.CachedAverageRating)
            .Take(8)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Slug,
                Image = p.Images.Where(i => i.IsMain).Select(i => i.ImageUrl).FirstOrDefault()
                        ?? p.Images.Select(i => i.ImageUrl).FirstOrDefault(),
                p.BasePrice
            })
            .AsNoTracking()
            .ToListAsync();

        return Json(results);
    }

    [HttpGet("products/quick-view/{id:int}")]
    public async Task<IActionResult> QuickView(int id)
    {
        var product = await _context.Products
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id && p.IsActive && !p.IsDeleted);

        if (product == null) return NotFound();

        var finalPrice = await _discountService.GetDiscountedPriceAsync(product.Id, product.BasePrice);
        var mainImage = product.Images?.FirstOrDefault(i => i.IsMain)?.ImageUrl
                     ?? product.Images?.FirstOrDefault()?.ImageUrl;

        var activeVariants = product.Variants
            .Where(v => v.IsActive && !v.IsDeleted)
            .OrderBy(v => v.Color).ThenBy(v => v.Size)
            .ToList();

        var images = product.Images?
            .OrderBy(i => i.SortOrder)
            .Select(i => i.ImageUrl)
            .ToList() ?? new();

        var colors = activeVariants
            .Select(v => v.Color)
            .Distinct()
            .ToList();

        var sizes = activeVariants
            .Select(v => v.Size)
            .Distinct()
            .ToList();

        var inStock = activeVariants.Any(v => v.Stock > 0);

        return Json(new
        {
            id = product.Id,
            name = product.Name,
            slug = product.Slug,
            description = product.Description ?? "",
            image = mainImage,
            images,
            basePrice = product.BasePrice,
            finalPrice,
            originalPrice = product.BasePrice,
            hasDiscount = finalPrice < product.BasePrice,
            inStock,
            colors,
            sizes,
            variants = activeVariants.Select(v => new
            {
                id = v.Id,
                color = v.Color,
                colorHex = v.ColorHex,
                size = v.Size,
                stock = v.Stock
            })
        });
    }

    // P1 FIX: مسار slug صديق لمحركات البحث — كان الروابط /products/{slug} تُنتج 404
    // (المستخدمة في search.js و quick-view) بينما فقط ?slug= يعمل
    [HttpGet("products/{slug}")]
    public async Task<IActionResult> Details(string slug)
    {
        var product = await _productService.GetProductBySlugAsync(slug);
        if (product == null) return NotFound();

        var userId = _userManager.GetUserId(User);
        var finalPrice = await _discountService.GetDiscountedPriceAsync(product.Id, product.BasePrice);

        bool canReview = false;
        if (userId != null)
        {
            var hasBought = await _context.OrderItems
                .AnyAsync(oi => oi.ProductId == product.Id && oi.Order.UserId == userId
                    && oi.Order.Status == OrderStatus.Delivered);
            var hasReviewed = await _context.Reviews
                .AnyAsync(r => r.ProductId == product.Id && r.UserId == userId);
            canReview = hasBought && !hasReviewed;
        }

        var relatedEntities = await _productService.GetRelatedProductsAsync(product.Id, 4);
        // P2 — N+1 fix: بناء بطاقات المنتجات المرتبطة بـ استعلام خصم موحّد
        var relatedCards = await _productService.ToCardViewModelsAsync(relatedEntities);
        if (userId != null)
        {
            // F-036: Batch wishlist check instead of N+1 per product
            var wishlistIds = await _wishlistService.GetWishlistProductIdsAsync(userId);
            foreach (var card in relatedCards)
                card.IsInWishlist = wishlistIds.Contains(card.Id);
        }

        var model = new ProductDetailsViewModel
        {
            Product = product,
            Variants = product.Variants.Where(v => v.IsActive && !v.IsDeleted).ToList(),
            AvailableColors = product.Variants
                .Where(v => v.IsActive && !v.IsDeleted).Select(v => v.Color).Distinct().ToList(),
            FinalPrice = finalPrice,
            HasDiscount = finalPrice < product.BasePrice,
            OriginalPrice = product.BasePrice,
            Reviews = product.Reviews.Where(r => r.IsApproved).ToList(),
            AverageRating = product.AverageRating,
            IsInWishlist = userId != null && await _wishlistService.IsInWishlistAsync(userId, product.Id),
            CanReview = canReview,
            RelatedProducts = relatedCards
        };

        return View(model);
    }
    [HttpGet("products/recently-viewed")]
    public async Task<IActionResult> RecentlyViewed([FromQuery] string ids)
    {
        if (string.IsNullOrEmpty(ids)) return Content("");

        var idList = ids.Split(',')
            .Select(s => int.TryParse(s, out var n) ? n : 0)
            .Where(n => n > 0)
            .Take(6)
            .ToList();

        var products = await _context.Products
            .Where(p => idList.Contains(p.Id) && p.IsActive && !p.IsDeleted)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Include(p => p.Reviews)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync();

        // Preserve original order from localStorage
        products = idList.Select(id => products.FirstOrDefault(p => p.Id == id))
                         .Where(p => p != null).ToList()!;

        var userId = _userManager.GetUserId(User);
        var wishlistIds = userId != null
            ? await _wishlistService.GetWishlistProductIdsAsync(userId)
            : new HashSet<int>();

        // P2 — N+1 fix: بناء البطاقات بـ استعلام خصم موحّد واحد
        var cards = await _productService.ToCardViewModelsAsync(products);
        foreach (var card in cards)
            card.IsInWishlist = wishlistIds.Contains(card.Id);

        return PartialView("_RecentlyViewedCards", cards);
    }
}
