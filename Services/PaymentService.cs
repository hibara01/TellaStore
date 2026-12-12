using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Paymob;

namespace TellaStore.Services;

/// <summary>
/// المصدر الوحيد لتأكيد الدفع: callback Paymob المُتحقق منه.
/// يستخدم معاملة واحدة + قفل صف (SQL Server) + WebhookEvent فريد لضمان
/// المعالجة مرة واحدة حتى تحت التزامن أو إعادة الإرسال.
/// </summary>
public class PaymentService : IPaymentService
{
    private readonly ApplicationDbContext _context;
    private readonly INotificationService _notificationService;
    private readonly IDashboardCacheService _dashboardCacheService;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(
        ApplicationDbContext context,
        INotificationService notificationService,
        IDashboardCacheService dashboardCacheService,
        ILogger<PaymentService> logger)
    {
        _context = context;
        _notificationService = notificationService;
        _dashboardCacheService = dashboardCacheService;
        _logger = logger;
    }

    public async Task<PaymentCallbackOutcome> ProcessPaymobCallbackAsync(
        PaymobCallbackData data,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(data.TransactionId) ||
            string.IsNullOrWhiteSpace(data.MerchantOrderId))
            return PaymentCallbackOutcome.InvalidData;

        var eventKey = BuildEventKey(data);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // ── Idempotency: القيد الفريد على EventKey هو خط الدفاع الأخير ──────
            if (await _context.WebhookEvents.AnyAsync(e => e.EventKey == eventKey, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return PaymentCallbackOutcome.Duplicate;
            }

            var webhook = new WebhookEvent
            {
                EventKey = eventKey,
                Provider = "Paymob",
                EventType = "TRANSACTION",
                ProviderOrderId = data.PaymobOrderId,
                ProviderTransactionId = data.TransactionId,
                ReceivedAt = DateTime.UtcNow
            };
            _context.WebhookEvents.Add(webhook);

            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                // نسخة متزامنة من نفس الحدث فازت أولًا.
                await transaction.RollbackAsync(cancellationToken);
                return PaymentCallbackOutcome.Duplicate;
            }

            var payment = await LockPaymentTransactionAsync(data.MerchantOrderId, cancellationToken);
            if (payment == null)
            {
                webhook.Processed = false;
                webhook.ProcessingResult = "order-not-found";
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return PaymentCallbackOutcome.OrderNotFound;
            }

            var order = await LockOrderAsync(payment.OrderId, cancellationToken);
            if (order == null)
            {
                webhook.Processed = false;
                webhook.ProcessingResult = "order-not-found";
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return PaymentCallbackOutcome.OrderNotFound;
            }

            webhook.OrderId = order.Id;

            if (order.PaymentMethod != PaymentMethod.Card)
            {
                webhook.Processed = false;
                webhook.ProcessingResult = "not-card-order";
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return PaymentCallbackOutcome.InvalidData;
            }

            // ── التحقق من المبلغ والعملة ────────────────────────────────────────
            var receivedAmount = data.AmountCents / 100m;
            if (payment.Amount != receivedAmount || order.Total != payment.Amount)
            {
                webhook.Processed = true;
                webhook.ProcessingResult = "amount-mismatch";
                if (payment.Status != PaymentTransactionStatus.Paid)
                {
                    payment.Status = PaymentTransactionStatus.Failed;
                    payment.FailureReason = "مبلغ الدفعة غير مطابق لإجمالي الطلب";
                }
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                await SafeNotifyAsync(
                    () => _notificationService.NotifyAdminPaymentFailedAsync(
                        order.Id, "مبلغ الدفعة غير مطابق لإجمالي الطلب"),
                    $"amount-mismatch order #{order.Id}");
                return PaymentCallbackOutcome.AmountMismatch;
            }

            if (!string.Equals(payment.Currency, data.Currency, StringComparison.OrdinalIgnoreCase))
            {
                webhook.Processed = true;
                webhook.ProcessingResult = "currency-mismatch";
                if (payment.Status != PaymentTransactionStatus.Paid)
                {
                    payment.Status = PaymentTransactionStatus.Failed;
                    payment.FailureReason = "عملة الدفعة غير مطابقة";
                }
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                await SafeNotifyAsync(
                    () => _notificationService.NotifyAdminPaymentFailedAsync(
                        order.Id, "عملة الدفعة غير مطابقة"),
                    $"currency-mismatch order #{order.Id}");
                return PaymentCallbackOutcome.CurrencyMismatch;
            }

            // ── Paymob يرسل أحيانًا pending قبل النتيجة النهائية ─────────────────
            if (data.Pending && !data.Success)
            {
                webhook.Processed = true;
                webhook.ProcessingResult = "pending";
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return PaymentCallbackOutcome.Processed;
            }

            // ── فشل الدفع ──────────────────────────────────────────────────────
            if (!data.Success)
            {
                if (payment.Status == PaymentTransactionStatus.Paid)
                {
                    // لا نخفّض معاملة ناجحة أبدًا بسبب حدث فشل متأخر.
                    webhook.Processed = true;
                    webhook.ProcessingResult = "failed-after-paid-ignored";
                    await _context.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return PaymentCallbackOutcome.AlreadyPaid;
                }

                payment.Status = PaymentTransactionStatus.Failed;
                payment.FailureReason = data.FailureReason ?? "فشل الدفع";
                payment.ProviderOrderId ??= data.PaymobOrderId;
                payment.ProviderTransactionId = data.TransactionId;

                webhook.Processed = true;
                webhook.ProcessingResult = "payment-failed";
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                await SafeNotifyAsync(
                    () => _notificationService.NotifyAdminPaymentFailedAsync(
                        order.Id, payment.FailureReason ?? "فشل الدفع"),
                    $"payment-failed order #{order.Id}");
                return PaymentCallbackOutcome.PaymentFailed;
            }

            // ── نجاح الدفع ─────────────────────────────────────────────────────
            if (payment.Status == PaymentTransactionStatus.Paid && order.IsPaid)
            {
                webhook.Processed = true;
                webhook.ProcessingResult = "already-paid";
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return PaymentCallbackOutcome.AlreadyPaid;
            }

            var paidAt = DateTime.UtcNow;
            payment.Status = PaymentTransactionStatus.Paid;
            payment.PaidAt = paidAt;
            payment.ProviderOrderId ??= data.PaymobOrderId;
            payment.ProviderTransactionId = data.TransactionId;
            payment.FailureReason = null;

            order.IsPaid = true;
            order.PaidAt = paidAt;
            if (!string.IsNullOrWhiteSpace(data.PaymobOrderId))
                order.PaymobOrderId = data.PaymobOrderId;

            // دفع متأخر لطلب أُلغي: نبقى على Cancelled ولا نستعيد الحالة تلقائيًا.
            if (order.Status == OrderStatus.Cancelled)
            {
                _context.OrderStatusHistories.Add(new OrderStatusHistory
                {
                    OrderId = order.Id,
                    OldStatus = OrderStatus.Cancelled,
                    NewStatus = OrderStatus.Cancelled,
                    Notes = "تم استلام دفعة بطاقة بعد إلغاء الطلب — مطلوب استرداد المبلغ",
                    ChangedByUserId = null
                });

                webhook.Processed = true;
                webhook.ProcessingResult = "paid-after-cancellation";
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                await SafeNotifyAsync(
                    () => _notificationService.NotifyAdminsPaymentAfterCancellationAsync(
                        order.Id, payment.Amount),
                    $"paid-after-cancellation order #{order.Id}");
                await SafeNotifyAsync(
                    () => _dashboardCacheService.InvalidateDashboardCacheAsync(),
                    $"cache paid-after-cancellation order #{order.Id}");
                return PaymentCallbackOutcome.PaidAfterCancellation;
            }

            var statusChangedToConfirmed = false;
            if (order.Status == OrderStatus.Pending)
            {
                order.Status = OrderStatus.Confirmed;
                statusChangedToConfirmed = true;

                _context.OrderStatusHistories.Add(new OrderStatusHistory
                {
                    OrderId = order.Id,
                    OldStatus = OrderStatus.Pending,
                    NewStatus = OrderStatus.Confirmed,
                    Notes = "تم تأكيد الدفع بالبطاقة — الطلب مؤكد تلقائيًا",
                    ChangedByUserId = null
                });
            }
            else
            {
                _context.OrderStatusHistories.Add(new OrderStatusHistory
                {
                    OrderId = order.Id,
                    OldStatus = order.Status,
                    NewStatus = order.Status,
                    Notes = "تم تأكيد الدفع بالبطاقة",
                    ChangedByUserId = null
                });
            }

            webhook.Processed = true;
            webhook.ProcessingResult = statusChangedToConfirmed
                ? "confirmed"
                : $"paid-status-{order.Status}";

            var customer = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == order.UserId)
                .Select(u => new { u.FirstName, u.LastName })
                .FirstOrDefaultAsync(cancellationToken);

            var customerName = customer == null
                ? "عميل"
                : $"{customer.FirstName} {customer.LastName}".Trim();
            if (string.IsNullOrWhiteSpace(customerName))
                customerName = "عميل";

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            await SafeNotifyAsync(
                () => _notificationService.NotifyCustomerPaymentConfirmedAsync(order.UserId, order.Id),
                $"customer payment confirmed order #{order.Id}");
            await SafeNotifyAsync(
                () => _notificationService.NotifyAdminNewOrderAsync(order.Id, customerName),
                $"admin new paid order #{order.Id}");
            await SafeNotifyAsync(
                () => _dashboardCacheService.InvalidateDashboardCacheAsync(),
                $"cache paid order #{order.Id}");

            return PaymentCallbackOutcome.Processed;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<bool> CancelUnpaidCardOrderAsync(
        int orderId,
        string reason,
        bool notifyCustomer,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var order = await LockOrderAsync(orderId, cancellationToken);
            if (order == null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            // لا نلمس طلبًا مدفوعًا أو ملغيًا أو متقدمًا في التنفيذ.
            if (order.PaymentMethod != PaymentMethod.Card ||
                order.IsPaid ||
                order.Status != OrderStatus.Pending)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            await _context.Entry(order).Collection(o => o.Items).LoadAsync(cancellationToken);
            var now = DateTime.UtcNow;

            order.Status = OrderStatus.Cancelled;
            order.UpdatedAt = now;

            // نحرّر مفتاح الـIdempotency حتى يستطيع العميل إعادة المحاولة بمفتاح
            // جديد/نفسه دون أن يصطدم بالطلب الملغي.
            order.IdempotencyKey = null;

            foreach (var item in order.Items.OrderBy(i => i.VariantId))
            {
                await _context.ProductVariants
                    .Where(v => v.Id == item.VariantId)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(v => v.Stock, v => v.Stock + item.Quantity),
                        cancellationToken);
            }

            await AdjustCouponUsageAsync(order.CouponCode, -1, cancellationToken);

            _context.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                OldStatus = OrderStatus.Pending,
                NewStatus = OrderStatus.Cancelled,
                Notes = reason,
                ChangedByUserId = null
            });

            await _context.PaymentTransactions
                .Where(p => p.OrderId == order.Id && p.Status == PaymentTransactionStatus.Pending)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(p => p.Status, PaymentTransactionStatus.Cancelled)
                        .SetProperty(p => p.FailureReason, reason)
                        .SetProperty(p => p.UpdatedAt, now),
                    cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            await SafeNotifyAsync(
                () => _dashboardCacheService.InvalidateDashboardCacheAsync(),
                $"cache cancelled unpaid order #{order.Id}");

            if (notifyCustomer)
            {
                await SafeNotifyAsync(
                    () => _notificationService.NotifyCustomerOrderAutoCancelledAsync(
                        order.UserId, order.Id, reason),
                    $"customer auto-cancel order #{order.Id}");
            }

            return true;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<int> CancelAbandonedCardOrdersAsync(
        DateTime olderThanUtc,
        int batchSize = 100,
        CancellationToken cancellationToken = default)
    {
        var orderIds = await _context.Orders
            .AsNoTracking()
            .Where(o => o.PaymentMethod == PaymentMethod.Card
                        && !o.IsPaid
                        && o.Status == OrderStatus.Pending
                        && o.CreatedAt < olderThanUtc)
            .OrderBy(o => o.CreatedAt)
            .Select(o => o.Id)
            .Take(Math.Max(1, batchSize))
            .ToListAsync(cancellationToken);

        var cancelled = 0;
        foreach (var orderId in orderIds)
        {
            try
            {
                var didCancel = await CancelUnpaidCardOrderAsync(
                    orderId,
                    "إلغاء تلقائي: لم يكتمل الدفع خلال المهلة المحددة",
                    notifyCustomer: true,
                    cancellationToken);

                if (didCancel)
                    cancelled++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to auto-cancel unpaid card Order #{OrderId}", orderId);
            }
            finally
            {
                _context.ChangeTracker.Clear();
            }
        }

        return cancelled;
    }

    private async Task<PaymentTransaction?> LockPaymentTransactionAsync(
        string specialReference,
        CancellationToken cancellationToken)
    {
        IQueryable<PaymentTransaction> query;

        if (_context.Database.IsSqlServer())
        {
            query = _context.PaymentTransactions.FromSqlInterpolated(
                $"SELECT * FROM [PaymentTransactions] WITH (UPDLOCK, ROWLOCK) WHERE [SpecialReference] = {specialReference} AND [IsDeleted] = 0");
        }
        else
        {
            query = _context.PaymentTransactions.Where(p => p.SpecialReference == specialReference);
        }

        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<Order?> LockOrderAsync(int orderId, CancellationToken cancellationToken)
    {
        IQueryable<Order> query;

        if (_context.Database.IsSqlServer())
        {
            query = _context.Orders.FromSqlInterpolated(
                $"SELECT * FROM [Orders] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {orderId} AND [IsDeleted] = 0");
        }
        else
        {
            query = _context.Orders.Where(o => o.Id == orderId);
        }

        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    private async Task AdjustCouponUsageAsync(
        string? couponCode,
        int delta,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(couponCode)) return;

        var normalized = couponCode.Trim().ToUpperInvariant();

        if (delta > 0)
        {
            await _context.Discounts
                .Where(d => d.Code != null && d.Code == normalized)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(d => d.UsageCount, d => d.UsageCount + 1),
                    cancellationToken);
        }
        else
        {
            await _context.Discounts
                .Where(d => d.Code != null && d.Code == normalized)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(
                        d => d.UsageCount,
                        d => d.UsageCount > 0 ? d.UsageCount - 1 : 0),
                    cancellationToken);
        }
    }

    private async Task SafeNotifyAsync(Func<Task> action, string context)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Post-commit side effect failed: {Context}", context);
        }
    }

    private static string BuildEventKey(PaymobCallbackData data)
        => $"paymob:{data.TransactionId}:{(data.Success ? "success" : "failed")}:{(data.Pending ? "pending" : "final")}";

    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        if (ex.InnerException is SqlException sql)
            return sql.Number is 2601 or 2627;

        return ex.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true;
    }
}
