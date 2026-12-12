namespace TellaStore.Services.Paymob;

public sealed record PaymobIntentionResult(
    bool Success,
    string? IntentionId,
    string? ClientSecret,
    string? ErrorMessage)
{
    public static PaymobIntentionResult Ok(string intentionId, string clientSecret)
        => new(true, intentionId, clientSecret, null);

    public static PaymobIntentionResult Fail(string message)
        => new(false, null, null, message);
}

/// <summary>بيانات المعاملة المستخرجة من callback بعد التحقق من HMAC.</summary>
public sealed record PaymobCallbackData(
    string TransactionId,
    string? PaymobOrderId,
    string? MerchantOrderId,
    long AmountCents,
    string Currency,
    bool Success,
    bool Pending,
    string? FailureReason,
    string? MaskedPan,
    string? SourceType,
    string? SourceSubType);

/// <summary>ناتج معالجة callback — يُستخدم في الـ logs والاختبارات.</summary>
public enum PaymentCallbackOutcome
{
    Processed,
    Duplicate,
    AlreadyPaid,
    PaymentFailed,
    PaidAfterCancellation,
    OrderNotFound,
    AmountMismatch,
    CurrencyMismatch,
    InvalidData
}

/// <summary>حقول الـ callback بعد التحقق، جاهزة للمعالجة.</summary>
public sealed record PaymobCallbackPayload(
    PaymobCallbackData? Data,
    IReadOnlyDictionary<string, string?> HmacFields,
    string? Hmac);
