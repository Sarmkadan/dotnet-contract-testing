using System.Net;
using System.Runtime.Loader;
using ContractTesting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ContractTesting.Tests;

/// <summary>
/// Compiles the output of <see cref="IStubGenerator.GenerateSource"/> in memory with Roslyn and runs the resulting stub,
/// so that emitter mistakes (broken literals, bad escaping) fail the build instead of shipping.
/// </summary>
public class GeneratedStubCompilationTests
{
    private const string Namespace = "Generated.Stubs";
    private const string OrdersBody = "{\"id\":42,\"status\":\"shipped\"}";

    [Fact]
    public async Task Generated_SingleGet_ReturnsDeclaredStatusAndBody()
    {
        var contract = ContractFor("orders-api", Interaction("GET", "/orders/42", 200, OrdersBody));
        using var stub = CompileStub(contract, "OrdersApiStub");
        using var client = stub.CreateClient();

        using var response = await client.GetAsync("/orders/42");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OrdersBody, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Generated_UnknownPath_Returns404()
    {
        var contract = ContractFor("orders-api", Interaction("GET", "/orders/42", 200, OrdersBody));
        using var stub = CompileStub(contract, "OrdersApiStub");
        using var client = stub.CreateClient();

        using var response = await client.GetAsync("/orders/43");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Generated_BodyWithTripleQuotes_Compiles()
    {
        // Runs of three and four quotes, ending in a quote: the raw literal delimiter must outgrow the longest run.
        const string body = "say \"\"\" then \"\"\"\" end\"";
        var contract = ContractFor("quotes-api", Interaction("GET", "/quotes/1", 200, body));
        using var stub = CompileStub(contract, "QuotesApiStub");
        using var client = stub.CreateClient();

        using var response = await client.GetAsync("/quotes/1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(body, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void Generated_PathWithQuotesAndBackslash_Compiles()
    {
        var contract = ContractFor("files-api", Interaction("GET", "/files/a\"b\\c", 200, "ok"));
        using var stub = CompileStub(contract, "FilesApiStub");

        Assert.NotNull(stub.CreateHandler());
    }

    [Fact]
    public async Task Generated_ProviderNameWithDigitsAndSymbols_Compiles()
    {
        // "42-orders.api" -> "42OrdersApi" -> leading digit gets an underscore: "_42OrdersApiStub".
        var contract = ContractFor("42-orders.api", Interaction("GET", "/orders/42", 200, OrdersBody));
        using var stub = CompileStub(contract, "_42OrdersApiStub");
        using var client = stub.CreateClient();

        using var response = await client.GetAsync("/orders/42");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OrdersBody, await response.Content.ReadAsStringAsync());
    }

    private static Contract ContractFor(string provider, params ContractInteraction[] interactions) =>
        new("orders-web", provider, interactions);

    private static ContractInteraction Interaction(string method, string path, int status, string? body = null) =>
        new(
            Description: $"{method} {path}",
            ProviderState: null,
            Request: new ContractRequest(method, path),
            Response: new ContractResponse(status, Body: body));

    private static CompiledStub CompileStub(Contract contract, string stubClassName)
    {
        var source = new ContractTester(contract.Consumer, contract.Provider).GenerateSource(contract, Namespace);
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), path: "GeneratedStub.g.cs");
        var compilation = CSharpCompilation.Create(
            "GeneratedStub_" + Guid.NewGuid().ToString("N"),
            new[] { tree },
            TrustedPlatformReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        using var assemblyStream = new MemoryStream();
        var emit = compilation.Emit(assemblyStream);
        var errors = emit.Diagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .ToArray();
        Assert.True(
            emit.Success && errors.Length == 0,
            "Generated stub failed to compile:\n" + string.Join("\n", errors) + "\n--- source ---\n" + source);

        assemblyStream.Position = 0;
        var context = new AssemblyLoadContext(compilation.AssemblyName, isCollectible: true);
        var assembly = context.LoadFromStream(assemblyStream);
        var type = assembly.GetType($"{Namespace}.{stubClassName}", throwOnError: false);
        Assert.NotNull(type);

        return new CompiledStub(context, type);
    }

    private static IEnumerable<MetadataReference> TrustedPlatformReferences() =>
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path));

    private sealed class CompiledStub : IDisposable
    {
        private readonly AssemblyLoadContext _context;
        private readonly Type _stubType;

        public CompiledStub(AssemblyLoadContext context, Type stubType)
        {
            _context = context;
            _stubType = stubType;
        }

        public HttpMessageHandler CreateHandler()
        {
            var handler = Activator.CreateInstance(_stubType) as HttpMessageHandler;
            Assert.NotNull(handler);
            return handler;
        }

        public HttpClient CreateClient() => new(CreateHandler()) { BaseAddress = new Uri("http://localhost/") };

        public void Dispose() => _context.Unload();
    }
}
