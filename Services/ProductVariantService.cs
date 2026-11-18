using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

/// <summary>
/// F-059 — Handles product variant queries (colors, sizes).
/// Extracted from ProductService to reduce its size and responsibility count.
/// </summary>
public class ProductVariantService : IProductVariantService
{
    private readonly ApplicationDbContext _context;

    public ProductVariantService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<string>> GetAvailableColorsAsync(int? categoryId = null)
    {
        var query = _context.ProductVariants
            .Where(v => !v.IsDeleted && v.IsActive && !v.Product.IsDeleted && v.Product.IsActive);
        if (categoryId.HasValue)
            query = query.Where(v => v.Product.CategoryId == categoryId);
        return await query.Select(v => v.Color).Distinct().OrderBy(c => c).ToListAsync();
    }

    public async Task<List<string>> GetAvailableSizesAsync(int? categoryId = null)
    {
        var query = _context.ProductVariants
            .Where(v => !v.IsDeleted && v.IsActive && !v.Product.IsDeleted && v.Product.IsActive);
        if (categoryId.HasValue)
            query = query.Where(v => v.Product.CategoryId == categoryId);
        return await query.Select(v => v.Size).Distinct().OrderBy(s => s).ToListAsync();
    }
}
