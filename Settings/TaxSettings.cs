namespace TellaStore.Settings;

/// <summary>
/// P4 — إعدادات الضريبة/الـ VAT. تُقاس من قسم "TaxSettings" في appsettings.json.
/// </summary>
public class TaxSettings
{
    /// <summary>نسبة الضريبة (%) — افتراضيًا 0 (لا ضريبة) للحفاظ على التوافق مع الأسعار الحالية.</summary>
    public decimal Rate { get; set; } = 0;

    /// <summary>هل تُطبّق الضريبة على تكلفة الشحن؟ افتراضيًا false (الممارسة المصرية الشائعة).</summary>
    public bool TaxShipping { get; set; } = false;

    /// <summary>هل الضريبة مُضمّنة في الأسعار المعروضة؟ (false = ضريبة مُضافة عند الدفع).</summary>
    public bool PricesIncludeTax { get; set; } = false;
}
