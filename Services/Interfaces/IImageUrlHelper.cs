namespace TellaStore.Services.Interfaces;

public interface IImageUrlHelper
{
    string TransformUrl(string? imageUrl, int width, int height = 0);
    string SrcSet(string? imageUrl, params int[] widths);
}
