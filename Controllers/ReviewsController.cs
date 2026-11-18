using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;

namespace TellaStore.Controllers;

[Authorize]
public class ReviewsController : Controller
{
    private readonly IReviewService _reviewService;
    private readonly UserManager<ApplicationUser> _userManager;

    public ReviewsController(IReviewService reviewService, UserManager<ApplicationUser> userManager)
    {
        _reviewService = reviewService;
        _userManager = userManager;
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int productId, int rating, string? comment)
    {
        var userId = _userManager.GetUserId(User)!;

        var success = await _reviewService.SubmitReviewAsync(userId, productId, rating, comment);

        if (!success)
        {
            TempData["Error"] = "تعذر إرسال التقييم. يرجى التأكد من استلام المنتج، وعدم تقييمه مسبقًا، وأن التعليق لا يتجاوز 1000 حرف.";
            return RedirectToAction("Details", "Products",
                new { slug = await _reviewService.GetProductSlugAsync(productId) });
        }

        TempData["Success"] = "شكرًا! تم استلام تقييمك وهو قيد المراجعة حاليًا";
        return RedirectToAction("Details", "Products",
            new { slug = await _reviewService.GetProductSlugAsync(productId) });
    }
}
