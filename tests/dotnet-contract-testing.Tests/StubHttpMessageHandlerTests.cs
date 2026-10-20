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
