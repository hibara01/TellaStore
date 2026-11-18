namespace TellaStore.Services.Interfaces;

/// <summary>
/// نتيجة حساب الشحن لطلبٍ ما.
/// </summary>
public record ShippingQuote(
    decimal Cost,
    string? MethodName,
    int? EstimatedDaysMin,
    int? EstimatedDaysMax,
    int? MethodId = null,
    string? Description = null,
    bool IsFree = false);

/// <summary>
/// خيار شحن متاح للعميل في محافظة معيّنة.
/// </summary>
public record ShippingMethodOption(
    int? Id,
    string Name,
    string? Description,
    decimal Cost,
    int? EstimatedDaysMin,
    int? EstimatedDaysMax,
    bool IsFree = false,
    bool IsFallback = false);

/// <summary>
/// Phase 1/2 — حساب الشحن حسب المحافظة وطريقة الشحن.
/// يعتمد على ShippingZoneGovernorates + ShippingMethods + ShippingConfiguration
/// مع fallback من الإعدادات حتى لو لم تُضبط بيانات الشحن في قاعدة البيانات بعد.
/// </summary>
public interface IShippingService
{
    /// <summary>
    /// يحسب تكلفة الشحن الافتراضية لمحافظة معيّنة (أول طريقة نشطة أو fallback).
    /// </summary>
    /// <param name="governorate">اسم المحافظة (مطابقة عربية مطبَّعة: أ/إ/آ=ا، ة=ه، ى=ي، بلا تشكيل/مسافات).</param>
    /// <param name="amountAfterDiscount">
    /// المبلغ بعد الخصم — تُقارن به عتبة الشحن المجاني (وليس SubTotal الخام).
    /// </param>
    Task<ShippingQuote> CalculateShippingAsync(string? governorate, decimal amountAfterDiscount);

    /// <summary>
    /// يرجع كل طرق الشحن النشطة المتاحة لمحافظة معيّنة، مرتبة للعرض.
    /// لو مفيش طرق مضافة، يرجع خيارًا افتراضيًا واحدًا من إعدادات/منطقة الشحن.
    /// </summary>
    Task<IReadOnlyList<ShippingMethodOption>> GetAvailableMethodsAsync(
        string? governorate,
        decimal amountAfterDiscount);
}
