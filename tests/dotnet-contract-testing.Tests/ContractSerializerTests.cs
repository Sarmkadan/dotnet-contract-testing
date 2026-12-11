using System.Text.Json;
using System.Text.Json.Nodes;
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

    [Fact]
    public void Serialize_EmitsPactV3Envelope()
    {
        var json = ContractSerializer.Serialize(BuildContract());

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("orders-web", root.GetProperty("consumer").GetProperty("name").GetString());
        Assert.Equal("orders-api", root.GetProperty("provider").GetProperty("name").GetString());
        Assert.Equal(2, root.GetProperty("interactions").GetArrayLength());
        Assert.Equal(
            "3.0.0",
            root.GetProperty("metadata").GetProperty("pactSpecification").GetProperty("version").GetString());
    }

    [Fact]
    public void Serialize_JsonStringRequestBody_IsEmittedAsObject()
    {
        var contract = BuildContract(requestBody: "{\"id\":42}");

        var json = ContractSerializer.Serialize(contract);

        using var document = JsonDocument.Parse(json);
        var body = document.RootElement
            .GetProperty("interactions")[0]
            .GetProperty("request")
            .GetProperty("body");

        Assert.Equal(JsonValueKind.Object, body.ValueKind);
        Assert.Equal(42, body.GetProperty("id").GetInt32());
    }

    [Fact]
    public void Serialize_ObjectBody_IsStillEmbeddedAsObject()
    {
        var json = ContractSerializer.Serialize(BuildContract());

        using var document = JsonDocument.Parse(json);
        var body = document.RootElement
            .GetProperty("interactions")[0]
            .GetProperty("response")
            .GetProperty("body");

        Assert.Equal(JsonValueKind.Object, body.ValueKind);
    }

    [Fact]
    public void RoundTrip_JsonStringLiteralBody_IsPreserved()
    {
        const string body = "\"hello\"";
        var original = BuildContractWithResponseBody(body);

        var copy = ContractSerializer.Deserialize(ContractSerializer.Serialize(original));

        Assert.Equal(body, Assert.Single(copy.Interactions).Response.Body);
    }

    [Fact]
    public void RoundTrip_PlainTextBody_IsPreserved()
    {
        const string body = "hello world";
        var original = BuildContractWithResponseBody(body);

        var copy = ContractSerializer.Deserialize(ContractSerializer.Serialize(original));

        Assert.Equal(body, Assert.Single(copy.Interactions).Response.Body);
    }

    [Fact]
    public void RoundTrip_NumberBody_IsPreserved()
    {
        const string body = "42";
        var original = BuildContractWithResponseBody(body);

        var copy = ContractSerializer.Deserialize(ContractSerializer.Serialize(original));

        Assert.Equal(body, Assert.Single(copy.Interactions).Response.Body);
    }

    [Fact]
    public void RoundTrip_PreservesConsumerProviderInteractionsAndBodies()
    {
        var original = BuildContract();

        var copy = ContractSerializer.Deserialize(ContractSerializer.Serialize(original));

        Assert.Equal(original.Consumer, copy.Consumer);
        Assert.Equal(original.Provider, copy.Provider);
        Assert.Equal(original.Interactions.Count, copy.Interactions.Count);

        for (var i = 0; i < original.Interactions.Count; i++)
        {
            var expected = original.Interactions[i];
            var actual = copy.Interactions[i];

            Assert.Equal(expected.Description, actual.Description);
            Assert.Equal(expected.Request.Method, actual.Request.Method);
            Assert.Equal(expected.Request.Path, actual.Request.Path);
            Assert.Equal(expected.Response.StatusCode, actual.Response.StatusCode);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.Request.Body!), JsonNode.Parse(actual.Request.Body!)));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.Response.Body!), JsonNode.Parse(actual.Response.Body!)));
        }
    }

    [Fact]
    public void RoundTrip_NullProviderStateAndBodies_StayNull()
    {
        var original = new FakeContract(
            "orders-web",
            "orders-api",
            [
                new ContractInteraction(
                    "DELETE /orders/42 returns no content",
                    ProviderState: null,
                    Request: new ContractRequest("DELETE", "/orders/42"),
                    Response: new ContractResponse(204)),
            ]);

        var copy = ContractSerializer.Deserialize(ContractSerializer.Serialize(original));

        var interaction = Assert.Single(copy.Interactions);
        Assert.Null(interaction.ProviderState);
        Assert.Null(interaction.Request.Body);
        Assert.Null(interaction.Response.Body);
    }

    [Fact]
    public void Serialize_NullHeaders_OmitsHeadersProperty()
    {
        var contract = new FakeContract(
            "orders-web",
            "orders-api",
            [
                new ContractInteraction(
                    "DELETE /orders/42 returns no content",
                    ProviderState: null,
                    Request: new ContractRequest("DELETE", "/orders/42"),
                    Response: new ContractResponse(204)),
            ]);

        var json = ContractSerializer.Serialize(contract);

        Assert.DoesNotContain("\"headers\"", json);
    }

    [Fact]
    public void RoundTrip_NullHeaders_StayNull()
    {
        var original = new FakeContract(
            "orders-web",
            "orders-api",
            [
                new ContractInteraction(
                    "DELETE /orders/42 returns no content",
                    ProviderState: null,
                    Request: new ContractRequest("DELETE", "/orders/42"),
                    Response: new ContractResponse(204)),
            ]);

        var copy = ContractSerializer.Deserialize(ContractSerializer.Serialize(original));

        var interaction = Assert.Single(copy.Interactions);
        Assert.Null(interaction.Request.Headers);
        Assert.Null(interaction.Response.Headers);
    }

    [Fact]
    public void Deserialize_EmptyHeadersObject_IsNull()
    {
        const string json = """
            {
              "consumer": { "name": "c" },
              "provider": { "name": "p" },
              "interactions": [
                {
                  "description": "d",
                  "request": { "method": "GET", "path": "/", "headers": {} },
                  "response": { "status": 200, "headers": {} }
                }
              ]
            }
            """;

        var interaction = Assert.Single(ContractSerializer.Deserialize(json).Interactions);

        Assert.Null(interaction.Request.Headers);
        Assert.Null(interaction.Response.Headers);
    }

    [Fact]
    public void Deserialize_Headers_AreCaseInsensitive()
    {
        var contract = ContractSerializer.Deserialize(PactJson);

        var headers = contract.Interactions[0].Response.Headers!;

        Assert.Equal("application/json", headers["content-type"]);
        Assert.True(headers.ContainsKey("CONTENT-TYPE"));
    }

    [Fact]
    public void Deserialize_HeaderNamesDifferingOnlyInCase_ThrowsJsonException()
    {
        const string json = """
            {
              "consumer": { "name": "c" },
              "provider": { "name": "p" },
              "interactions": [
                {
                  "description": "d",
                  "request": { "method": "GET", "path": "/", "headers": { "A": "1", "a": "2" } },
                  "response": { "status": 200 }
                }
              ]
            }
            """;

        var ex = Assert.Throws<JsonException>(() => ContractSerializer.Deserialize(json));

        Assert.Contains("$.interactions[0].request.headers.a", ex.Message);
    }

    [Fact]
    public void Deserialize_EmptyObject_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() => ContractSerializer.Deserialize("{}"));
    }

    private static FakeContract BuildContract(string? requestBody = "{\"id\":42}") => new(
        "orders-web",
        "orders-api",
        [
            new ContractInteraction(
                "GET /orders/42 returns the order",
                "order 42 exists",
                new ContractRequest("GET", "/orders/42", new Dictionary<string, string> { ["Accept"] = "application/json" }, requestBody),
                new ContractResponse(200, new Dictionary<string, string> { ["Content-Type"] = "application/json" }, "{\"id\":42,\"items\":[1,2]}")),
            new ContractInteraction(
                "POST /orders creates an order",
                ProviderState: null,
                Request: new ContractRequest("POST", "/orders", Body: "{\"sku\":\"A-1\",\"qty\":3}"),
                Response: new ContractResponse(201, Body: "{\"id\":43}")),
        ]);

    private static FakeContract BuildContractWithResponseBody(string body) => new(
        "orders-web",
        "orders-api",
        [
            new ContractInteraction(
                "GET /orders/42 returns the order",
                ProviderState: null,
                Request: new ContractRequest("GET", "/orders/42"),
                Response: new ContractResponse(200, Body: body)),
        ]);

    private sealed record FakeContract(
        string Consumer,
        string Provider,
        IReadOnlyList<ContractInteraction> Interactions) : IContract;
}
