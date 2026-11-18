using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;

namespace TellaStore.Services.Interfaces;

public interface IAppearanceService
{
    Task<SiteAppearanceSettings> GetSettingsAsync();
    Task<AppearanceSettingsViewModel> GetViewModelAsync();
    Task UpdateAsync(AppearanceSettingsViewModel model);
    Task ResetAsync();
    string BuildCssVariables(SiteAppearanceSettings settings);
}
