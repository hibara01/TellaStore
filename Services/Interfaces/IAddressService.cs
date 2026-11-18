using TellaStore.Models.Entities;

namespace TellaStore.Services.Interfaces;

public interface IAddressService
{
    Task<List<Address>> GetUserAddressesAsync(string userId);
    Task<bool> AddAddressAsync(string userId, Address model);
    Task<bool> DeleteAddressAsync(string userId, int id);
    Task<Address?> GetAddressForEditAsync(string userId, int id);
    Task<bool> EditAddressAsync(string userId, int id, Address model);
    Task<bool> SetDefaultAsync(string userId, int id);
}
