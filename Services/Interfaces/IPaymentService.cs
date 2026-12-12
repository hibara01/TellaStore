using TellaStore.Services.Paymob;

namespace TellaStore.Services.Interfaces;

public interface IPaymentService
{
    /// <summary>
    /// يعالج Paymob callback بعد التحقق من HMAC. العملية idempotent بالكامل
    /// ولا تؤكد الدفع إلا إذا كان المبلغ والعملة مطابقين.
    /// </summary>
    Task<PaymentCallbackOutcome> ProcessPaymobCallbackAsync(
        PaymobCallbackData data,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// يلغي طلب كارت غير مدفوع ويعيد المخزون والكوبون (يُستخدم عند فشل إنشاء
    /// جلسة الدفع أو عند انتهاء مهلة الدفع).
    /// </summary>
    Task<bool> CancelUnpaidCardOrderAsync(
        int orderId,
        string reason,
        bool notifyCustomer,
        CancellationToken cancellationToken = default);

    /// <summary>يلغي كل طلبات الكارت المعلقة الأقدم من التاريخ المحدد.</summary>
    Task<int> CancelAbandonedCardOrdersAsync(
        DateTime olderThanUtc,
        int batchSize = 100,
        CancellationToken cancellationToken = default);
}
