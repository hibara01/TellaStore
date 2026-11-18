using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.OutputCaching;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Home;
using TellaStore.Models.ViewModels.Products;
using TellaStore.Services.Interfaces;

namespace TellaStore.Controllers;

[AllowAnonymous]
// F-042: TODO — Move DbContext queries to a HomePageService
public class HomeController : Controller
{
    private readonly IProductService _productService;
    private readonly IWishlistService _wishlistService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _context;
    private readonly IAppearanceService _appearanceService;

    public HomeController(IProductService productService, 
        IWishlistService wishlistService,
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext context,
        IAppearanceService appearanceService)
    {
        _productService = productService;
        _wishlistService = wishlistService;
        _userManager = userManager;
        _context = context;
        _appearanceService = appearanceService;
    }

// P2 — Output Cache على الصفحة الرئيسية: تخزين نسخة مشتركة بين الزوار
// لتقليل عشرات الاستعلامات عند كل تحميل. البيانات الشخصية (Wishlist)
// يتم تحديثها عبر AJAX منفصل لتجنب تسريب البيانات بين المستخدمين.
[Microsoft.AspNetCore.OutputCaching.OutputCache(PolicyName = "catalog")]
// F-061: Consolidated — Merged 3 category queries into 1, projection for testimonials
    public async Task<IActionResult> Index()
{
    // EF Core DbContext is not thread-safe — run all queries sequentially
    // ملحوظة (تحسين UX): بنجيب مجموعة أكبر من كل قسم (24 بدل 8) عشان نقدر نستبعد
    // أي منتج اتعرض قبل كده في سيكشن أعلى في نفس الصفحة، ومنعرضوش تاني تحت.
    // بيمنع تكرار نفس المنتج في Featured + Best Sellers + قسم فرعي + وصل حديثًا.
    const int rowsToConsider = 24;
    var usedProductIds = new HashSet<int>();

    var featuredEntities = await _productService.GetFeaturedProductsAsync(rowsToConsider);
    var latestEntities   = await _productService.GetLatestProductsAsync(rowsToConsider);
    var parentCategories = await _context.Categories
        .Include(c => c.SubCategories.Where(s => s.IsActive && !s.IsDeleted))
        .Where(c => c.ParentCategoryId == null && c.IsActive && !c.IsDeleted)
        .OrderBy(c => c.SortOrder)
        .ToListAsync();
    var activeDiscounts = await _context.Discounts
        .Where(d => d.IsActive && !d.IsDeleted
            && DateTime.UtcNow >= d.StartDate
            && DateTime.UtcNow <= d.EndDate)
        .ToListAsync();
    // Use CachedSalesCount instead of live aggregation on OrderItems for better performance
    var bestSellerEntities = await _context.Products
        .Where(p => p.IsActive && !p.IsDeleted)
        .OrderByDescending(p => p.CachedSalesCount)
        .Select(p => p.Id)
        .Take(rowsToConsider)
        .ToListAsync();

    // ترتيب أولوية منع التكرار: Featured أولاً (أعلى قيمة تسويقية)، بعدين Best
    // Sellers، بعدين أقسام الفئات، وأخيرًا "وصل حديثًا". أول سيكشن ياخد المنتج
    // بيحجزه (usedProductIds.Add بيرجع false لو محجوز فيتفلتر من اللي بعده).
    var featuredFinal = featuredEntities.Where(p => usedProductIds.Add(p.Id)).Take(8).ToList();
    // صور بطاقات "تسوق حسب القسم" جاية من إعدادات المظهر (قابلة للتعديل من لوحة التحكم)
    var appearance = await _appearanceService.GetSettingsAsync();
    var categoryImages = new List<string>
    {
        appearance.CategoryImage1Url ?? Url.Content("~/images/category-placeholder-1.jpg"),
        appearance.CategoryImage2Url ?? Url.Content("~/images/category-placeholder-2.jpg"),
        appearance.CategoryImage3Url ?? Url.Content("~/images/category-placeholder-3.jpg")
    };

    // P2 — Wishlist data removed from cached HTML to prevent privacy leak
    // Wishlist state is now loaded client-side via AJAX endpoint

    // Best Sellers: بنستبعد أي منتج اتاخد قبل كده في Featured (usedProductIds)
    var bestSellerIdsFinal = bestSellerEntities.Where(id => usedProductIds.Add(id)).Take(8).ToList();

    // P2 — جلب منتجات Best Sellers دفعة واحدة (بـ AsSplitQuery لتفادي Cartesian)
    var bestSellerProducts = bestSellerIdsFinal.Any()
        ? await _context.Products
            .Where(p => bestSellerIdsFinal.Contains(p.Id))
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Include(p => p.Reviews)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync()
        : new List<Product>();

    // P2 — جلب منتجات أقسام الصفحة الرئيسية (loop الأقسام) مسبقًا لتجميع كل المنتجات
    // بنجيب مجموعة أكبر (rowsToConsider) من كل قسم عشان نقدر نستبعد المنتجات
    // اللي ظهرت قبل كده في Featured/Best Sellers أو في قسم سابق في نفس اللوب.
    // F-061: Single query for all category products instead of 3 sequential queries
    var allCategoryIds = parentCategories.Take(3).SelectMany(c =>
        (c.SubCategories?.Select(s => s.Id) ?? new List<int>()).Append(c.Id)).ToList();
    var allCategoryProducts = await _context.Products
        .Where(p => p.IsActive && !p.IsDeleted && allCategoryIds.Contains(p.CategoryId))
        .Include(p => p.Images)
        .Include(p => p.Variants)
        .Include(p => p.Reviews)
        .OrderByDescending(p => p.IsFeatured)
        .ThenByDescending(p => p.CreatedAt)
        .AsNoTracking()
        .AsSplitQuery()
        .Take(rowsToConsider * 3)
        .ToListAsync();

    // Group products by category in memory
    var productSectionsRaw = new List<(Category Category, List<Product> Products)>();
    foreach (var category in parentCategories.Take(3))
    {
        var categoryIds = category.SubCategories?.Select(c => c.Id).Append(category.Id).ToList()
            ?? new List<int> { category.Id };
        var products = allCategoryProducts
            .Where(p => categoryIds.Contains(p.CategoryId) && usedProductIds.Add(p.Id))
            .Take(8)
            .ToList();

        if (products.Any())
            productSectionsRaw.Add((category, products));
    }

    // "وصل حديثًا": آخر سيكشن في ترتيب الأولوية — بيستبعد كل اللي اتعرض قبله
    var latestFinal = latestEntities.Where(p => usedProductIds.Add(p.Id)).Take(8).ToList();

    // قسم "آراء العملاء" — أحدث التقييمات المعتمدة بتقييم 4 نجوم فأكثر ومعاها تعليق فعلي
    // F-061: Use projection instead of Include+Include for testimonials
    var testimonials = await _context.Reviews
        .Where(r => r.IsApproved && !r.IsDeleted && r.Rating >= 4 && r.Comment != null && r.Comment != "")
        .OrderByDescending(r => r.CreatedAt)
        .Take(6)
        .Select(r => new TestimonialViewModel
        {
            CustomerName = !string.IsNullOrWhiteSpace(r.User.FullName) ? r.User.FullName : (r.User.FirstName ?? "عميل طِلّة"),
            ProductName = r.Product.Name,
            Rating = r.Rating,
            Comment = r.Comment!,
            CreatedAt = r.CreatedAt
        })
        .AsNoTracking()
        .ToListAsync();

    // P2 — N+1 fix: جمع كل المنتجات الفريدة مرة واحدة، وبناء كل البطاقات بـ استعلام خصم موحّد واحد
    var allProducts = featuredFinal
        .Concat(latestFinal)
        .Concat(bestSellerProducts)
        .Concat(productSectionsRaw.SelectMany(s => s.Products))
        .GroupBy(p => p.Id)
        .Select(g => g.First())
        .ToList();

    var cardCache = await _productService.ToCardViewModelsAsync(allProducts);
    var cardLookup = cardCache.ToDictionary(c => c.Id);

    var featuredCards = featuredFinal
        .Select(p => cardLookup.TryGetValue(p.Id, out var c) ? c : null!)
        .Where(c => c != null).ToList();

    var latestCards = latestFinal
        .Select(p => cardLookup.TryGetValue(p.Id, out var c) ? c : null!)
        .Where(c => c != null).ToList();

    var bestSellerCards = bestSellerIdsFinal
        .Select(id => bestSellerProducts.FirstOrDefault(p => p.Id == id))
        .Where(p => p != null)
        .Select(p => cardLookup.TryGetValue(p!.Id, out var c) ? c : null!)
        .Where(c => c != null).ToList();

    var productSections = new List<HomeProductSectionViewModel>();
    foreach (var (category, products) in productSectionsRaw)
    {
        var cards = products
            .Select(p => cardLookup.TryGetValue(p.Id, out var c) ? c : null!)
            .Where(c => c != null).ToList();

        productSections.Add(new HomeProductSectionViewModel
        {
            CategoryId = category.Id,
            Title = category.Name,
            Subtitle = $"اختيارات مختارة من قسم {category.Name}",
            Products = cards
        });
    }

    var model = new HomeViewModel
    {
        FeaturedProducts = featuredCards,
        LatestProducts = latestCards,
        BestSellerProducts = bestSellerCards,
        ProductSections = productSections,
        ParentCategories = parentCategories,
        ActiveDiscounts = activeDiscounts,
        CategoryImages = categoryImages,
        Testimonials = testimonials
    };
    return View(model);
}
    // F-014: Legal pages
    public IActionResult Terms() => View();
    public IActionResult Returns() => View();
    public IActionResult ShippingPolicy() => View();
    public IActionResult Privacy() => View();

    // صفحات معلوماتية مرتبطة بالـsitemap (كانت 404 — لا Actions ولا Views)
    public IActionResult About() => View();
    public IActionResult Contact() => View();
    public IActionResult FAQ() => View();

    public IActionResult Error() => View();
}
