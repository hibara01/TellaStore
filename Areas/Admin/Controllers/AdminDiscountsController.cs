using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;

namespace TellaStore.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class AdminDiscountsController : AdminBaseController
{
    private readonly IDiscountService _discountService;
    private new readonly ILogger<AdminDiscountsController> _logger;

    public AdminDiscountsController(IDiscountService discountService, ApplicationDbContext context, IDistributedCache cache, ILogger<AdminDiscountsController> logger) : base(context, cache, logger)
    {
        _discountService = discountService;
        _logger = logger;
    }

    public async Task<IActionResult> Index(int page = 1)
    {
        const int pageSize = 20;
        var allDiscounts = await _discountService.GetAllDiscountsAsync();
        var totalCount = allDiscounts.Count();
        var pagedDiscounts = allDiscounts
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();
        
        ViewBag.CurrentPage = page;
        ViewBag.TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        ViewBag.TotalCount = totalCount;
        return View(pagedDiscounts);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var model = new DiscountFormViewModel
        {
            Target = DiscountTarget.AllStore,
            Type = DiscountType.Percentage
        };
        await PopulateDiscountLookupsAsync(model);
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DiscountFormViewModel model)
    {
        // Use the async version that properly awaits DB checks (e.g. duplicate code check)
        await ValidateDiscountModelAsync(model);

        if (!ModelState.IsValid)
        {
            await PopulateDiscountLookupsAsync(model);
            return View(model);
        }

        try
        {
            await _discountService.CreateDiscountAsync(model);
            TempData["Success"] = "تم إضافة الخصم بنجاح";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating discount");
            ModelState.AddModelError(string.Empty, ex.Message);
            await PopulateDiscountLookupsAsync(model);
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var discount = await _discountService.GetDiscountByIdAsync(id);
        if (discount == null) return NotFound();

        var model = new DiscountFormViewModel
        {
            Id = discount.Id,
            Name = discount.Name,
            Target = discount.Target,
            Type = discount.Type,
            Value = discount.Value,
            Code = discount.Code,
            MinimumOrderAmount = discount.MinimumOrderAmount,
            MaxUsageCount = discount.MaxUsageCount,
            StartDate = discount.StartDate,
            EndDate = discount.EndDate,
            IsActive = discount.IsActive,
            ProductId = discount.ProductId,
            CategoryId = discount.CategoryId
        };
        await PopulateDiscountLookupsAsync(model);
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, DiscountFormViewModel model)
    {
        // Use the async version that properly awaits DB checks (e.g. duplicate code check)
        await ValidateDiscountModelAsync(model);

        if (!ModelState.IsValid)
        {
            await PopulateDiscountLookupsAsync(model);
            return View(model);
        }

        try
        {
            await _discountService.UpdateDiscountAsync(id, model);
            TempData["Success"] = "تم تحديث الخصم بنجاح";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating discount");
            ModelState.AddModelError(string.Empty, ex.Message);
            await PopulateDiscountLookupsAsync(model);
            return View(model);
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, [FromBody] ToggleActiveRequest req)
    {
        var discount = await _context.Discounts.FindAsync(id);
        if (discount == null) return NotFound();
        discount.IsActive = req?.IsActive ?? !discount.IsActive;
        await _context.SaveChangesAsync();
        return Json(new { success = true });
    }

    public class ToggleActiveRequest
    {
        public bool IsActive { get; set; }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (!Request.HasFormContentType || Request.Form["confirm"] != "true")
        {
            TempData["Error"] = "لم يتم تأكيد الحذف";
            return RedirectToAction(nameof(Index));
        }
        try
        {
            await _discountService.DeleteDiscountAsync(id);
            TempData["Success"] = "تم حذف الخصم";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Validates the discount form model and populates ModelState with any errors.
    /// Uses async DB calls (AnyAsync) to properly check for duplicate coupon codes.
    /// This is the ONLY validation method — the old sync ValidateDiscountModel was removed.
    /// </summary>
    private async Task ValidateDiscountModelAsync(DiscountFormViewModel model)
    {
        if (!model.StartDate.HasValue)
            ModelState.AddModelError("StartDate", "تاريخ البدء مطلوب");
        if (!model.EndDate.HasValue)
            ModelState.AddModelError("EndDate", "تاريخ الانتهاء مطلوب");

        if (model.StartDate.HasValue && model.EndDate.HasValue && model.EndDate <= model.StartDate)
            ModelState.AddModelError("EndDate", "تاريخ الانتهاء يجب أن يكون بعد تاريخ البداية");

        if (model.Target == DiscountTarget.Product && !model.ProductId.HasValue)
            ModelState.AddModelError("ProductId", "يجب اختيار منتج للخصم");

        if (model.Target == DiscountTarget.Category && !model.CategoryId.HasValue)
            ModelState.AddModelError("CategoryId", "يجب اختيار قسم للخصم");

        if (model.Type == DiscountType.Percentage && (model.Value < 0 || model.Value > 100))
            ModelState.AddModelError("Value", "نسبة الخصم يجب أن تكون بين 0 و 100");

        if (model.Type != DiscountType.Percentage && model.Type != DiscountType.FixedAmount)
            ModelState.AddModelError("Type", "نوع الخصم غير صحيح");

        if (model.MinimumOrderAmount.HasValue && model.MinimumOrderAmount.Value < 0)
            ModelState.AddModelError("MinimumOrderAmount", "الحد الأدنى للطلب لا يمكن أن يكون أقل من صفر");

        if (!string.IsNullOrWhiteSpace(model.Code))
        {
            var normalizedCode = model.Code.Trim().ToUpperInvariant();

            // Async DB check — avoids blocking the thread and correctly awaits the result
            var exists = await _context.Discounts.AnyAsync(d =>
                !d.IsDeleted &&
                d.Code != null &&
                d.Code.ToUpper() == normalizedCode &&
                (!model.Id.HasValue || d.Id != model.Id.Value));

            if (exists)
                ModelState.AddModelError("Code", "كود الخصم مستخدم بالفعل");

            // Normalize the code before saving
            model.Code = normalizedCode;
        }
    }

    private async Task PopulateDiscountLookupsAsync(DiscountFormViewModel model)
    {
        model.Products = await _context.Products.Where(p => !p.IsDeleted && p.IsActive).ToListAsync();
        model.Categories = await _context.Categories.Where(c => !c.IsDeleted && c.IsActive).ToListAsync();
    }
}
