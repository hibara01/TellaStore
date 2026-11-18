using TellaStore.Models.ViewModels.Admin;

namespace TellaStore.Services.Interfaces;

public interface IDashboardService
{
    Task<DashboardViewModel> GetDashboardDataAsync();
}
