using System.Text.Json;
using ContractTesting;

namespace ContractTesting.Tests;

public class ContractSerializerTests
{
    private const string PactJson = """
        {
          "consumer": { "name": "orders-web" },
          "provider": { "name": "orders-api" },
          "interactions": [
            {
              "description": "GET /orders/42 returns the order",
              "providerState": "order 42 exists",
              "request": {
                "method": "GET",
                "path": "/orders/42",
                "headers": { "Accept": "application/json", "X-Trace": ["a", "b"] }
              },
              "response": {
                "status": 200,
                "headers": { "Content-Type": "application/json" },
                "body": { "id": 42, "items": [1, 2] }
              }
            },
            {
              "description": "DELETE /orders/42 returns no content",
              "providerState": null,
              "request": { "method": "DELETE", "path": "/orders/42" },
              "response": { "status": 204, "body": "plain text" }
            }
          ]
        }
        """;

    [Fact]
    public void Deserialize_ReadsConsumerProviderAndInteractions()
    {
        var contract = ContractSerializer.Deserialize(PactJson);

        Assert.Equal("orders-web", contract.Consumer);
        Assert.Equal("orders-api", contract.Provider);
        Assert.Equal(2, contract.Interactions.Count);

        var first = contract.Interactions[0];
        Assert.Equal("GET /orders/42 returns the order", first.Description);
        Assert.Equal("order 42 exists", first.ProviderState);
        Assert.Equal("GET", first.Request.Method);
        Assert.Equal("/orders/42", first.Request.Path);
        Assert.Equal("application/json", first.Request.Headers!["Accept"]);
        Assert.Equal("a, b", first.Request.Headers["X-Trace"]);
        Assert.Equal(200, first.Response.StatusCode);
        Assert.Equal("application/json", first.Response.Headers!["Content-Type"]);
    }

    [Fact]
    public void Deserialize_ObjectAndArrayBodies_BecomeRawJson()
    {
        var contract = ContractSerializer.Deserialize(PactJson);

        Assert.Equal("""{ "id": 42, "items": [1, 2] }""", contract.Interactions[0].Response.Body);
    }

    [Fact]
    public void Deserialize_StringBody_IsKeptAsIs()
    {
        var contract = ContractSerializer.Deserialize(PactJson);

        Assert.Equal("plain text", contract.Interactions[1].Response.Body);
    }

    [Fact]
    public void Deserialize_MissingOptionalFields_LeavesThemNull()
    {
        var contract = ContractSerializer.Deserialize(PactJson);
        var second = contract.Interactions[1];

        Assert.Null(second.ProviderState);
        Assert.Null(second.Request.Headers);
        Assert.Null(second.Request.Body);
        Assert.Null(second.Response.Headers);
    }

    [Fact]
    public void Deserialize_RoundTripsThroughSerialize()
    {
        var contract = ContractSerializer.Deserialize(PactJson);

        var reparsed = ContractSerializer.Deserialize(ContractSerializer.Serialize(contract));

        // Records hold collections by reference, so compare the canonical JSON instead of the objects.
        Assert.Equal(ContractSerializer.Serialize(contract), ContractSerializer.Serialize(reparsed));
    }

    [Theory]
    [InlineData("""{ "provider": { "name": "p" }, "interactions": [] }""", "$.consumer")]
    [InlineData("""{ "consumer": {}, "provider": { "name": "p" }, "interactions": [] }""", "$.consumer.name")]
    [InlineData("""{ "consumer": { "name": "c" }, "provider": { "name": "p" } }""", "$.interactions")]
    [InlineData("""{ "consumer": { "name": "c" }, "provider": { "name": "p" }, "interactions": [ { "description": "d", "request": { "method": "GET", "path": "/" } } ] }""", "$.interactions[0].response")]
    [InlineData("""{ "consumer": { "name": "c" }, "provider": { "name": "p" }, "interactions": [ { "description": "d", "request": { "method": "GET", "path": "/" }, "response": {} } ] }""", "$.interactions[0].response.status")]
    public void Deserialize_MissingRequiredField_ThrowsJsonExceptionNamingIt(string json, string missingPath)
    {
        var ex = Assert.Throws<JsonException>(() => ContractSerializer.Deserialize(json));

        Assert.Contains(missingPath, ex.Message);
    }

    [Fact]
    public void Deserialize_InvalidJson_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() => ContractSerializer.Deserialize("{ not json"));
    }

    [Fact]
    public void Deserialize_NullInput_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ContractSerializer.Deserialize(null!));
    }
}
