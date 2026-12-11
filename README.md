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

## Source-generated stubs

`IStubGenerator.GenerateSource(IContract, string @namespace)` returns C# source for a stub class instead
of a live handler. The class is named after the provider (`orders-api` becomes `OrdersApiStub`), derives
from `HttpMessageHandler` and has one `if` per interaction that matches the method and the absolute path.
Requests that match no interaction get a `404 Not Found`.

Write the generated source into the consumer's test project and use it like any other handler:

```csharp
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using ContractTesting;
using Orders.Tests.Stubs;

var tester = new ContractTester(consumer: "orders-web", provider: "orders-api");

var contract = tester
    .Given("order 42 exists")
    .UponReceiving("a request for order 42")
    .WithRequest("GET", "/orders/42")
    .WillRespondWith(200, """{ "id": 42, "status": "shipped" }""")
    .Build();

// Run this step whenever the contract changes. Path is relative to the test project's root.
string source = tester.GenerateSource(contract, "Orders.Tests.Stubs");
await File.WriteAllTextAsync("OrdersApiStub.g.cs", source);

// In a consumer test, after the file is compiled with the test project:
using var http = new HttpClient(new OrdersApiStub()) { BaseAddress = new("http://orders-api") };
var order = await http.GetFromJsonAsync<Order>("/orders/42");
```

The `.g.cs` file is compiled with the test project like any other source file, so the stub is available
without a runtime call to `CreateHandler`. Do not edit it by hand; regenerate it instead.

For the contract above, `GenerateSource` emits the following. The sample shows one interaction; a
contract with several interactions gets one `if` block per interaction, in declaration order.

```csharp
// <auto-generated/>
#nullable enable

namespace Orders.Tests.Stubs;

/// <summary>Stub that answers the requests of a consumer contract. Generated; do not edit.</summary>
public sealed class OrdersApiStub : global::System.Net.Http.HttpMessageHandler
{
    protected override global::System.Threading.Tasks.Task<global::System.Net.Http.HttpResponseMessage> SendAsync(
        global::System.Net.Http.HttpRequestMessage request,
        global::System.Threading.CancellationToken cancellationToken)
    {
        if (string.Equals(request.Method.Method, "GET", global::System.StringComparison.OrdinalIgnoreCase) && request.RequestUri?.AbsolutePath == "/orders/42")
        {
            var response = new global::System.Net.Http.HttpResponseMessage((global::System.Net.HttpStatusCode)200);
            response.Content = new global::System.Net.Http.StringContent("""
{ "id": 42, "status": "shipped" }
""", global::System.Text.Encoding.UTF8, "application/json");
            return global::System.Threading.Tasks.Task.FromResult(response);
        }
        return global::System.Threading.Tasks.Task.FromResult(new global::System.Net.Http.HttpResponseMessage(global::System.Net.HttpStatusCode.NotFound));
    }
}
```

Notes on the generated code:

- The emitted file is self-contained: it uses fully qualified names (`global::System...`), so it compiles
  without implicit usings or `using` directives.
- Declared response headers are emitted. Headers that `HttpResponseMessage.Headers` rejects (content headers such as
  `Content-Type`) are set on `Content.Headers` and replace the default, as in `CreateHandler`.
- A declared path that contains `?` is matched against the request's path and query; other paths are matched
  against the absolute path only, so the query string is ignored.
- The stub matches on method and path only. It does not check request headers or bodies, and
  it does not honour `StrictStubs`: undeclared requests always return 404. Use `CreateHandler` when you need
  body matching or strict mode.

### Runtime stub vs generated stub

| | Runtime stub (`CreateHandler`) | Generated stub (`GenerateSource`) |
|---|---|---|
| Reflection | None. The `IContract` is interpreted at runtime. | None. The stub is plain C# compiled with the test project. |
| Compile-time safety | None for the contract. A wrong path or status shows up when the test runs. | The generated code is compiled, so malformed output fails the build. The contract's paths and bodies are still checked only when the test runs. |
| Needs regeneration when the contract changes | No. The contract object is passed in at each run. | Yes. Re-run `GenerateSource` and rewrite the file. |
| Body matching and strict mode | Both supported (`StrictStubs`, JSON body comparison). | Not supported. Undeclared requests always return 404. |

Use the runtime stub for most consumer tests. Use the generated stub when the test project should not
depend on the library at run time, or when you want a readable file to step through.

### Publishing to a broker

`WriteAsync` writes contracts to disk. To upload them to a Pact-compatible broker, set the broker
options and use `ContractBrokerClient`:

- `ContractTestingOptions.BrokerUrl` (`Uri?`): the base URL of the broker. `null` (the default) disables publishing.
- `ContractTestingOptions.BrokerToken` (`string?`): sent as `Authorization: Bearer <token>`. Read it from a
  secret store or environment variable; do not commit it.
- `ContractTestingOptions.ConsumerVersion` (`string?`): the version the contract is published under, for
  example the commit SHA. When it is not set, the informational version of the entry assembly is used, and
  `0.0.0` when that is missing.

`ContractBrokerClient.PublishAsync(contract, ct)` sends the contract as a Pact-v3 document with
`PUT {BrokerUrl}/pacts/provider/{provider}/consumer/{consumer}/version/{version}` and returns that URI. It
throws `InvalidOperationException` when `BrokerUrl` is not set and `HttpRequestException` when the broker
responds with an error status. The caller owns the `HttpClient` passed to the constructor.

```csharp
using System.Net.Http;
using ContractTesting;

var options = new ContractTestingOptions
{
    BrokerUrl = new Uri("https://broker.example.com"),
    BrokerToken = Environment.GetEnvironmentVariable("PACT_BROKER_TOKEN"),
    ConsumerVersion = Environment.GetEnvironmentVariable("GIT_COMMIT_SHA"),
};

var tester = new ContractTester(consumer: "orders-web", provider: "orders-api", options);

var contract = tester
    .Given("order 42 exists")
    .UponReceiving("a request for order 42")
    .WithRequest("GET", "/orders/42")
    .WillRespondWith(200, """{ "id": 42, "status": "shipped" }""")
    .Build();

using var httpClient = new HttpClient();
var publisher = new ContractBrokerClient(httpClient, tester.Options);

var published = await publisher.PublishAsync(contract);
Console.WriteLine($"Published to {published}");
```

Publishing is separate from `WriteAsync`: the file is written only when you call `WriteAsync`, and the
broker is contacted only when you call `PublishAsync`.

### Dependency injection

`AddContractTesting` registers the services with these lifetimes:

- `IContractBuilder` is **transient**. Each resolution creates a new `ContractTester`, so interactions added in one
  test never leak into another contract built from the same container.
- `ContractTester`, `IContractVerifier` and `IStubGenerator` are **singletons** sharing one instance. Verification and
  stub generation keep no per-contract state.

```csharp
services.AddContractTesting("orders-web", "orders-api", o => o.StrictStubs = false);
```

Invalid options throw an `OptionsValidationException` on first resolution. Its message lists each invalid property,
for example `VerificationTimeout must be greater than zero.`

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
