using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using TellaStore.Services.Paymob;
using Xunit;

namespace TellaStore.Tests;

public class PaymobCallbackParserTests
{
    private const string JsonBody = """
    {
      "type": "TRANSACTION",
      "obj": {
        "id": 123456,
        "amount_cents": 25000,
        "created_at": "2026-01-01T10:00:00.000000",
        "currency": "EGP",
        "error_occured": false,
        "has_parent_transaction": false,
        "integration_id": 12345,
        "is_3d_secure": true,
        "is_auth": false,
        "is_capture": false,
        "is_refunded": false,
        "is_standalone_payment": true,
        "is_voided": false,
        "order": {
          "id": 987,
          "merchant_order_id": "TELLA-1-abcdef"
        },
        "owner": 42,
        "pending": false,
        "source_data": {
          "pan": "2346",
          "sub_type": "MasterCard",
          "type": "card"
        },
        "success": true,
        "data": {
          "message": "Approved"
        }
      }
    }
    """;

    [Fact]
    public void ParseJson_ExtractsNestedTransactionAndHmacFields()
    {
        using var document = JsonDocument.Parse(JsonBody);

        var payload = PaymobCallbackParser.ParseJson(document.RootElement, "query-hmac");

        Assert.Equal("query-hmac", payload.Hmac);
        Assert.NotNull(payload.Data);

        var data = payload.Data!;
        Assert.Equal("123456", data.TransactionId);
        Assert.Equal("987", data.PaymobOrderId);
        Assert.Equal("TELLA-1-abcdef", data.MerchantOrderId);
        Assert.Equal(25000, data.AmountCents);
        Assert.Equal("EGP", data.Currency);
        Assert.True(data.Success);
        Assert.False(data.Pending);
        Assert.Equal("2346", data.MaskedPan);
        Assert.Equal("card", data.SourceType);
        Assert.Equal("MasterCard", data.SourceSubType);

        Assert.Equal("25000", payload.HmacFields["amount_cents"]);
        Assert.Equal("987", payload.HmacFields["order.id"]);
        Assert.Equal("2346", payload.HmacFields["source_data.pan"]);
        Assert.Equal("true", payload.HmacFields["success"]);
    }

    [Fact]
    public void ParseJson_UsesHmacFromBodyWhenQueryMissing()
    {
        const string bodyWithHmac = """
        { "hmac": "body-hmac", "obj": { "id": 1, "amount_cents": 100, "currency": "EGP",
          "order": { "id": 2, "merchant_order_id": "REF-1" }, "pending": false, "success": true } }
        """;

        using var document = JsonDocument.Parse(bodyWithHmac);
        var payload = PaymobCallbackParser.ParseJson(document.RootElement, null);

        Assert.Equal("body-hmac", payload.Hmac);
        Assert.Equal("100", payload.HmacFields["amount_cents"]);
        Assert.Equal("REF-1", payload.Data!.MerchantOrderId);
    }

    [Fact]
    public void ParseJson_ReturnsNullDataWhenRequiredFieldsMissing()
    {
        using var document = JsonDocument.Parse("""{ "obj": { "id": 1 } }""");

        var payload = PaymobCallbackParser.ParseJson(document.RootElement, null);

        Assert.Null(payload.Data);
    }

    [Fact]
    public void ParseForm_ExtractsFieldsAndNestedOrderId()
    {
        var form = new FormCollection(new Dictionary<string, StringValues>
        {
            ["amount_cents"] = "25000",
            ["created_at"] = "2026-01-01T10:00:00",
            ["currency"] = "EGP",
            ["error_occured"] = "false",
            ["has_parent_transaction"] = "false",
            ["id"] = "123456",
            ["integration_id"] = "12345",
            ["is_3d_secure"] = "true",
            ["is_auth"] = "false",
            ["is_capture"] = "false",
            ["is_refunded"] = "false",
            ["is_standalone_payment"] = "true",
            ["is_voided"] = "false",
            ["order.id"] = "987",
            ["order.merchant_order_id"] = "TELLA-1-abcdef",
            ["owner"] = "42",
            ["pending"] = "false",
            ["source_data.pan"] = "2346",
            ["source_data.sub_type"] = "MasterCard",
            ["source_data.type"] = "card",
            ["success"] = "true",
            ["hmac"] = "form-hmac"
        });

        var payload = PaymobCallbackParser.ParseForm(form, null);

        Assert.Equal("form-hmac", payload.Hmac);
        Assert.NotNull(payload.Data);
        Assert.Equal("123456", payload.Data!.TransactionId);
        Assert.Equal("987", payload.Data.PaymobOrderId);
        Assert.Equal("TELLA-1-abcdef", payload.Data.MerchantOrderId);
        Assert.Equal(25000, payload.Data.AmountCents);
        Assert.True(payload.Data.Success);
        Assert.Equal("987", payload.HmacFields["order.id"]);
    }

    [Fact]
    public void Parse_HandlesNestedJsonInsideFormOrderField()
    {
        var form = new FormCollection(new Dictionary<string, StringValues>
        {
            ["amount_cents"] = "100",
            ["currency"] = "EGP",
            ["id"] = "55",
            ["order"] = """{"id": 77, "merchant_order_id": "REF-FORM"}""",
            ["pending"] = "false",
            ["success"] = "true"
        });

        var payload = PaymobCallbackParser.ParseForm(form, null);

        Assert.NotNull(payload.Data);
        Assert.Equal("77", payload.Data!.PaymobOrderId);
        Assert.Equal("REF-FORM", payload.Data.MerchantOrderId);
    }
}
