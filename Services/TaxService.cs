using Microsoft.Extensions.Options;
using TellaStore.Services.Interfaces;
using TellaStore.Settings;

namespace TellaStore.Services;

/// <summary>
/// P4 — تنفيذ حساب الضريبة من إعدادات TaxSettings.
/// </summary>
public class TaxService : ITaxService
{
    private readonly TaxSettings _settings;

    public TaxService(IOptions<TaxSettings> settings)
    {
        _settings = settings.Value;
    }

    public decimal CurrentRate => _settings.Rate;

    public TaxResult CalculateTax(decimal taxableAmount)
    {
        var amount = Math.Max(0, taxableAmount);
        var taxAmount = Math.Round(amount * (_settings.Rate / 100m), 2, MidpointRounding.AwayFromZero);
        return new TaxResult(amount, _settings.Rate, taxAmount);
    }

    public CheckoutTaxResult CalculateCheckoutTax(decimal amountAfterDiscount, decimal shippingCost)
    {
        // الوعاء الضريبي: (الإجمالي الفرعي − الخصم) + الشحن (إذا كان TaxShipping مفعّلًا)
        var baseAmount = Math.Max(0, amountAfterDiscount);
        if (_settings.TaxShipping)
            baseAmount += Math.Max(0, shippingCost);

        if (_settings.PricesIncludeTax)
        {
            // الأسعار المعروضة شاملة الضريبة: نستخرج قيمة الضريبة من داخل المبلغ
            // (لأغراض الفاتورة والتقارير) ولا نضيفها مرة ثانية إلى الإجمالي.
            var extracted = _settings.Rate > 0
                ? Math.Round(baseAmount - baseAmount / (1 + _settings.Rate / 100m), 2, MidpointRounding.AwayFromZero)
                : 0m;
            return new CheckoutTaxResult(baseAmount, _settings.Rate, extracted, 0m);
        }

        var taxAmount = Math.Round(baseAmount * (_settings.Rate / 100m), 2, MidpointRounding.AwayFromZero);
        return new CheckoutTaxResult(baseAmount, _settings.Rate, taxAmount, taxAmount);
    }
}
