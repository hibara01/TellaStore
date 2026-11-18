using TellaStore.Models.Entities;

namespace TellaStore.Services.Interfaces;

public interface IOrderCancellationService
{
    Task CancelOrderAsync(int orderId, string userId);
    Task UpdateOrderStatusAsync(int orderId, OrderStatus newStatus, string? notes, string adminId);
}
