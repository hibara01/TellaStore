using System.Security.Cryptography;
using System.Text;
using TellaStore.Services.Paymob;
using Xunit;

namespace TellaStore.Tests;

public class PaymobHmacTests
{
    private const string Secret = "test-hmac-secret";

    private static Dictionary<string, string?> BuildFields() => new()
    {
        ["amount_cents"] = "25000",
        ["created_at"] = "2026-01-01T10:00:00Z",
        ["currency"] = "EGP",
        ["error_occured"] = "false",
        ["has_parent_transaction"] = "false",
        ["id"] = "987654",
        ["integration_id"] = "12345",
        ["is_3d_secure"] = "true",
        ["is_auth"] = "false",
        ["is_capture"] = "false",
        ["is_refunded"] = "false",
        ["is_standalone_payment"] = "true",
        ["is_voided"] = "false",
        ["order.id"] = "555",
        ["owner"] = "42",
        ["pending"] = "false",
        ["source_data.pan"] = "2346",
        ["source_data.sub_type"] = "MasterCard",
        ["source_data.type"] = "card",
        ["success"] = "true"
    };

    [Fact]
    public void BuildMessage_ConcatenatesFieldsInOfficialOrder()
    {
        var message = PaymobHmac.BuildMessage(BuildFields());

        Assert.Equal(
            "25000" +
            "2026-01-01T10:00:00Z" +
            "EGP" +
            "false" +
            "false" +
            "987654" +
            "12345" +
            "true" +
            "false" +
            "false" +
            "false" +
            "true" +
            "false" +
            "555" +
            "42" +
            "false" +
            "2346" +
            "MasterCard" +
            "card" +
            "true",
            message);
    }

    [Fact]
    public void BuildMessage_MissingFieldsBecomeEmptyStrings()
    {
        var message = PaymobHmac.BuildMessage(new Dictionary<string, string?>
        {
            ["amount_cents"] = "100",
            ["currency"] = "EGP",
            ["success"] = "true"
        });

        Assert.Equal("100EGPtrue", message);
    }

    [Fact]
    public void Validate_AcceptsCorrectSignature()
    {
        var message = PaymobHmac.BuildMessage(BuildFields());
        var signature = Convert.ToHexString(
            HMACSHA512.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(message)))
            .ToLowerInvariant();

        Assert.True(PaymobHmac.Validate(message, Secret, signature));
        Assert.True(PaymobHmac.Validate(message, Secret, signature.ToUpperInvariant()));
    }

    [Fact]
    public void Validate_RejectsTamperedMessageOrSignature()
    {
        var message = PaymobHmac.BuildMessage(BuildFields());
        var signature = Convert.ToHexString(
            HMACSHA512.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(message)));

        Assert.False(PaymobHmac.Validate(message + "x", Secret, signature));
        Assert.False(PaymobHmac.Validate(message, Secret, "deadbeef"));
        Assert.False(PaymobHmac.Validate(message, Secret, null));
        Assert.False(PaymobHmac.Validate(message, string.Empty, signature));
    }
}
