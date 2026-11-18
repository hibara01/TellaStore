using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

/// <summary>
/// Compatibility helper for views that used to build Cloudinary transform URLs.
/// Local uploads are already stored at their final size, so URLs pass through unchanged.
/// </summary>
public class ImageUrlHelper : IImageUrlHelper
{
    public string TransformUrl(string? imageUrl, int width, int height = 0)
        => string.IsNullOrWhiteSpace(imageUrl) ? string.Empty : imageUrl;

    public string SrcSet(string? imageUrl, params int[] widths)
        => string.Empty;
}
