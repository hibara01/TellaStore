using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Helpers;

namespace TellaStore.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class AdminCategoriesController : AdminBaseController
{
    // لازم يطابق المفتاح المستخدم في Views/Shared/_Layout.cshtml
    private const string NavCategoriesCacheKey = "nav_categories_v1";
    private readonly IDistributedCache _cache;
    private new readonly ILogger<AdminCategoriesController> _logger;

    public AdminCategoriesController(ApplicationDbContext context, IDistributedCache cache, ILogger<AdminCategoriesController> logger) : base(context, cache, logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<IActionResult> Index(int page = 1)
    {
        const int pageSize = 20;
        var query = _context.Categories
            .Where(c => c.ParentCategoryId == null && !c.IsDeleted)
            .Include(c => c.SubCategories.Where(s => !s.IsDeleted))
            .OrderBy(c => c.SortOrder);
        
        var totalCount = await query.CountAsync();
        var categories = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        
        ViewBag.CurrentPage = page;
        ViewBag.TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        ViewBag.TotalCount = totalCount;
        
        return View(categories);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CategoryFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "يرجى تصحيح الأخطاء في النموذج";
            return RedirectToAction(nameof(Index));
        }

        // generate slug and ensure uniqueness for categories
        var baseSlug = string.IsNullOrEmpty(model.Slug) ? SlugHelper.GenerateSlug(model.Name) : model.Slug;
        var slug = baseSlug;
        int suffix = 0;
        while (await _context.Categories.AnyAsync(c => c.Slug == slug))
        {
            suffix++;
            slug = $"{baseSlug}-{suffix}";
        }

        var category = new Category
        {
            Name = model.Name,
            Slug = slug,
            Description = model.Description,
            ImageUrl = model.ImageUrl,
            ParentCategoryId = model.ParentCategoryId,
            SortOrder = model.SortOrder,
            IsActive = model.IsActive
        };

        try
        {
            _context.Categories.Add(category);
            await _context.SaveChangesAsync();
            await _cache.RemoveAsync(NavCategoriesCacheKey);
            TempData["Success"] = "تم إضافة القسم بنجاح";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating category: {CategoryName}", model.Name);
            TempData["Error"] = "تعذر إضافة القسم. تأكد من صحة البيانات.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(CategoryFormViewModel model)
    {
        var category = await _context.Categories.FindAsync(model.Id);
        if (category == null) return NotFound();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "صيغة البيانات غير صحيحة";
            return RedirectToAction(nameof(Index));
        }

        if (model.ParentCategoryId == model.Id)
        {
            TempData["Error"] = "لا يمكن أن يكون القسم تابعًا لنفسه";
            return RedirectToAction(nameof(Index));
        }

        var ancestorId = model.ParentCategoryId;
        var visited = new HashSet<int>();
        while (ancestorId.HasValue && visited.Add(ancestorId.Value))
        {
            if (ancestorId.Value == model.Id)
            {
                TempData["Error"] = "لا يمكن نقل القسم تحت أحد أقسامه الفرعية";
                return RedirectToAction(nameof(Index));
            }

            ancestorId = await _context.Categories
                .Where(c => c.Id == ancestorId.Value)
                .Select(c => c.ParentCategoryId)
                .FirstOrDefaultAsync();
        }

        try
        {
            category.Name = model.Name;
            category.Description = model.Description;
            category.ImageUrl = model.ImageUrl;
            category.ParentCategoryId = model.ParentCategoryId;
            category.IsActive = model.IsActive;
            category.SortOrder = model.SortOrder;
            await _context.SaveChangesAsync();
            await _cache.RemoveAsync(NavCategoriesCacheKey);
            TempData["Success"] = "تم تحديث القسم بنجاح";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating category: {CategoryId}", model.Id);
            TempData["Error"] = "تعذر تحديث القسم. تأكد من صحة البيانات.";
        }
        return RedirectToAction(nameof(Index));
    }

[HttpPost, ValidateAntiForgeryToken]
public async Task<IActionResult> Delete(int id)
{
    var category = await _context.Categories.FindAsync(id);
    if (category == null || category.IsDeleted)
    {
        TempData["Error"] = "القسم غير موجود";
        return RedirectToAction(nameof(Index));
    }

    // Get IDs of all subcategories under this parent
    var subCategoryIds = await _context.Categories
        .Where(c => c.ParentCategoryId == id && !c.IsDeleted)
        .Select(c => c.Id)
        .ToListAsync();

    // Check if parent OR any subcategory has active products
    var hasProducts = await _context.Products
        .AnyAsync(p => !p.IsDeleted &&
                       (p.CategoryId == id || subCategoryIds.Contains(p.CategoryId)));

    if (hasProducts)
    {
        TempData["Error"] = "لا يمكن حذف قسم يحتوي على منتجات (بما فيها الأقسام الفرعية)";
        return RedirectToAction(nameof(Index));
    }

    // Soft-delete subcategories first
    if (subCategoryIds.Any())
    {
        var subCategories = await _context.Categories
            .Where(c => subCategoryIds.Contains(c.Id))
            .ToListAsync();
        subCategories.ForEach(c => c.IsDeleted = true);
    }

    try
    {
        category.IsDeleted = true;
        await _context.SaveChangesAsync();
        await _cache.RemoveAsync(NavCategoriesCacheKey);
        TempData["Success"] = "تم حذف القسم وجميع أقسامه الفرعية";
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Error deleting category: {CategoryId}", id);
        TempData["Error"] = "تعذر حذف القسم. حاول مرة أخرى.";
    }

    return RedirectToAction(nameof(Index));
}

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, [FromBody] ToggleActiveRequest req)
    {
        var category = await _context.Categories.FindAsync(id);
        if (category == null) return NotFound();

        try
        {
            category.IsActive = req?.IsActive ?? category.IsActive;
            await _context.SaveChangesAsync();
            await _cache.RemoveAsync(NavCategoriesCacheKey);
            return Json(new { success = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error toggling category active status: {CategoryId}", id);
            return Json(new { success = false, message = "حدث خطأ أثناء تحديث الحالة." });
        }
    }

    public class ToggleActiveRequest
    {
        public bool IsActive { get; set; }
    }
}
