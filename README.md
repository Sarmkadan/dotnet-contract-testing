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

Early scaffold. Public API is defined; implementations throw `NotImplementedException`.

## License

MIT - see [LICENSE](LICENSE).
