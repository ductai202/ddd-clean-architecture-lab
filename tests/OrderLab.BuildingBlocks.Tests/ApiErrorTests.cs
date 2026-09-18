using System.Text;
using OrderLab.BuildingBlocks.Api;

namespace OrderLab.BuildingBlocks.Tests;

public sealed class ApiErrorTests
{
    [Fact]
    public void Api_error_preserves_stable_contract_fields()
    {
        var error = new ApiError("ORDER_NOT_FOUND", 404, "Order not found", "The order does not exist.");

        Assert.Equal("ORDER_NOT_FOUND", error.Code);
        Assert.Equal(404, error.Status);
        Assert.Equal("Order not found", error.Title);
        Assert.Equal("The order does not exist.", error.Detail);
    }

    [Fact]
    public void Validation_error_preserves_field_and_messages()
    {
        var error = new ApiValidationError("items[0].quantity", ["Quantity must be positive."]);

        Assert.Equal("items[0].quantity", error.Field);
        Assert.Equal(["Quantity must be positive."], error.Messages);
    }

    [Fact]
    public void Correlation_id_preserves_a_safe_supplied_value()
    {
        var correlationId = CorrelationId.From("request-12345");

        Assert.Equal("request-12345", correlationId.Value);
    }

    [Fact]
    public void Correlation_id_generates_a_safe_value_for_invalid_input()
    {
        var correlationId = CorrelationId.From(new string('a', 256));

        Assert.NotEmpty(correlationId.Value);
        Assert.True(correlationId.Value.Length <= 255);
        Assert.Equal(correlationId.Value.Length, Encoding.ASCII.GetByteCount(correlationId.Value));
    }

    [Fact]
    public void Correlation_id_rejects_empty_whitespace_and_non_ascii_values()
    {
        Assert.NotEqual("", CorrelationId.From("").Value);
        Assert.NotEqual("   ", CorrelationId.From("   ").Value);
        Assert.NotEqual("request-🎯", CorrelationId.From("request-🎯").Value);
    }
}