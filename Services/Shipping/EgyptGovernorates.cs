using System.Text;

namespace TellaStore.Services.Shipping;

/// <summary>
/// Phase 1 — قائمة محافظات مصر الـ27 المعتمدة في المتجر.
/// تُستخدم في الـ Dropdowns والتحقق السيرفري ومنع الأخطاء الإملائية التي
/// كانت تُسقط الشحن على السعر الافتراضي.
/// </summary>
public static class EgyptGovernorates
{
    public static readonly IReadOnlyList<string> All = new[]
    {
        "القاهرة", "الجيزة", "القليوبية",
        "الإسكندرية", "البحيرة", "الدقهلية", "دمياط", "الغربية", "كفر الشيخ",
        "المنوفية", "الشرقية", "بورسعيد", "الإسماعيلية", "السويس",
        "الفيوم", "بني سويف", "المنيا", "أسيوط", "سوهاج", "قنا", "الأقصر", "أسوان",
        "مطروح", "شمال سيناء", "جنوب سيناء", "البحر الأحمر", "الوادي الجديد"
    };

    /// <summary>تحقق مطابق للقائمة المعتمدة (بعد تطبيع الاسم).</summary>
    public static bool IsValid(string? governorate) => TryGetCanonical(governorate) != null;

    /// <summary>يرجع الاسم القياسي من القائمة إن وُجد (مع قبول الاختلافات الإملائية العربية).</summary>
    public static string? TryGetCanonical(string? governorate)
    {
        var normalized = Normalize(governorate);
        if (normalized.Length == 0) return null;

        foreach (var candidate in All)
        {
            if (string.Equals(Normalize(candidate), normalized, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }

        return null;
    }

    /// <summary>
    /// تطبيع النص العربي للمقارنة — يوحّد «القاهره/القاهرة»، «مدينه نصر/مدينة نصر»… إلخ
    /// (يجرد التشكيل والتطويل، يوحّد الألف/التاء المربوطة/الياء، ويحذف المسافات).
    /// </summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var sb = new StringBuilder(value.Length);
        foreach (var c in value.Trim())
        {
            if (c >= '\u064B' && c <= '\u065F') continue; // التشكيل (فتحة…سكون)
            if (c == '\u0640' || c == '\u0670') continue; // التطويل والألف الخنجرية
            var n = c switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                _ => c
            };
            if (char.IsWhiteSpace(n)) continue;
            sb.Append(char.ToLowerInvariant(n));
        }
        return sb.ToString();
    }
}
