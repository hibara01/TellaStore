using TellaStore.Models.Entities;

namespace TellaStore.Services.Interfaces;

public interface IReviewService
{
    Task<bool> SubmitReviewAsync(string userId, int productId, int rating, string? comment);
    Task<string> GetProductSlugAsync(int productId);
}
