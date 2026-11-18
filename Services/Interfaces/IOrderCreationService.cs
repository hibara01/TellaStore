using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Orders;

namespace TellaStore.Services.Interfaces;

public interface IOrderCreationService
{
    Task<Order> CreateOrderAsync(CheckoutViewModel model, string userId);
}
