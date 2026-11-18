using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Orders;
using X.PagedList;

namespace TellaStore.Services.Interfaces;

public interface IOrderService
{
    Task<Order> CreateOrderAsync(CheckoutViewModel model, string userId);
    Task<Order?> GetOrderByIdAsync(int id);
    Task<IPagedList<Order>> GetUserOrdersAsync(string userId, int page = 1, int pageSize = 10,
        IReadOnlyCollection<OrderStatus>? statuses = null);
    Task<Dictionary<OrderStatus, int>> GetUserOrderStatusCountsAsync(string userId);
    Task<IPagedList<Order>> GetAllOrdersAsync(OrderStatus? status, string search, int page, int pageSize, DateTime? from = null, DateTime? to = null);
    Task UpdateOrderStatusAsync(int orderId, OrderStatus newStatus, string? notes, string adminId);
    Task PrepareOrderForDispatchAsync(int orderId, string deliveryUserId, string? notes, string adminId);
    Task<(int successCount, List<string> failedOrderIds)> BulkPrepareOrdersForDispatchAsync(List<int> orderIds, string? deliveryUserId, string? notes, string adminId, bool autoDistribute = false);
    Task<bool> VerifyDeliveryCodeAsync(int orderId, string code, string deliveryUserId);
    Task CancelOrderAsync(int orderId, string userId);
}
