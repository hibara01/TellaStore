using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;

namespace TellaStore.Services.Interfaces;

public interface IDeliveryService
{
    Task<DeliveryAssignment> AssignOrderAsync(int orderId, string deliveryUserId, string adminId);
    Task<bool> ReportFailedDeliveryAsync(int orderId, string deliveryUserId, string reason);
    Task<List<Order>> GetAssignedOrdersAsync(string deliveryUserId);
    Task<List<ApplicationUser>> GetDeliveryUsersAsync();
    Task<List<DeliveryDispatchCandidateViewModel>> GetDispatchCandidatesAsync();
}
