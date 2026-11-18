using TellaStore.Data;
using TellaStore.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace TellaStore.Services;

public interface IProductRatingCacheService
{
    Task UpdateCachedRatingAsync(int productId);
    Task UpdateCachedRatingsAsync(IEnumerable<int> productIds);
}

public class ProductRatingCacheService : IProductRatingCacheService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<ProductRatingCacheService> _logger;

    public ProductRatingCacheService(ApplicationDbContext context, ILogger<ProductRatingCacheService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task UpdateCachedRatingAsync(int productId)
    {
        await UpdateCachedRatingsAsync(new[] { productId });
    }

    public async Task UpdateCachedRatingsAsync(IEnumerable<int> productIds)
    {
        try
        {
            var ids = productIds.Distinct().ToList();
            if (ids.Count == 0)
                return;

            // P1 FIX (F-071 regression): نحسب المتوسط من قاعدة البيانات مباشرة
            // باستعلام تجميعي واحد. الاعتماد على product.Reviews بعد إزالةInclude
            // كان يعطي متوسطًا خاطئًا/فارغًا لأن المراجعات غير المتتبَّعة لا تُحمَّل.
            var stats = await _context.Reviews
                .Where(r => ids.Contains(r.ProductId) && r.IsApproved)
                .GroupBy(r => r.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    Average = (double?)g.Average(r => (double)r.Rating)
                })
                .ToDictionaryAsync(x => x.ProductId, x => x.Average);

            var products = await _context.Products
                .Where(p => ids.Contains(p.Id))
                .ToListAsync();

            foreach (var product in products)
            {
                decimal? newCachedRating = stats.TryGetValue(product.Id, out var avg) && avg.HasValue
                    ? Math.Round((decimal)avg.Value, 2)
                    : null;

                if (product.CachedAverageRating != newCachedRating)
                {
                    product.CachedAverageRating = newCachedRating;
                    _logger.LogInformation(
                        "Updated cached rating for product {ProductId}: {Rating}",
                        product.Id, newCachedRating);
                }
            }

            await _context.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating cached ratings");
            throw;
        }
    }
}
