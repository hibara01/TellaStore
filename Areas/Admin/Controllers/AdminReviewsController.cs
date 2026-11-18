using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services;

namespace TellaStore.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class AdminReviewsController : AdminBaseController
{
    private readonly IProductRatingCacheService _ratingCacheService;
    private new readonly ILogger<AdminReviewsController> _logger;

    public AdminReviewsController(ApplicationDbContext context, IDistributedCache cache, IProductRatingCacheService ratingCacheService, ILogger<AdminReviewsController> logger)
        : base(context, cache, logger)
    {
        _ratingCacheService = ratingCacheService;
        _logger = logger;
    }

    public async Task<IActionResult> Index(bool? approved = null, int page = 1)
    {
        const int pageSize = 20;
        var query = _context.Reviews
            .Include(r => r.User).Include(r => r.Product)
            .Where(r => !r.IsDeleted)
            .AsQueryable();

        if (approved.HasValue)
            query = query.Where(r => r.IsApproved == approved);

        ViewBag.Filter = approved;
        var totalCount = await query.CountAsync();
        var reviews = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        
        ViewBag.CurrentPage = page;
        ViewBag.TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        ViewBag.TotalCount = totalCount;
        return View(reviews);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var review = await _context.Reviews.FindAsync(id);
        if (review == null || review.IsDeleted)
        {
            TempData["Error"] = "التقييم غير موجود";
        }
        else
        {
            review.IsApproved = true;
            await _context.SaveChangesAsync();

            // Update the product's cached average rating now that a new review is approved
            await _ratingCacheService.UpdateCachedRatingAsync(review.ProductId);

            TempData["Success"] = "تمت الموافقة على التقييم";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var review = await _context.Reviews.FindAsync(id);
        if (review == null || review.IsDeleted)
        {
            TempData["Error"] = "التقييم غير موجود";
        }
        else
        {
            var productId = review.ProductId;
            review.IsDeleted = true;
            await _context.SaveChangesAsync();

            // Recalculate the product's cached average rating after a review is removed
            await _ratingCacheService.UpdateCachedRatingAsync(productId);

            TempData["Success"] = "تم حذف التقييم بنجاح";
        }
        return RedirectToAction(nameof(Index));
    }
}
