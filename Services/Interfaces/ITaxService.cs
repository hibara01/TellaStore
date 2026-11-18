namespace TellaStore.Services.Interfaces;

/// <summary>
/// P4 — حساب الضريبة/الـ VAT. نسبة قابلة للتهيئة من AppSettings (TaxSettings:Rate).
/// </summary>
public record TaxResult(decimal TaxableAmount, decimal Rate, decimal TaxAmount);

/// <summary>
/// نتيجة حساب ضريبة إتمام الطلب بكل سيناريوهات الإعداد:
/// <paramref name="TaxAddedToTotal"/> = الجزء الذي يُضاف فعليًا إلى الإجمالي
/// (صفر عندما تكون الأسعار شاملة الضريبة PricesIncludeTax=true).
/// </summary>
public record CheckoutTaxResult(decimal TaxableAmount, decimal Rate, decimal TaxAmount, decimal TaxAddedToTotal);

public interface ITaxService
{
    /// <summary>يحسب الضريبة على مبلغ قابل للضريبة (عادة SubTotal − Discount).</summary>
    TaxResult CalculateTax(decimal taxableAmount);

    /// <summary>
    /// الحساب الموحّد لإتمام الطلب: يراعي TaxSettings:TaxShipping (هل يخضع الشحن للضريبة)
    /// وTaxSettings:PricesIncludeTax (هل الأسعار المعروضة شاملة الضريبة أصلًا).
    /// </summary>
    CheckoutTaxResult CalculateCheckoutTax(decimal amountAfterDiscount, decimal shippingCost);

    /// <summary>النسبة المطبّقة حاليًا (%) من الإعدادات.</summary>
    decimal CurrentRate { get; }
}
