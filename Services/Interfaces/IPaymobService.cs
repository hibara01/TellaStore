using TellaStore.Models.Entities;
using TellaStore.Services.Paymob;

namespace TellaStore.Services.Interfaces;

public interface IPaymobService
{
    bool IsConfigured { get; }

    Task<PaymobIntentionResult> CreateIntentionAsync(
        Order order,
        string customerEmail,
        string customerName,
        string? phone,
        string specialReference,
        string notificationUrl,
        string redirectionUrl,
        CancellationToken cancellationToken = default);

    bool ValidateHmac(IReadOnlyDictionary<string, string?> fields, string? receivedHmac);

    string BuildCheckoutUrl(string clientSecret);
}
