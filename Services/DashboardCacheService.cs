using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Distributed;
using TellaStore.Models.ViewModels.Admin;

namespace TellaStore.Services;

public interface IDashboardCacheService
{
    Task<DashboardViewModel?> GetCachedDashboardDataAsync();
    Task<DashboardViewModel> GetDashboardDataAsync(Func<Task<DashboardViewModel>> dataFetcher);
    Task InvalidateDashboardCacheAsync();
}

/// <summary>
/// P3 (S2) — Dashboard cache مُهاجَر من IMemoryCache إلى IDistributedCache.
/// السبب: IMemoryCache يكون لكل Instance على حدة، فتتشتّت بيانات الـ Dashboard بين العقد
/// خلف Load Balancer. IDistributedCache (Redis في الإنتاج) يضمن نسخة واحدة موحّدة.
/// 
/// المدة: 5 دقائق (نفس السلوك السابق).
/// التسلسل: System.Text.Json مع خيارات PascalCase لمطابقة الـ ViewModels.
/// </summary>
public class DashboardCacheService : IDashboardCacheService
{
    private const string DASHBOARD_CACHE_KEY = "dashboard_data";
    private static readonly TimeSpan CACHE_DURATION = TimeSpan.FromMinutes(5);

    // إعدادات JsonSerializer ثابتة (thread-safe) لتفادي إنشاء خيارات لكل استدعاء.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null, // احتفظ بأسماء الخصائص كما هي (PascalCase)
        ReferenceHandler = ReferenceHandler.IgnoreCycles
    };

    private readonly IDistributedCache _distributedCache;
    private readonly ILogger<DashboardCacheService> _logger;

    public DashboardCacheService(IDistributedCache distributedCache, ILogger<DashboardCacheService> logger)
    {
        _distributedCache = distributedCache;
        _logger = logger;
    }

    public async Task<DashboardViewModel?> GetCachedDashboardDataAsync()
    {
        byte[]? bytes;
        try
        {
            bytes = await _distributedCache.GetAsync(DASHBOARD_CACHE_KEY);
        }
        catch (Exception ex)
        {
            // P2 FIX: انقطاع Redis/الكاتش الموزّع لا يجب أن يُسقط صفحة الداشبورد —
            // نتعامل معه كـ cache miss ونكمل بالبيانات الطازجة.
            _logger.LogWarning(ex, "Dashboard cache read failed; treating as cache miss.");
            return null;
        }

        if (bytes == null || bytes.Length == 0)
            return null;

        try
        {
            return JsonSerializer.Deserialize<DashboardViewModel>(bytes, JsonOptions);
        }
        catch (JsonException ex)
        {
            // البيانات المخزّنة تالفة (مثلاً تغيّر schema) — اعتبرها غير موجودة وأعد التحميل.
            _logger.LogWarning(ex, "Dashboard cache payload corrupted; treating as cache miss.");
            await SafeRemoveAsync();
            return null;
        }
    }

    public async Task<DashboardViewModel> GetDashboardDataAsync(Func<Task<DashboardViewModel>> dataFetcher)
    {
        var cached = await GetCachedDashboardDataAsync();
        if (cached != null)
        {
            _logger.LogInformation("Dashboard data retrieved from distributed cache");
            return cached;
        }

        _logger.LogInformation("Fetching fresh dashboard data");
        var data = await dataFetcher();

        var options = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CACHE_DURATION
        };

        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions);
            await _distributedCache.SetAsync(DASHBOARD_CACHE_KEY, bytes, options);
        }
        catch (Exception ex)
        {
            // فشل الكتابة في الكاش (مثلاً Redis غير متاح مؤقتًا) لا يمنع عرض البيانات الطازجة.
            _logger.LogWarning(ex, "Failed to write dashboard cache; serving fresh data without caching.");
        }

        return data;
    }

    public async Task InvalidateDashboardCacheAsync()
    {
        await SafeRemoveAsync();
        _logger.LogInformation("Dashboard cache invalidated");
    }

    /// <summary>
    /// يحذف مفتاح الداشبورد دون رمي استثناء — فشل الإبطال لا يجب أن يُفشل
    /// العملية الأصلية (إنشاء/إلغاء طلب) التي استدعته.
    /// </summary>
    private async Task SafeRemoveAsync()
    {
        try
        {
            await _distributedCache.RemoveAsync(DASHBOARD_CACHE_KEY);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to invalidate dashboard cache.");
        }
    }
}
