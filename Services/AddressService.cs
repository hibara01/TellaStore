using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;
using TellaStore.Settings;

namespace TellaStore.Services;

// F-060: Extracted from AccountController to reduce its size
public class AddressService : IAddressService
{
    private readonly ApplicationDbContext _context;
    private readonly IOptions<AppSettings> _settings;

    public AddressService(ApplicationDbContext context, IOptions<AppSettings> settings)
    {
        _context = context;
        _settings = settings;
    }

    public async Task<List<Address>> GetUserAddressesAsync(string userId)
        => await _context.Addresses
            .Where(a => a.UserId == userId && !a.IsDeleted)
            .OrderByDescending(a => a.IsDefault)
            .ThenByDescending(a => a.Id)
            .ToListAsync();

    public async Task<bool> AddAddressAsync(string userId, Address model)
    {
        var existing = await _context.Addresses
            .Where(a => a.UserId == userId && !a.IsDeleted)
            .ToListAsync();

        if (existing.Count >= _settings.Value.MaxAddressesPerUser)
            return false;

        // أول عنوان يُصبح افتراضيًا تلقائيًا حتى لا يبقى الحساب بلا عنوان افتراضي.
        if (existing.Count == 0)
            model.IsDefault = true;

        if (model.IsDefault)
            existing.ForEach(a => a.IsDefault = false);

        model.UserId = userId;
        _context.Addresses.Add(model);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAddressAsync(string userId, int id)
    {
        var address = await _context.Addresses
            .FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId && !a.IsDeleted);
        if (address == null) return false;

        address.IsDeleted = true;

        // لو حذفنا العنوان الافتراضي، نختار أحدث عنوان متبقٍ ليكون افتراضيًا.
        if (address.IsDefault)
        {
            var replacement = await _context.Addresses
                .Where(a => a.UserId == userId && a.Id != id && !a.IsDeleted)
                .OrderByDescending(a => a.Id)
                .FirstOrDefaultAsync();

            if (replacement != null)
                replacement.IsDefault = true;
        }

        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<Address?> GetAddressForEditAsync(string userId, int id)
        => await _context.Addresses
            .FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId && !a.IsDeleted);

    public async Task<bool> EditAddressAsync(string userId, int id, Address model)
    {
        var address = await _context.Addresses
            .FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId && !a.IsDeleted);
        if (address == null) return false;

        if (model.IsDefault)
        {
            var others = await _context.Addresses
                .Where(a => a.UserId == userId && a.Id != id && !a.IsDeleted).ToListAsync();
            others.ForEach(a => a.IsDefault = false);
        }

        address.Label = model.Label;
        address.Street = model.Street;
        address.City = model.City;
        address.Governorate = model.Governorate;
        address.IsDefault = model.IsDefault;

        // يبقى هناك عنوان افتراضي واحد على الأقل.
        if (!address.IsDefault)
        {
            var hasOtherDefault = await _context.Addresses
                .AnyAsync(a => a.UserId == userId && a.Id != id && !a.IsDeleted && a.IsDefault);

            if (!hasOtherDefault)
                address.IsDefault = true;
        }

        await _context.SaveChangesAsync();
        return true;
    }

    // P1 FIX: كان الـView يرسل POST إلى SetDefaultAddress غير الموجود أصلًا (404).
    public async Task<bool> SetDefaultAsync(string userId, int id)
    {
        var addresses = await _context.Addresses
            .Where(a => a.UserId == userId && !a.IsDeleted)
            .ToListAsync();

        var target = addresses.FirstOrDefault(a => a.Id == id);
        if (target == null) return false;

        foreach (var address in addresses)
            address.IsDefault = address.Id == id;

        await _context.SaveChangesAsync();
        return true;
    }
}
