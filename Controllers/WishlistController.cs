using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Products;
using TellaStore.Services.Interfaces;

namespace TellaStore.Controllers;

[Authorize]
[Route("wishlist")]
public class WishlistController : Controller
{
    private readonly IWishlistService _wishlistService;
    private readonly IProductService _productService;
    private readonly UserManager<ApplicationUser> _userManager;

    public WishlistController(IWishlistService wishlistService,
        IProductService productService,
        UserManager<ApplicationUser> userManager)
    {
        _wishlistService = wishlistService;
        _productService = productService;
        _userManager = userManager;
    }

    [HttpGet("count"), AllowAnonymous]
    public async Task<IActionResult> Count()
    {
        if (User.Identity?.IsAuthenticated != true)
            return Json(new { count = 0 });

        var userId = _userManager.GetUserId(User)!;
        var count = await _wishlistService.GetCountAsync(userId);
        return Json(new { count });
    }

    [HttpGet("ids"), AllowAnonymous]
    public async Task<IActionResult> GetIds()
    {
        if (User.Identity?.IsAuthenticated != true)
            return Json(new List<int>());

        var userId = _userManager.GetUserId(User)!;
        var ids = await _wishlistService.GetWishlistProductIdsAsync(userId);
        return Json(ids);
    }

    public async Task<IActionResult> Index()
    {
        var userId = _userManager.GetUserId(User)!;
        var entities = await _wishlistService.GetWishlistAsync(userId);
        
        // F-027: Batch ToCardViewModel to avoid N+1 queries
        var cards = await _productService.ToCardViewModelsAsync(entities);
        foreach (var card in cards)
            card.IsInWishlist = true;
        
        return View(cards);
    }


[HttpPost("clear"), ValidateAntiForgeryToken]
public async Task<IActionResult> Clear()
{
    var userId = _userManager.GetUserId(User)!;
    await _wishlistService.ClearWishlistAsync(userId);
    TempData["Success"] = "تم مسح المفضلة بنجاح";
    return RedirectToAction(nameof(Index));
}


    [HttpPost("toggle/{productId}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int productId)
    {
        var userId = _userManager.GetUserId(User)!;
        var isAdded = await _wishlistService.ToggleAsync(userId, productId);
        return Json(new
        {
            success = true,
            isAdded,
            wishlistCount = await _wishlistService.GetCountAsync(userId)
        });
    }
}
