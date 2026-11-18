using System.Security.Cryptography;
using TellaStore.Models.Entities;

namespace TellaStore.Services;

/// <summary>
/// المولّد الموحّد لكود التسليم — يُستخدم عند الانتقال إلى حالة "تم الشحن"
/// من أي مسار (تحديث فردي أو Bulk أو إعادة إسناد) حتى لا ينشأ طلب مشحون
/// بلا كود تعذّر على المندوب تأكيده.
/// الطول يأتي من AppSettings.DeliveryCodeLength مقصوصًا بين 4 و8 حفاظًا على
/// عمود قاعدة البيانات varchar(8).
/// </summary>
public static class DeliveryCodeGenerator
{
    public const int MinLength = 4;
    public const int MaxLength = 8;

    public static string Generate(int configuredLength)
    {
        var length = Math.Clamp(configuredLength, MinLength, MaxLength);
        var min = (int)Math.Pow(10, length - 1);
        var max = (int)Math.Pow(10, length) - 1;
        return RandomNumberGenerator.GetInt32(min, max + 1).ToString();
    }

    public static string GenerateFor(Order order, Settings.AppSettings settings)
        => string.IsNullOrEmpty(order.DeliveryCode)
            ? Generate(settings.DeliveryCodeLength)
            : order.DeliveryCode;
}
