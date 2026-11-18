using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using TellaStore.Models.ViewModels.Cart;
using TellaStore.Services.Interfaces;

namespace TellaStore.Controllers;

[Route("cart")]
public class CartController : Controller
{
    private readonly ICartService _cartService;
    private readonly IDiscountService _discountService;
    private readonly ILogger<CartController> _logger;

    public CartController(ICartService cartService, IDiscountService discountService,
        ILogger<CartController> logger)
    {
        _cartService = cartService;
        _discountService = discountService;
        _logger = logger;
    }

    [HttpGet("count")]
    public IActionResult Count()
    {
        return Json(new { count = _cartService.GetItemCount() });
    }

    public async Task<IActionResult> Index()
    {
        return View(await _cartService.BuildCartViewModelAsync(_discountService));
    }

    [HttpPost("add"), ValidateAntiForgeryToken]
    public async Task<IActionResult> AddToCart([FromBody] AddToCartRequest request)
    {
        var result = await _cartService.AddToCartAsync(request.VariantId, request.Quantity);
        return Json(new
        {
            success = result.Success,
            message = result.Message,
            cartCount = result.CartCount,
            cartTotal = result.CartTotal,
            cartSubTotal = result.CartSubTotal,
            cartDiscount = result.CartDiscount,
            couponDiscount = result.CouponDiscountAmount,
            couponCode = result.CouponCode
        });
    }

    [HttpPost("update"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateQuantity([FromBody] UpdateQuantityRequest request)
    {
        var result = await _cartService.UpdateQuantityAsync(request.VariantId, request.Quantity);
        return Json(new
        {
            success = result.Success,
            message = result.Message,
            cartCount = result.CartCount,
            cartTotal = result.CartTotal,
            cartSubTotal = result.CartSubTotal,
            cartDiscount = result.CartDiscount,
            couponDiscount = result.CouponDiscountAmount,
            couponCode = result.CouponCode,
            itemTotal = result.ItemTotal
        });
    }

    [HttpPost("remove/{variantId}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveItem(int variantId)
    {
        _cartService.RemoveItem(variantId);
        var model = await _cartService.BuildCartViewModelAsync(_discountService);
        return Json(new
        {
            success = true,
            cartCount = _cartService.GetItemCount(),
            cartTotal = model.Total,
            cartSubTotal = model.SubTotal,
            cartDiscount = model.DiscountAmount,
            couponDiscount = model.CouponDiscountAmount,
            couponCode = model.CouponCode
        });
    }

    [HttpPost("coupon/apply"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplyCoupon([FromBody] ApplyCouponRequest request)
    {
        // P1 FIX: نحدّث أسعار السلة من قاعدة البيانات أولًا (UnitPrice/FinalPrice)
        // حتى يُحسب الكوبون على نفس الأساس الذي سيُحسب به في الطلب.
        await _cartService.BuildCartViewModelAsync(_discountService);

        var result = await _discountService.ValidateCouponAsync(request.Code, _cartService.GetCart());
        if (!result.IsValid)
            return Json(new { success = false, message = result.Message });

        _cartService.SetCouponCode(result.Code!);
        var model = await _cartService.BuildCartViewModelAsync(_discountService);
        return Json(new
        {
            success = true,
            message = result.Message,
            cartTotal = model.Total,
            cartSubTotal = model.SubTotal,
            cartDiscount = model.DiscountAmount,
            couponDiscount = model.CouponDiscountAmount,
            couponCode = model.CouponCode
        });
    }

    [HttpPost("coupon/remove"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveCoupon()
    {
        _cartService.ClearCoupon();
        var model = await _cartService.BuildCartViewModelAsync(_discountService);
        return Json(new
        {
            success = true,
            message = "تم حذف كود الخصم",
            cartTotal = model.Total,
            cartSubTotal = model.SubTotal,
            cartDiscount = model.DiscountAmount,
            couponDiscount = model.CouponDiscountAmount,
            couponCode = model.CouponCode
        });
    }

    [HttpPost("clear"), ValidateAntiForgeryToken]
    public IActionResult Clear()
    {
        _cartService.ClearCart();
        return Json(new { success = true });
    }
}

public record AddToCartRequest(int VariantId, int Quantity);
public record UpdateQuantityRequest(int VariantId, int Quantity);
public record ApplyCouponRequest(string? Code);
