using TellaStore.Models.Entities;

namespace TellaStore.Models.ViewModels.Admin;

public class DeliveryDispatchCandidateViewModel
{
    public ApplicationUser User { get; set; } = null!;
    public int ActiveOrderCount { get; set; }
    public int MaxActiveOrders { get; set; }
    public DateTime? LastAssignedAt { get; set; }

    public bool IsAvailable => User.IsActive && User.IsAvailable;
    public bool HasCapacity => ActiveOrderCount < MaxActiveOrders;
    public bool IsEligible => IsAvailable && HasCapacity;
    public int RemainingCapacity => Math.Max(0, MaxActiveOrders - ActiveOrderCount);
}
