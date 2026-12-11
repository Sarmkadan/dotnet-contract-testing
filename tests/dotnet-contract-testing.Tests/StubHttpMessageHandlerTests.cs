using System.Text;
using ContractTesting;

namespace ContractTesting.Tests;

public class StubHttpMessageHandlerTests
{
    private static IContract BuildOrderContract()
    {
        return new FakeContract("orders-web", "orders-api", new[]
        {
            new ContractInteraction(
                Description: "GET /orders/42 returns the order",
                ProviderState: null,
                Request: new ContractRequest(Method: "GET", Path: "/orders/42"),
                Response: new ContractResponse(
                    StatusCode: 200,
                    Body: "{\"id\":42,\"item\":\"pizza\"}"))
        });
    }

    [Fact]
    public async Task DeclaredGetReturns200AndBody()
    {
        var contract = BuildOrderContract();
        var tester = new ContractTester("orders-web", "orders-api");
        using var handler = tester.CreateHandler(contract);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.GetAsync("/orders/42");

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("{\"id\":42,\"item\":\"pizza\"}", body);
    }

    [Fact]
    public async Task DeclaredResponseHasApplicationJsonContentType()
    {
        var contract = BuildOrderContract();
        var tester = new ContractTester("orders-web", "orders-api");
        using var handler = tester.CreateHandler(contract);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.GetAsync("/orders/42");

        Assert.NotNull(response.Content.Headers.ContentType);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task UndeclaredPathWithStrictStubsThrowsInvalidOperationException()
    {
        var contract = BuildOrderContract();
        var tester = new ContractTester("orders-web", "orders-api",
            new ContractTestingOptions { StrictStubs = true });
        using var handler = tester.CreateHandler(contract);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/orders/999"));
    }

    [Fact]
    public async Task UndeclaredPathWithStrictStubsFalseReturns404()
    {
        var contract = BuildOrderContract();
        var tester = new ContractTester("orders-web", "orders-api",
            new ContractTestingOptions { StrictStubs = false });
        using var handler = tester.CreateHandler(contract);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.GetAsync("/orders/999");

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MethodMismatchTreatedAsUndeclared()
    {
        var contract = BuildOrderContract();
        var tester = new ContractTester("orders-web", "orders-api",
            new ContractTestingOptions { StrictStubs = false });
        using var handler = tester.CreateHandler(contract);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        // POST to a GET-only path should be treated as undeclared
        var response = await client.PostAsync("/orders/42", new StringContent("{}"));

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }

    private static IContract BuildCreateOrderContract(string? requestBody)
    {
        return new FakeContract("orders-web", "orders-api", new[]
        {
            new ContractInteraction(
                Description: "POST /orders creates an order",
                ProviderState: null,
                Request: new ContractRequest(Method: "POST", Path: "/orders", Body: requestBody),
                Response: new ContractResponse(StatusCode: 201, Body: "{\"id\":7}"))
        });
    }

    [Fact]
    public async Task JsonBodyMatchesRegardlessOfWhitespace()
    {
        var handler = new StubHttpMessageHandler(BuildCreateOrderContract("{\"item\":\"pizza\",\"qty\":2}"), strict: false);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.PostAsync("/orders",
            new StringContent("{ \"item\" : \"pizza\",\n  \"qty\": 2 }", Encoding.UTF8, "application/json"));

        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task DifferentJsonBodyReturns404WhenNotStrict()
    {
        var handler = new StubHttpMessageHandler(BuildCreateOrderContract("{\"item\":\"pizza\"}"), strict: false);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.PostAsync("/orders",
            new StringContent("{\"item\":\"burger\"}", Encoding.UTF8, "application/json"));

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DifferentJsonBodyThrowsWhenStrict()
    {
        var handler = new StubHttpMessageHandler(BuildCreateOrderContract("{\"item\":\"pizza\"}"), strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.PostAsync("/orders", new StringContent("{\"item\":\"burger\"}", Encoding.UTF8, "application/json")));
    }

    [Fact]
    public async Task NonJsonBodyIsComparedAsTrimmedText()
    {
        var handler = new StubHttpMessageHandler(BuildCreateOrderContract("pizza-order"), strict: false);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var matching = await client.PostAsync("/orders", new StringContent("  pizza-order\n"));
        var different = await client.PostAsync("/orders", new StringContent("burger-order"));

        Assert.Equal(System.Net.HttpStatusCode.Created, matching.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, different.StatusCode);
    }

    [Fact]
    public async Task NullInteractionBodyMatchesAnyBody()
    {
        var handler = new StubHttpMessageHandler(BuildCreateOrderContract(requestBody: null), strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var withBody = await client.PostAsync("/orders", new StringContent("{\"anything\":true}", Encoding.UTF8, "application/json"));
        var withoutBody = await client.PostAsync("/orders", new ByteArrayContent(Array.Empty<byte>()));

        Assert.Equal(System.Net.HttpStatusCode.Created, withBody.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Created, withoutBody.StatusCode);
    }

    [Fact]
    public async Task ReceivedRequestsRecordsEveryRequestWithReadableBody()
    {
        var handler = new StubHttpMessageHandler(BuildCreateOrderContract("{\"item\":\"pizza\"}"), strict: false);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        await client.PostAsync("/orders", new StringContent("{\"item\":\"pizza\"}", Encoding.UTF8, "application/json"));
        await client.PostAsync("/orders", new StringContent("{\"item\":\"burger\"}", Encoding.UTF8, "application/json"));

        Assert.Equal(2, handler.ReceivedRequests.Count);
        Assert.Equal("/orders", handler.ReceivedRequests[0].RequestUri!.AbsolutePath);
        Assert.Equal("{\"item\":\"burger\"}", await handler.ReceivedRequests[1].Content!.ReadAsStringAsync());
    }

    private static IContract BuildGetContract(string path, IReadOnlyDictionary<string, string>? responseHeaders, string? body)
    {
        return new FakeContract("orders-web", "orders-api", new[]
        {
            new ContractInteraction(
                Description: $"GET {path}",
                ProviderState: null,
                Request: new ContractRequest(Method: "GET", Path: path),
                Response: new ContractResponse(StatusCode: 200, Headers: responseHeaders, Body: body))
        });
    }

    [Fact]
    public async Task DeclaredContentTypeHeader_OverridesJsonDefault()
    {
        var contract = BuildGetContract("/orders/42",
            new Dictionary<string, string> { ["Content-Type"] = "application/problem+json" },
            "{\"title\":\"gone\"}");
        var handler = new StubHttpMessageHandler(contract, strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.GetAsync("/orders/42");

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task ContentLanguageHeader_IsReturned()
    {
        var contract = BuildGetContract("/orders/42",
            new Dictionary<string, string> { ["Content-Language"] = "de-DE" },
            "{\"id\":42}");
        var handler = new StubHttpMessageHandler(contract, strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.GetAsync("/orders/42");

        Assert.Contains("de-DE", response.Content.Headers.ContentLanguage);
    }

    [Fact]
    public async Task ContentHeaderOnBodylessResponse_IsReturned()
    {
        var contract = BuildGetContract("/orders/42",
            new Dictionary<string, string> { ["Content-Language"] = "de-DE" },
            body: null);
        var handler = new StubHttpMessageHandler(contract, strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.GetAsync("/orders/42");

        Assert.Contains("de-DE", response.Content.Headers.ContentLanguage);
    }

    [Fact]
    public async Task PathWithSpace_MatchesEncodedRequest()
    {
        var contract = BuildGetContract("/files/my report.pdf", responseHeaders: null, body: "{}");
        var handler = new StubHttpMessageHandler(contract, strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.GetAsync("/files/my report.pdf");

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PathWithEncodedUnicode_MatchesUnencodedContractPath()
    {
        var contract = BuildGetContract("/users/jörg", responseHeaders: null, body: "{}");
        var handler = new StubHttpMessageHandler(contract, strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var response = await client.GetAsync("/users/j%C3%B6rg");

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }

    private sealed class FakeContract : IContract
    {
        public FakeContract(string consumer, string provider, IReadOnlyList<ContractInteraction> interactions)
        {
            Consumer = consumer;
            Provider = provider;
            Interactions = interactions;
        }

        public string Consumer { get; }
        public string Provider { get; }
        public IReadOnlyList<ContractInteraction> Interactions { get; }
    }
}
