using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace TellaStore.Models.ViewModels.Admin;

/// <summary>
/// يتحقق أن القيمة رابط آمن. المسموح:
///   1) رابط مطلق http:// أو https://
///   2) مسار محلي يبدأ بـ "/" (مثل /uploads/tella/hero/2026/10/x.png) — وده الشكل اللي
///      FileService بيرجّعه بعد رفع أي صورة، فلازم يتقبّل وإلا الحفظ بيفشل بعد أي رفع.
/// وبيرفض الأحرف اللي ممكن تكسر سياق CSS/HTML (حماية من Stored XSS).
/// لو AllowPhoneNumber = true بيقبل كمان رقم هاتف (واتساب) ويتحوّل لرابط wa.me عند الحفظ.
/// </summary>
public class SecureUrlAttribute : ValidationAttribute
{
    /// <summary>يسمح بإدخال رقم هاتف بدل الرابط (للواتساب).</summary>
    public bool AllowPhoneNumber { get; set; }

    private static readonly Regex PhoneRegex = new(@"^\+?[0-9\s\-()]{8,20}$", RegexOptions.Compiled);

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value == null || string.IsNullOrWhiteSpace(value.ToString()))
        {
            // Allow null/empty values - use [Required] separately if needed
            return ValidationResult.Success;
        }

        var url = value.ToString()!.Trim();
        var field = string.IsNullOrWhiteSpace(validationContext.DisplayName)
            ? validationContext.MemberName ?? "الرابط"
            : validationContext.DisplayName;

        // Reject characters that could break out of CSS / HTML attribute context
        if (url.Contains('<') || url.Contains('>') || url.Contains('"') || url.Contains('\'')
            || url.Contains('\\') || url.Any(char.IsControl))
        {
            return new ValidationResult($"حقل «{field}»: الرابط يحتوي على أحرف غير مسموح بها.");
        }

        // Local upload path: "/uploads/..." (single leading slash, not protocol-relative "//host")
        if (url.StartsWith('/') && !url.StartsWith("//"))
        {
            return ValidationResult.Success;
        }

        // WhatsApp phone number
        if (AllowPhoneNumber && PhoneRegex.IsMatch(url))
        {
            return ValidationResult.Success;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return new ValidationResult(AllowPhoneNumber
                ? $"حقل «{field}»: أدخل رقماً (مثل 201234567890) أو رابطاً يبدأ بـ https://"
                : $"حقل «{field}»: يجب أن يكون رابطاً صحيحاً يبدأ بـ https:// أو مساراً محلياً يبدأ بـ /");
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return new ValidationResult($"حقل «{field}»: يجب أن يستخدم الرابط بروتوكول http أو https فقط.");
        }

        return ValidationResult.Success;
    }

    /// <summary>
    /// يحوّل رقم واتساب (01234567890 / +20 123 456 7890 / 201234567890) إلى https://wa.me/201234567890.
    /// الأرقام المحلية المصرية (تبدأ بـ 0 وطولها 11) تُحوَّل لصيغة دولية بكود 20.
    /// لو القيمة أصلاً رابط تُترك كما هي.
    /// </summary>
    public static string? NormalizeWhatsApp(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var value = input.Trim();

        if (!PhoneRegex.IsMatch(value)) return value; // رابط — يُترك كما هو

        var digits = new string(value.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("00")) digits = digits[2..];
        else if (digits.StartsWith('0') && digits.Length == 11) digits = "20" + digits[1..];

        return $"https://wa.me/{digits}";
    }
}
