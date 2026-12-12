using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TellaStore.Models.Entities;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Paymob;
using TellaStore.Settings;

namespace TellaStore.Services;

/// <summary>
/// تكامل Paymob Intention API + التحقق من HMAC.
/// لا يسجّل أي أسرار أو bodies أو بيانات بطاقات.
/// </summary>
public class PaymobService : IPaymobService
{
    private readonly HttpClient _httpClient;
    private readonly PaymobSettings _settings;
    private readonly ILogger<PaymobService> _logger;

    public PaymobService(
        HttpClient httpClient,
        IOptions<PaymobSettings> settings,
        ILogger<PaymobService> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
    }

    public bool IsConfigured => _settings.IsConfigured;

    public async Task<PaymobIntentionResult> CreateIntentionAsync(
        Order order,
        string customerEmail,
        string customerName,
        string? phone,
        string specialReference,
        string notificationUrl,
        string redirectionUrl,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.IsConfigured)
            return PaymobIntentionResult.Fail("بوابة الدفع غير مضبوطة");

        var (firstName, lastName) = SplitName(customerName);
        var amountCents = (long)Math.Round(order.Total * 100m, MidpointRounding.AwayFromZero);
        if (amountCents <= 0)
            return PaymobIntentionResult.Fail("إجمالي الطلب غير صالح للدفع");

        var payload = new
        {
            amount = amountCents,
            currency = _settings.Currency,
            payment_methods = new[] { _settings.IntegrationId },
            special_reference = specialReference,
            notification_url = notificationUrl,
            redirection_url = redirectionUrl,
            expiration = Math.Max(1, _settings.IntentionExpirationMinutes) * 60,
            billing_data = new
            {
                first_name = firstName,
                last_name = lastName,
                email = string.IsNullOrWhiteSpace(customerEmail) ? "no-reply@tella.local" : customerEmail,
                phone_number = string.IsNullOrWhiteSpace(phone) ? "01000000000" : phone,
                street = Truncate(order.ShippingStreet, 100) ?? "NA",
                building = "NA",
                floor = "NA",
                apartment = "NA",
                city = Truncate(order.ShippingCity, 50) ?? "NA",
                state = Truncate(order.ShippingGovernorate, 50) ?? "NA",
                country = "EG",
                postal_code = "NA",
                shipping_method = "NA"
            },
            customer = new
            {
                first_name = firstName,
                last_name = lastName,
                email = string.IsNullOrWhiteSpace(customerEmail) ? "no-reply@tella.local" : customerEmail,
                phone_number = string.IsNullOrWhiteSpace(phone) ? "01000000000" : phone
            }
        };

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_settings.BaseUrl.TrimEnd('/')}/v1/intention/");
            request.Headers.Authorization = new AuthenticationHeaderValue("Token", _settings.SecretKey);
            request.Content = JsonContent.Create(payload);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // لا نسجّل الـ body — قد يحتوي بيانات حساسة.
                _logger.LogWarning(
                    "Paymob intention creation failed with HTTP {StatusCode} for Order #{OrderId}",
                    (int)response.StatusCode, order.Id);
                return PaymobIntentionResult.Fail("تعذر إنشاء جلسة الدفع. يرجى المحاولة مرة أخرى.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;

            var intentionId = GetString(root, "id");
            var clientSecret = GetString(root, "client_secret");

            if (string.IsNullOrWhiteSpace(intentionId) || string.IsNullOrWhiteSpace(clientSecret))
            {
                _logger.LogWarning(
                    "Paymob intention response is missing id/client_secret for Order #{OrderId}", order.Id);
                return PaymobIntentionResult.Fail("استجابة غير صالحة من بوابة الدفع.");
            }

            return PaymobIntentionResult.Ok(intentionId, clientSecret);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogError(ex, "Paymob intention request failed for Order #{OrderId}", order.Id);
            return PaymobIntentionResult.Fail("تعذر الاتصال ببوابة الدفع. يرجى المحاولة مرة أخرى.");
        }
    }

    public bool ValidateHmac(IReadOnlyDictionary<string, string?> fields, string? receivedHmac)
    {
        var message = PaymobHmac.BuildMessage(fields);
        return PaymobHmac.Validate(message, _settings.HmacSecret, receivedHmac);
    }

    public string BuildCheckoutUrl(string clientSecret)
        => $"{_settings.BaseUrl.TrimEnd('/')}/unifiedcheckout/" +
           $"?publicKey={Uri.EscapeDataString(_settings.PublicKey)}" +
           $"&clientSecret={Uri.EscapeDataString(clientSecret)}";

    private static (string First, string Last) SplitName(string? fullName)
    {
        var parts = (fullName ?? string.Empty)
            .Trim()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0) return ("Customer", "NA");
        if (parts.Length == 1) return (Truncate(parts[0], 50)!, "NA");

        return (Truncate(parts[0], 50)!, Truncate(string.Join(' ', parts.Skip(1)), 50)!);
    }

    private static string? Truncate(string? value, int maxLength)
        => string.IsNullOrWhiteSpace(value)
            ? value
            : value.Length <= maxLength ? value : value[..maxLength];

    private static string? GetString(JsonElement root, string property)
        => root.TryGetProperty(property, out var element)
            ? element.ValueKind switch
            {
                JsonValueKind.String => element.GetString(),
                JsonValueKind.Number => element.GetRawText(),
                _ => null
            }
            : null;
}
