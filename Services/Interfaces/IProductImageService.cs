using Microsoft.AspNetCore.Http;
using TellaStore.Models.Entities;

namespace TellaStore.Services.Interfaces;

public interface IProductImageService
{
    /// <summary>
    /// Uploads new product images to local storage and adds them to the product's Images collection.
    /// When <paramref name="mainNewImageIndex"/> has a value, the image at that index is marked as main.
    /// </summary>
    Task UploadProductImagesAsync(Product product, List<IFormFile> newImages, int? mainNewImageIndex = null);

    /// <summary>
    /// يزيل الصور المحددة من مجموعة صور المنتج ويعيد قائمة PublicIds الخاصة بها.
    /// لا يحذف الملفات هنا — على المستدعي الحذف بعد نجاح SaveChanges
    /// حتى لا يُفقد الملف بينما قاعدة البيانات ما زالت تشير إليه.
    /// </summary>
    Task<List<string>> DeleteMarkedImagesAsync(Product product, List<int> deleteImageIds);

    /// <summary>
    /// Sets the main image on a product, considering both existing and newly uploaded images.
    /// Falls back to the first image by sort order if no main image is determined.
    /// </summary>
    Task SetMainImageAsync(Product product, int? mainImageId, int? mainNewImageIndex, List<ProductImage> keptExistingImages);
}
