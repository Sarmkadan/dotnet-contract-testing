# dotnet-contract-testing

Consumer-driven contract testing library for .NET microservices. Target: `net8.0`.

## Commands

```bash
dotnet build                                   # build solution (warnings are errors)
dotnet test                                    # run xUnit tests
dotnet test --filter FullyQualifiedName~ContractTesterTests
dotnet pack src/dotnet-contract-testing -c Release   # produce NuGet package
```

## Layout

- `src/dotnet-contract-testing/` - library, namespace `ContractTesting`, assembly `DotnetContractTesting`
  - `IContract.cs` - contract model (`IContract`, `ContractInteraction`, `ContractRequest`, `ContractResponse`)
  - `IContractBuilder.cs` - consumer-side fluent builder
  - `IContractVerifier.cs` - provider-side verification + `VerificationResult`
  - `IStubGenerator.cs` - stub handler / source generation
  - `ContractTestingOptions.cs` - configuration
  - `ContractTester.cs` - main facade implementing all three interfaces (currently stubs)
- `tests/dotnet-contract-testing.Tests/` - xUnit tests
- `Directory.Build.props` - shared compiler settings (Nullable, LangVersion latest, TreatWarningsAsErrors)

## Architecture

Three roles, one facade:

1. Builder collects interactions into an immutable `IContract` (records, no mutation after `Build()`).
2. Stub generator turns a contract into an `HttpMessageHandler` (runtime) or C# source (planned Roslyn generator).
3. Verifier replays the contract against a real provider via `HttpClient` and returns `VerificationResult`.

Contract JSON on disk should stay Pact-v3 compatible so an existing Pact Broker can consume it.

## Conventions

- File-scoped namespaces, 4-space indent, braces always (enforced by `.editorconfig`, `EnforceCodeStyleInBuild`)
- Public API has XML docs (`GenerateDocumentationFile` is on; missing docs fail the build)
- Records for data, sealed classes for behaviour
- Private fields `_camelCase`
- No `Co-Authored-By` trailers in commits
- Do not push to remote unless explicitly asked
