using System.Security.Cryptography;
using System.Text;

namespace TellaStore.Services.Paymob;

/// <summary>
/// ترتيب حقول HMAC الرسمي لـ Paymob Transaction Callback.
/// لا تغيّر الترتيب — أي اختلاف يجعل كل التوقيعات غير صالحة.
/// </summary>
public static class PaymobHmac
{
    public static readonly string[] FieldOrder =
    {
        "amount_cents",
        "created_at",
        "currency",
        "error_occured",
        "has_parent_transaction",
        "id",
        "integration_id",
        "is_3d_secure",
        "is_auth",
        "is_capture",
        "is_refunded",
        "is_standalone_payment",
        "is_voided",
        "order.id",
        "owner",
        "pending",
        "source_data.pan",
        "source_data.sub_type",
        "source_data.type",
        "success"
    };

    public static string BuildMessage(IReadOnlyDictionary<string, string?> fields)
    {
        var sb = new StringBuilder();
        foreach (var field in FieldOrder)
            sb.Append(fields.TryGetValue(field, out var value) ? value ?? string.Empty : string.Empty);
        return sb.ToString();
    }

    public static bool Validate(string message, string secret, string? receivedHmac)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(receivedHmac))
            return false;

        var expected = Convert.ToHexString(
            HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message)))
            .ToLowerInvariant();

        var actual = receivedHmac.Trim().ToLowerInvariant();
        if (expected.Length != actual.Length)
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(actual));
    }
}
