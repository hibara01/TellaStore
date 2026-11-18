namespace TellaStore.Services.Interfaces;

public interface IProductVariantService
{
    Task<List<string>> GetAvailableColorsAsync(int? categoryId = null);
    Task<List<string>> GetAvailableSizesAsync(int? categoryId = null);
}
