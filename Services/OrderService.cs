using X.PagedList;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Orders;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

// F-058: OrderService is now a thin FACADE that delegates to sub-services.
// Controllers still inject IOrderService — no breaking changes.
// GetDashboardDataAsync has been removed (handled by DashboardService / F-066).
public class OrderService : IOrderService
{
    private readonly IOrderCreationService _creationService;
    private readonly IOrderCancellationService _cancellationService;
    private readonly IOrderQueryService _queryService;
    private readonly IOrderDispatchService _dispatchService;

    public OrderService(
        IOrderCreationService creationService,
        IOrderCancellationService cancellationService,
        IOrderQueryService queryService,
        IOrderDispatchService dispatchService)
    {
        _creationService = creationService;
        _cancellationService = cancellationService;
        _queryService = queryService;
        _dispatchService = dispatchService;
    }

    public Task<Order> CreateOrderAsync(CheckoutViewModel model, string userId)
        => _creationService.CreateOrderAsync(model, userId);

    public Task<Order?> GetOrderByIdAsync(int id)
        => _queryService.GetOrderByIdAsync(id);

    public Task<IPagedList<Order>> GetUserOrdersAsync(string userId, int page = 1, int pageSize = 10,
        IReadOnlyCollection<OrderStatus>? statuses = null)
        => _queryService.GetUserOrdersAsync(userId, page, pageSize, statuses);

    public Task<Dictionary<OrderStatus, int>> GetUserOrderStatusCountsAsync(string userId)
        => _queryService.GetUserOrderStatusCountsAsync(userId);

    public Task<IPagedList<Order>> GetAllOrdersAsync(OrderStatus? status, string search, int page, int pageSize, DateTime? from = null, DateTime? to = null)
        => _queryService.GetAllOrdersAsync(status, search, page, pageSize, from, to);

    public Task UpdateOrderStatusAsync(int orderId, OrderStatus newStatus, string? notes, string adminId)
        => _cancellationService.UpdateOrderStatusAsync(orderId, newStatus, notes, adminId);

    public Task PrepareOrderForDispatchAsync(int orderId, string deliveryUserId, string? notes, string adminId)
        => _dispatchService.PrepareOrderForDispatchAsync(orderId, deliveryUserId, notes, adminId);

    public Task<(int successCount, List<string> failedOrderIds)> BulkPrepareOrdersForDispatchAsync(List<int> orderIds, string? deliveryUserId, string? notes, string adminId, bool autoDistribute = false)
        => _dispatchService.BulkPrepareOrdersForDispatchAsync(orderIds, deliveryUserId, notes, adminId, autoDistribute);

    public Task<bool> VerifyDeliveryCodeAsync(int orderId, string code, string deliveryUserId)
        => _dispatchService.VerifyDeliveryCodeAsync(orderId, code, deliveryUserId);

    public Task CancelOrderAsync(int orderId, string userId)
        => _cancellationService.CancelOrderAsync(orderId, userId);
}
