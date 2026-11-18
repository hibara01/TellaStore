using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;
using TellaStore.Settings;

namespace TellaStore.Services;

/// <summary>
/// F-059 — Handles product image operations (upload, delete, set main).
/// Extracted from ProductService to reduce its size and responsibility count.
/// </summary>
public class ProductImageService : IProductImageService
{
    private readonly ApplicationDbContext _context;
    private readonly IFileService _fileService;
    private readonly AppSettings _settings;

    public ProductImageService(ApplicationDbContext context, IFileService fileService, IOptions<AppSettings> settings)
    {
        _context = context;
        _fileService = fileService;
        _settings = settings.Value;
    }

    public async Task UploadProductImagesAsync(Product product, List<IFormFile> newImages, int? mainNewImageIndex = null)
    {
        if (newImages == null || !newImages.Any())
            return;

        // P2 FIX: فرض AppSettings:MaxProductImages (كان غير مفعّل في أي مكان).
        var maxImages = Math.Max(1, _settings.MaxProductImages);
        var remainingSlots = maxImages - product.Images.Count;
        if (remainingSlots <= 0)
            throw new InvalidOperationException(
                $"لا يمكن رفع أكثر من {maxImages} صور للمنتج الواحد. احذف صورة أولًا ثم أعد المحاولة.");

        if (newImages.Count > remainingSlots)
            throw new InvalidOperationException(
                $"عدد الصور المرفوعة يتجاوز الحد المسموح ({maxImages} صور كحد أقصى — متبقٍ {remainingSlots}).");

        var uploadResults = await _fileService.UploadMultipleAsync(newImages, "tella/products");

        if (mainNewImageIndex.HasValue)
        {
            var mainIndex = mainNewImageIndex.GetValueOrDefault(0);
            if (mainIndex < 0 || mainIndex >= uploadResults.Count)
                mainIndex = 0;

            for (var i = 0; i < uploadResults.Count; i++)
            {
                var (url, publicId) = uploadResults[i];
                product.Images.Add(new ProductImage
                {
                    ProductId = product.Id,
                    ImageUrl = url,
                    PublicId = publicId,
                    IsMain = i == mainIndex,
                    SortOrder = product.Images.Count
                });
            }
        }
        else
        {
            foreach (var (url, publicId) in uploadResults)
                product.Images.Add(new ProductImage
                {
                    ProductId = product.Id,
                    ImageUrl = url,
                    PublicId = publicId,
                    IsMain = false,
                    SortOrder = product.Images.Count
                });
        }
    }

    public Task<List<string>> DeleteMarkedImagesAsync(Product product, List<int> deleteImageIds)
    {
        if (deleteImageIds == null || !deleteImageIds.Any())
            return Task.FromResult(new List<string>());

        var toDelete = product.Images.Where(i => deleteImageIds.Contains(i.Id)).ToList();
        var publicIds = new List<string>();

        foreach (var img in toDelete)
        {
            // F-070/FIX: لا نحذف الملفات الآن — نُعيد الـPublicIds ليحذفها
            // المستدعي بعد نجاح SaveChanges (كان الحذف المباشر يفقد الصورة نهائيًا
            // إذا فشل الحفظ وبقيت القاعدة تشير لملف غير موجود).
            if (!string.IsNullOrEmpty(img.PublicId))
                publicIds.Add(img.PublicId);

            _context.ProductImages.Remove(img);
        }

        return Task.FromResult(publicIds);
    }

    public Task SetMainImageAsync(Product product, int? mainImageId, int? mainNewImageIndex, List<ProductImage> keptExistingImages)
    {
        // Clear all main flags
        foreach (var image in product.Images)
            image.IsMain = false;

        if (mainImageId.HasValue)
        {
            var existingMain = product.Images.FirstOrDefault(i => i.Id == mainImageId.Value);
            if (existingMain != null)
                existingMain.IsMain = true;
        }
        else if (mainNewImageIndex.HasValue)
        {
            var newImages = product.Images
                .Except(keptExistingImages)
                .OrderBy(i => i.SortOrder)
                .ToList();
            var newMainIndex = mainNewImageIndex.Value;
            if (newMainIndex >= 0 && newMainIndex < newImages.Count)
                newImages[newMainIndex].IsMain = true;
        }

        if (!product.Images.Any(i => i.IsMain))
        {
            var fallbackMain = product.Images.OrderBy(i => i.SortOrder).FirstOrDefault();
            if (fallbackMain != null)
                fallbackMain.IsMain = true;
        }

        return Task.CompletedTask;
    }
}
