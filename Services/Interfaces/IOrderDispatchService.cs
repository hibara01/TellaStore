using TellaStore.Models.Entities;

namespace TellaStore.Services.Interfaces;

public interface IOrderDispatchService
{
    Task PrepareOrderForDispatchAsync(int orderId, string deliveryUserId, string? notes, string adminId);
    Task<(int successCount, List<string> failedOrderIds)> BulkPrepareOrdersForDispatchAsync(List<int> orderIds, string? deliveryUserId, string? notes, string adminId, bool autoDistribute = false);
    Task<bool> VerifyDeliveryCodeAsync(int orderId, string code, string deliveryUserId);
}
