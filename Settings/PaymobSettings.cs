namespace TellaStore.Settings;

/// <summary>
/// إعدادات Paymob. القيم الحقيقية تُضبط خارج Git فقط:
/// User Secrets في التطوير أو متغيرات البيئة في النشر.
/// </summary>
public class PaymobSettings
{
    public const string SectionName = "Paymob";

    public bool Enabled { get; set; } = true;

    /// <summary>عنوان API — Sandbox/Production حسب الحساب.</summary>
    public string BaseUrl { get; set; } = "https://accept.paymob.com";

    public string SecretKey { get; set; } = string.Empty;

    /// <summary>Public Key الخاص بـ Unified Checkout.</summary>
    public string PublicKey { get; set; } = string.Empty;

    /// <summary>HMAC Secret المستخدم للتحقق من الـ callback.</summary>
    public string HmacSecret { get; set; } = string.Empty;

    /// <summary>معرّف Integration (Card) من لوحة Paymob.</summary>
    public int IntegrationId { get; set; }

    public string Currency { get; set; } = "EGP";

    /// <summary>مدة إلغاء طلبات الكارت غير المدفوعة تلقائيًا.</summary>
    public int AbandonedOrderTimeoutMinutes { get; set; } = 30;

    /// <summary>الفاصل بين كل دورة فحص لطلبات الدفع المعلقة.</summary>
    public int CleanupIntervalMinutes { get; set; } = 5;

    /// <summary>صلاحية Intention لدى Paymob بالدقائق.</summary>
    public int IntentionExpirationMinutes { get; set; } = 60;

    public bool IsConfigured =>
        Enabled &&
        !string.IsNullOrWhiteSpace(SecretKey) &&
        !string.IsNullOrWhiteSpace(PublicKey) &&
        !string.IsNullOrWhiteSpace(HmacSecret) &&
        IntegrationId > 0;
}
