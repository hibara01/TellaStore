using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace TellaStore.Services.Paymob;

/// <summary>
/// يحوّل callback من Paymob (JSON أو form-urlencoded) إلى بيانات موحّدة.
/// لا يتحقق من HMAC — هذه مسؤولية IPaymobService.
/// </summary>
public static class PaymobCallbackParser
{
    public static PaymobCallbackPayload ParseJson(JsonElement root, string? hmacFromQuery)
    {
        var obj = root.ValueKind == JsonValueKind.Object &&
                  root.TryGetProperty("obj", out var nested) &&
                  nested.ValueKind == JsonValueKind.Object
            ? nested
            : root;

        var fields = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in PaymobHmac.FieldOrder)
            fields[field] = GetPath(obj, field);

        var hmac = FirstNonEmpty(
            hmacFromQuery,
            GetPath(root, "hmac"),
            GetPath(obj, "hmac"));

        var data = BuildData(
            transactionId: GetPath(obj, "id"),
            paymobOrderId: GetPath(obj, "order.id"),
            merchantOrderId: GetPath(obj, "order.merchant_order_id")
                             ?? GetPath(obj, "order.special_reference"),
            amountCents: GetPath(obj, "amount_cents"),
            currency: GetPath(obj, "currency"),
            success: GetPath(obj, "success"),
            pending: GetPath(obj, "pending"),
            failureReason: GetPath(obj, "data.message") ?? GetPath(obj, "data.txn_response_code"),
            maskedPan: GetPath(obj, "source_data.pan"),
            sourceType: GetPath(obj, "source_data.type"),
            sourceSubType: GetPath(obj, "source_data.sub_type"));

        return new PaymobCallbackPayload(data, fields, hmac);
    }

    public static PaymobCallbackPayload ParseForm(IFormCollection form, string? hmacFromQuery)
    {
        var fields = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["amount_cents"] = GetForm(form, "amount_cents"),
            ["created_at"] = GetForm(form, "created_at"),
            ["currency"] = GetForm(form, "currency"),
            ["error_occured"] = GetForm(form, "error_occured"),
            ["has_parent_transaction"] = GetForm(form, "has_parent_transaction"),
            ["id"] = GetForm(form, "id"),
            ["integration_id"] = GetForm(form, "integration_id"),
            ["is_3d_secure"] = GetForm(form, "is_3d_secure"),
            ["is_auth"] = GetForm(form, "is_auth"),
            ["is_capture"] = GetForm(form, "is_capture"),
            ["is_refunded"] = GetForm(form, "is_refunded"),
            ["is_standalone_payment"] = GetForm(form, "is_standalone_payment"),
            ["is_voided"] = GetForm(form, "is_voided"),
            ["order.id"] = FirstNonEmpty(
                GetForm(form, "order.id"),
                GetForm(form, "order[id]"),
                GetForm(form, "order_id"),
                GetNestedJsonValue(form, "order", "id")),
            ["owner"] = GetForm(form, "owner"),
            ["pending"] = GetForm(form, "pending"),
            ["source_data.pan"] = FirstNonEmpty(
                GetForm(form, "source_data.pan"),
                GetForm(form, "source_data[pan]")),
            ["source_data.sub_type"] = FirstNonEmpty(
                GetForm(form, "source_data.sub_type"),
                GetForm(form, "source_data[sub_type]")),
            ["source_data.type"] = FirstNonEmpty(
                GetForm(form, "source_data.type"),
                GetForm(form, "source_data[type]")),
            ["success"] = GetForm(form, "success")
        };

        var hmac = FirstNonEmpty(hmacFromQuery, GetForm(form, "hmac"));

        var data = BuildData(
            transactionId: GetForm(form, "id"),
            paymobOrderId: fields["order.id"],
            merchantOrderId: FirstNonEmpty(
                GetForm(form, "merchant_order_id"),
                GetForm(form, "order.merchant_order_id"),
                GetForm(form, "order[merchant_order_id]"),
                GetForm(form, "special_reference"),
                GetForm(form, "order.special_reference"),
                GetNestedJsonValue(form, "order", "merchant_order_id")),
            amountCents: GetForm(form, "amount_cents"),
            currency: GetForm(form, "currency"),
            success: GetForm(form, "success"),
            pending: GetForm(form, "pending"),
            failureReason: FirstNonEmpty(
                GetForm(form, "data.message"),
                GetForm(form, "data[message]"),
                GetForm(form, "txn_response_code")),
            maskedPan: fields["source_data.pan"],
            sourceType: fields["source_data.type"],
            sourceSubType: fields["source_data.sub_type"]);

        return new PaymobCallbackPayload(data, fields, hmac);
    }

    private static PaymobCallbackData? BuildData(
        string? transactionId,
        string? paymobOrderId,
        string? merchantOrderId,
        string? amountCents,
        string? currency,
        string? success,
        string? pending,
        string? failureReason,
        string? maskedPan,
        string? sourceType,
        string? sourceSubType)
    {
        if (string.IsNullOrWhiteSpace(transactionId) ||
            string.IsNullOrWhiteSpace(merchantOrderId) ||
            !long.TryParse(amountCents, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount))
            return null;

        return new PaymobCallbackData(
            TransactionId: transactionId.Trim(),
            PaymobOrderId: paymobOrderId?.Trim(),
            MerchantOrderId: merchantOrderId.Trim(),
            AmountCents: amount,
            Currency: (currency ?? string.Empty).Trim().ToUpperInvariant(),
            Success: ParseBool(success),
            Pending: ParseBool(pending),
            FailureReason: Truncate(failureReason, 500),
            MaskedPan: Truncate(maskedPan, 20),
            SourceType: Truncate(sourceType, 50),
            SourceSubType: Truncate(sourceSubType, 50));
    }

    private static string? GetForm(IFormCollection form, string key)
        => form.TryGetValue(key, out var values) ? values.FirstOrDefault() : null;

    private static string? GetNestedJsonValue(IFormCollection form, string parent, string child)
    {
        var raw = GetForm(form, parent);
        if (string.IsNullOrWhiteSpace(raw)) return null;

        try
        {
            using var document = JsonDocument.Parse(raw);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? GetPath(document.RootElement, child)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? GetPath(JsonElement element, string path)
    {
        var current = element;
        foreach (var segment in path.Split('.'))
        {
            if (current.ValueKind != JsonValueKind.Object ||
                !current.TryGetProperty(segment, out var next))
                return null;
            current = next;
        }

        return current.ValueKind switch
        {
            JsonValueKind.String => current.GetString(),
            JsonValueKind.Number => current.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => null,
            _ => current.GetRawText()
        };
    }

    private static bool ParseBool(string? value)
        => bool.TryParse(value, out var parsed) && parsed
           || value == "1";

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static string? Truncate(string? value, int maxLength)
        => string.IsNullOrWhiteSpace(value)
            ? value
            : value.Length <= maxLength ? value : value[..maxLength];
}
