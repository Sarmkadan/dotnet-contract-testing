# dotnet-contract-testing

Consumer-driven contract testing for .NET microservices with source-generated stubs.

Consumers describe the interactions they need from a provider; the library turns that
description into (a) a JSON contract the provider team verifies against their real service and
(b) a compile-time generated HTTP stub the consumer uses in its own tests. No shared test
environment, no hand-written mocks that drift from reality.

## Features

- Fluent, Pact-style builder: `Given / UponReceiving / WithRequest / WillRespondWith`
- Provider verification: replays every interaction against a live `HttpClient` and reports mismatches
- Source-generated stubs: strongly typed `HttpMessageHandler` emitted at build time, zero reflection
- Strict or lenient stub mode (throw vs. 404 on undeclared requests)
- Optional broker publishing (Pact Broker compatible) with consumer versioning
- `net8.0`, nullable-enabled, warnings as errors

## Quick start

Consumer side:

```csharp
using ContractTesting;

var tester = new ContractTester(consumer: "orders-web", provider: "orders-api");

var contract = tester
    .Given("order 42 exists")
    .UponReceiving("a request for order 42")
    .WithRequest("GET", "/orders/42")
    .WillRespondWith(200, """{ "id": 42, "status": "shipped" }""")
    .Build();

// Use the stub in the consumer's own tests
using var http = new HttpClient(tester.CreateHandler(contract)) { BaseAddress = new("http://orders-api") };
var order = await http.GetFromJsonAsync<Order>("/orders/42");

// Persist for the provider team
await tester.WriteAsync(contract);
```

Provider side:

```csharp
var result = await tester.VerifyAsync(contract, providerClient);
Assert.True(result.Success, string.Join("\n", result.Failures.Select(f => f.Reason)));
```

## Usage

The examples below are complete. Examples 1 and 2 are top-level statements in a console project;
example 3 is an xUnit test class.

### 1. Multi-interaction contract with a POST body

Each interaction starts with `Given` (optional), `UponReceiving` and `WithRequest`, and ends with
`WillRespondWith`. `Build()` returns an immutable `IContract` with the interactions in declaration order.

```csharp
using System.Net.Http;
using System.Net.Http.Json;
using ContractTesting;

var tester = new ContractTester(consumer: "orders-web", provider: "orders-api");

var contract = tester
    .Given("order 42 exists")
    .UponReceiving("a request for order 42")
    .WithRequest("GET", "/orders/42")
    .WillRespondWith(200, """{ "id": 42, "status": "shipped" }""")
    .Given("customer 7 exists")
    .UponReceiving("a request to place an order for customer 7")
    .WithRequest("POST", "/orders", body: """{ "customerId": 7, "sku": "A-100" }""")
    .WillRespondWith(201, """{ "id": 43, "status": "pending" }""")
    .Build();

using var http = new HttpClient(tester.CreateHandler(contract)) { BaseAddress = new("http://orders-api") };

var created = await http.PostAsJsonAsync("/orders", new { customerId = 7, sku = "A-100" });
Console.WriteLine(created.StatusCode); // Created

// Writes ./contracts/orders-web-orders-api.json (Pact-v3 JSON)
await tester.WriteAsync(contract);
```

The request body is compared as JSON when both the declared and the actual body parse, so the
whitespace and property order of the request do not matter. `WriteAsync` produces a Pact-v3 document,
so an existing Pact Broker can consume the file.

### 2. Lenient stubs and the 404 vs. throw behaviour

`ContractTestingOptions` controls the stub and verification behaviour. `StrictStubs` defaults to `true`.
`ContractsDirectory` defaults to `./contracts`.

```csharp
using System.Net.Http;
using ContractTesting;

var options = new ContractTestingOptions
{
    StrictStubs = false,
    ContractsDirectory = "./pacts",
};

var tester = new ContractTester(consumer: "orders-web", provider: "orders-api", options);

var contract = tester
    .Given("order 42 exists")
    .UponReceiving("a request for order 42")
    .WithRequest("GET", "/orders/42")
    .WillRespondWith(200, """{ "id": 42, "status": "shipped" }""")
    .Build();

using var http = new HttpClient(tester.CreateHandler(contract)) { BaseAddress = new("http://orders-api") };

var declared = await http.GetAsync("/orders/42");   // 200 OK, from the contract
var undeclared = await http.GetAsync("/orders/99"); // 404 Not Found, no exception

await tester.WriteAsync(contract);                  // ./pacts/orders-web-orders-api.json
```

The stub handler behaves differently for requests the contract does not describe:

- `StrictStubs = true` (default): `SendAsync` throws `InvalidOperationException` naming the method, the
  path and the contract. The consumer test fails at the point of the undeclared call, which catches
  consumers that call endpoints nobody has agreed on.
- `StrictStubs = false`: the handler returns an empty `404 Not Found`. The consumer code sees a normal
  HTTP response and has to handle it, for example with `EnsureSuccessStatusCode()`.

Either way the handler records the request before matching it. `CreateHandler` returns the base
`HttpMessageHandler` type; cast it to `StubHttpMessageHandler` to read `ReceivedRequests`.

### 3. Reading `VerificationResult.Failures` in an xUnit test

`VerifyAsync` replays every interaction against the provider and never stops at the first mismatch.
Each `VerificationFailure` pairs the failing `ContractInteraction` with a human-readable `Reason`.
The example uses a stand-in provider so it runs on its own; in a real project, `providerClient` points
at your running provider.

```csharp
using System.Net;
using System.Text;
using ContractTesting;
using Xunit.Abstractions;

public sealed class OrdersApiContractTests
{
    private readonly ITestOutputHelper _output;

    public OrdersApiContractTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task OrdersApi_HonoursOrder42Contract()
    {
        var tester = new ContractTester(consumer: "orders-web", provider: "orders-api");

        var contract = tester
            .Given("order 42 exists")
            .UponReceiving("a request for order 42")
            .WithRequest("GET", "/orders/42")
            .WillRespondWith(200, """{ "id": 42, "status": "shipped" }""")
            .Build();

        using var providerClient = new HttpClient(new FakeOrdersApi()) { BaseAddress = new("http://orders-api") };

        var result = await tester.VerifyAsync(contract, providerClient);

        foreach (var failure in result.Failures)
        {
            _output.WriteLine($"{failure.Interaction.Description}: {failure.Reason}");
        }

        Assert.True(result.Success, "The provider does not honour the contract; see the test output.");
    }
}

// Stand-in for the running provider. Replace it with your real provider client.
public sealed class FakeOrdersApi : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{ "id": 42, "status": "shipped" }""", Encoding.UTF8, "application/json"),
        });
}
```

When an interaction fails, the output contains the interaction description followed by the reason, for
example `a request for order 42: expected status 200 but got 500`. Transport errors and timeouts are
also reported as failures, so one unreachable provider does not hide the other interactions' results.

## Installation

```bash
dotnet add package DotnetContractTesting
```

Or build from source:

```bash
git clone <repo-url>
cd dotnet-contract-testing
dotnet build
dotnet test
```

## Status

Pre-1.0 (0.1.0). Implemented and covered by tests: the consumer builder, `CreateHandler` (stub handler,
strict or lenient), `VerifyAsync` (provider verification), `WriteAsync` (Pact-v3 JSON) and
`ContractBrokerClient.PublishAsync`. `GenerateSource` emits stub C# as text. The Roslyn source generator
that would emit stubs at build time is not in the repository yet, so stubs are created at runtime with
`CreateHandler`.

## License

MIT - see [LICENSE](LICENSE).
