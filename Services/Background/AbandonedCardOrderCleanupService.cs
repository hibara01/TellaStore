using Microsoft.Extensions.Options;
using TellaStore.Services.Interfaces;
using TellaStore.Settings;

namespace TellaStore.Services.Background;

/// <summary>
/// يلغي طلبات الكارت التي بقيت Pending وغير مدفوعة بعد المهلة المحددة،
/// ويعيد المخزون والكوبون. يعمل في نطاق مستقل لكل دورة.
/// </summary>
public sealed class AbandonedCardOrderCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PaymobSettings _settings;
    private readonly ILogger<AbandonedCardOrderCleanupService> _logger;

    public AbandonedCardOrderCleanupService(
        IServiceScopeFactory scopeFactory,
        IOptions<PaymobSettings> settings,
        ILogger<AbandonedCardOrderCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_settings.AbandonedOrderTimeoutMinutes <= 0)
        {
            _logger.LogInformation(
                "Abandoned card order cleanup is disabled (AbandonedOrderTimeoutMinutes <= 0).");
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Max(1, _settings.CleanupIntervalMinutes));

        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnceAsync(stoppingToken);

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var paymentService = scope.ServiceProvider.GetRequiredService<IPaymentService>();

            var cutoff = DateTime.UtcNow.AddMinutes(-Math.Max(1, _settings.AbandonedOrderTimeoutMinutes));
            var cancelled = await paymentService.CancelAbandonedCardOrdersAsync(
                cutoff, batchSize: 100, stoppingToken);

            if (cancelled > 0)
            {
                _logger.LogInformation(
                    "Auto-cancelled {Count} abandoned unpaid card order(s) older than {Cutoff:u}.",
                    cancelled, cutoff);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // إيقاف التطبيق — لا شيء لإضافته للسجل.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Abandoned card order cleanup cycle failed.");
        }
    }
}
