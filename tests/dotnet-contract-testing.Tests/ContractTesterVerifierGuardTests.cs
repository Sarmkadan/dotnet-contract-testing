using ContractTesting;

namespace ContractTesting.Tests;

// These guards must throw on the call itself. Assert.Throws (not ThrowsAsync) is what proves that:
// an exception inside the returned Task would escape Assert.Throws as a faulted task instead.
public class ContractTesterVerifierGuardTests
{
    [Fact]
    public void VerifyAsync_NullContract_ThrowsEagerly()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        using var client = new HttpClient();

        var ex = Assert.Throws<ArgumentNullException>(() => { _ = tester.VerifyAsync(null!, client); });
        Assert.Equal("contract", ex.ParamName);
    }

    [Fact]
    public void VerifyAsync_NullClient_ThrowsEagerly()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var ex = Assert.Throws<ArgumentNullException>(() => { _ = tester.VerifyAsync(HealthContract(), null!); });
        Assert.Equal("client", ex.ParamName);
    }

    [Fact]
    public void VerifyAsync_ClientWithoutBaseAddress_ThrowsEagerly()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        using var client = new HttpClient();

        var ex = Assert.Throws<ArgumentException>(() => { _ = tester.VerifyAsync(HealthContract(), client); });
        Assert.Equal("client", ex.ParamName);
    }

    [Fact]
    public async Task VerifyAsync_ClientWithBaseAddress_DoesNotThrowEagerly()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        var contract = HealthContract();
        using var client = new HttpClient(new StubHttpMessageHandler(contract, strict: false))
        {
            BaseAddress = new Uri("http://orders-api.test"),
        };

        var result = await tester.VerifyAsync(contract, client);

        Assert.True(result.Success);
    }

    [Fact]
    public void CreateHandler_NullContract_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var ex = Assert.Throws<ArgumentNullException>(() => tester.CreateHandler(null!));
        Assert.Equal("contract", ex.ParamName);
    }

    [Fact]
    public void WriteAsync_NullContract_ThrowsEagerly()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var ex = Assert.Throws<ArgumentNullException>(() => { _ = tester.WriteAsync(null!); });
        Assert.Equal("contract", ex.ParamName);
    }

    [Theory]
    [InlineData("1Stubs")]
    [InlineData("My..Stubs")]
    [InlineData(".Stubs")]
    [InlineData("Stubs.")]
    [InlineData("My Stubs")]
    [InlineData("My-Stubs")]
    [InlineData("My.2nd")]
    [InlineData("Stubs;")]
    public void GenerateSource_InvalidNamespace_ThrowsEagerly(string @namespace)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var ex = Assert.Throws<ArgumentException>(() => tester.GenerateSource(HealthContract(), @namespace));
        Assert.Equal("namespace", ex.ParamName);
    }

    [Theory]
    [InlineData("Stubs")]
    [InlineData("My.Tests._Stubs2")]
    [InlineData("_a.B1")]
    public void GenerateSource_ValidDottedNamespace_IsAccepted(string @namespace)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var source = tester.GenerateSource(HealthContract(), @namespace);

        Assert.Contains($"namespace {@namespace};", source, StringComparison.Ordinal);
    }

    private static IContract HealthContract() =>
        new ContractTester("orders-web", "orders-api")
            .UponReceiving("GET /health")
            .WithRequest("GET", "/health")
            .WillRespondWith(200)
            .Build();
}
