using X.PagedList;
using TellaStore.Models.Entities;

namespace TellaStore.Services.Interfaces;

public interface IOrderQueryService
{
    Task<Order?> GetOrderByIdAsync(int id);
    Task<IPagedList<Order>> GetUserOrdersAsync(string userId, int page = 1, int pageSize = 10,
        IReadOnlyCollection<OrderStatus>? statuses = null);
    Task<Dictionary<OrderStatus, int>> GetUserOrderStatusCountsAsync(string userId);
    Task<IPagedList<Order>> GetAllOrdersAsync(OrderStatus? status, string search, int page, int pageSize, DateTime? from = null, DateTime? to = null);
}
