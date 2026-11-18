using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Models.Entities;

namespace TellaStore.Data.Seed;

/// <summary>
/// Phase 1 — Seed idempotent لمناطق الشحن وإعداداتها الافتراضية.
/// لا يكتب فوق أي تعديلات أدمن: يضيف فقط عند غياب البيانات بالكامل.
/// </summary>
public static class ShippingSeeder
{
    private static readonly (string Name, decimal Cost, int Min, int Max, string[] Governorates)[] DefaultZones =
    {
        ("القاهرة الكبرى", 60m, 1, 3,
            new[] { "القاهرة", "الجيزة", "القليوبية" }),
        ("الدلتا والقناة", 75m, 2, 4,
            new[] { "الإسكندرية", "البحيرة", "الدقهلية", "دمياط", "الغربية", "كفر الشيخ",
                    "المنوفية", "الشرقية", "بورسعيد", "الإسماعيلية", "السويس" }),
        ("الصعيد", 90m, 3, 5,
            new[] { "الفيوم", "بني سويف", "المنيا", "أسيوط", "سوهاج", "قنا", "الأقصر", "أسوان" }),
        ("المناطق الحدودية", 120m, 4, 7,
            new[] { "مطروح", "شمال سيناء", "جنوب سيناء", "البحر الأحمر", "الوادي الجديد" })
    };

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var logger = scope.ServiceProvider
            .GetService<ILoggerFactory>()?
            .CreateLogger("TellaStore.Data.Seed.ShippingSeeder");

        var hasZones = await context.ShippingZones.IgnoreQueryFilters().AnyAsync();
        if (!hasZones)
        {
            var sortOrder = 0;
            foreach (var zone in DefaultZones)
            {
                context.ShippingZones.Add(new ShippingZone
                {
                    Name = zone.Name,
                    BaseCost = zone.Cost,
                    EstimatedDaysMin = zone.Min,
                    EstimatedDaysMax = zone.Max,
                    IsActive = true,
                    SortOrder = sortOrder++,
                    Governorates = zone.Governorates
                        .Select(g => new ShippingZoneGovernorate { Governorate = g })
                        .ToList()
                });
            }

            await context.SaveChangesAsync();
            logger?.LogInformation("Seeded {ZoneCount} shipping zones with {GovernorateCount} governorates.",
                DefaultZones.Length, DefaultZones.Sum(z => z.Governorates.Length));
        }

        var hasConfiguration = await context.ShippingConfigurations.IgnoreQueryFilters().AnyAsync();
        if (!hasConfiguration)
        {
            context.ShippingConfigurations.Add(new ShippingConfiguration
            {
                Id = ShippingConfiguration.SingletonId,
                DefaultCost = 60m,
                FreeShippingThreshold = 1000m,
                DefaultMethodName = "توصيل قياسي",
                DefaultEstimatedDaysMin = 2,
                DefaultEstimatedDaysMax = 5,
                UpdatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
            logger?.LogInformation("Seeded default shipping configuration.");
        }

        // Seed a baseline method per zone only when no methods exist at all.
        // This keeps the new multi-method UI useful immediately without re-creating
        // methods that an admin intentionally deleted later.
        var hasMethods = await context.ShippingMethods.IgnoreQueryFilters().AnyAsync();
        if (!hasMethods)
        {
            var configuration = await context.ShippingConfigurations
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(c => c.Id == ShippingConfiguration.SingletonId);

            var methodName = string.IsNullOrWhiteSpace(configuration?.DefaultMethodName)
                ? "توصيل قياسي"
                : configuration!.DefaultMethodName;

            var zones = await context.ShippingZones
                .IgnoreQueryFilters()
                .Where(z => !z.IsDeleted)
                .ToListAsync();

            foreach (var zone in zones)
            {
                context.ShippingMethods.Add(new ShippingMethod
                {
                    ShippingZoneId = zone.Id,
                    Name = methodName,
                    Cost = 0m,
                    EstimatedDaysMin = zone.EstimatedDaysMin,
                    EstimatedDaysMax = zone.EstimatedDaysMax,
                    IsActive = true,
                    SortOrder = 0
                });
            }

            if (zones.Count > 0)
            {
                await context.SaveChangesAsync();
                logger?.LogInformation("Seeded {MethodCount} default shipping methods.", zones.Count);
            }
        }
    }
}
