using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

public class ReviewService : IReviewService
{
    private readonly ApplicationDbContext _context;
    private readonly IProductRatingCacheService _ratingCache;

    public ReviewService(ApplicationDbContext context, IProductRatingCacheService ratingCache)
    {
        _context = context;
        _ratingCache = ratingCache;
    }

    public async Task<bool> SubmitReviewAsync(string userId, int productId, int rating, string? comment)
    {
        // Validate comment length
        if (!string.IsNullOrEmpty(comment) && comment.Length > 1000)
            return false;

        // Verify purchase
        var hasBought = await _context.OrderItems
            .AnyAsync(oi => oi.ProductId == productId
                && oi.Order.UserId == userId
                && oi.Order.Status == OrderStatus.Delivered);

        if (!hasBought)
            return false;

        // Check not already reviewed
        var alreadyReviewed = await _context.Reviews
            .AnyAsync(r => r.ProductId == productId && r.UserId == userId);

        if (alreadyReviewed)
            return false;

        _context.Reviews.Add(new Review
        {
            ProductId = productId,
            UserId = userId,
            Rating = Math.Clamp(rating, 1, 5),
            Comment = comment?.Length > 1000 ? comment.Substring(0, 1000) : comment,
            IsVerifiedPurchase = true,
            IsApproved = false
        });

        // P1 FIX: المراجعة الجديدة غير معتمدة بعد، فلا تؤثر على المتوسط المخزّن؛
        // نستخدم نفس خدمة كاش التقييمات لضمان اتساق المنطق (null = لا توجد مراجعات معتمدة).
        await _context.SaveChangesAsync();
        await _ratingCache.UpdateCachedRatingAsync(productId);

        return true;
    }

    public async Task<string> GetProductSlugAsync(int productId)
    {
        return await _context.Products
            .Where(p => p.Id == productId)
            .Select(p => p.Slug)
            .FirstOrDefaultAsync() ?? string.Empty;
    }
}
