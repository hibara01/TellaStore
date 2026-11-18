namespace TellaStore.Settings;

/// <summary>
/// P4 — إعدادات الشحن الافتراضية. تُستخدم كـ fallback عند عدم وجود ShippingZone مطابقة
/// في قاعدة البيانات، حتى يبقى الـ Checkout يعمل قبل ضبط بيانات الشحن.
/// </summary>
public class ShippingSettings
{
    /// <summary>تكلفة الشحن الافتراضية (EGP) عند عدم وجود منطقة مطابقة.</summary>
    public decimal DefaultCost { get; set; } = 60;

    /// <summary>الحد الأدنى للإجمالي بعد الخصم الذي يُفعّل الشحن المجاني (0 = معطّل).</summary>
    public decimal FreeShippingThreshold { get; set; } = 1000;

    /// <summary>اسم طريقة الشحن الافتراضية (للعرض).</summary>
    public string DefaultMethodName { get; set; } = "توصيل قياسي";

    /// <summary>المدة التقديرية الافتراضية (أيام).</summary>
    public int DefaultEstimatedDaysMin { get; set; } = 2;
    public int DefaultEstimatedDaysMax { get; set; } = 5;
}
