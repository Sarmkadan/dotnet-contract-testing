using ContractTesting;

namespace ContractTesting.Tests;

public class ContractTesterGuardTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankConsumer_Throws(string? consumer)
    {
        Assert.ThrowsAny<ArgumentException>(() => new ContractTester(consumer!, "orders-api"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankProvider_Throws(string? provider)
    {
        Assert.ThrowsAny<ArgumentException>(() => new ContractTester("orders-web", provider!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Given_BlankProviderState_Throws(string? providerState)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.ThrowsAny<ArgumentException>(() => tester.Given(providerState!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UponReceiving_BlankDescription_Throws(string? description)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.ThrowsAny<ArgumentException>(() => tester.UponReceiving(description!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void WithRequest_BlankMethod_Throws(string? method)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.ThrowsAny<ArgumentException>(() => tester.WithRequest(method!, "/orders/42"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void WithRequest_BlankPath_Throws(string? path)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.ThrowsAny<ArgumentException>(() => tester.WithRequest("GET", path!));
    }

    [Theory]
    [InlineData("orders/42")]
    [InlineData("http://orders-api/orders/42")]
    [InlineData(" /orders/42")]
    public void WithRequest_PathNotStartingWithSlash_Throws(string path)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var ex = Assert.Throws<ArgumentException>(() => tester.WithRequest("GET", path));
        Assert.Equal("path", ex.ParamName);
    }

    [Theory]
    [InlineData("//evil.example/x")]
    [InlineData("/\\evil")]
    [InlineData("/orders/42#frag")]
    [InlineData("/orders/ 42")]
    [InlineData("/a\tb")]
    public void WithRequest_UnsafePath_Throws(string path)
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders");

        var ex = Assert.Throws<ArgumentException>(() => tester.WithRequest("GET", path));
        Assert.Equal("path", ex.ParamName);
    }

    [Theory]
    [InlineData("GET /x")]
    [InlineData("GE T")]
    [InlineData("GET\n")]
    public void WithRequest_InvalidMethodToken_Throws(string method)
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders");

        var ex = Assert.Throws<ArgumentException>(() => tester.WithRequest(method, "/orders"));
        Assert.Equal("method", ex.ParamName);
    }

    [Theory]
    [InlineData("PATCH")]
    [InlineData("PROPFIND")]
    [InlineData("x-custom")]
    public void WithRequest_CustomTokenMethod_IsAccepted(string method)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var contract = tester.UponReceiving("custom method")
            .WithRequest(method, "/orders")
            .WillRespondWith(200)
            .Build();

        Assert.Equal(method.ToUpperInvariant(), contract.Interactions[0].Request.Method);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(600)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void WillRespondWith_StatusOutsideRange_Throws(int statusCode)
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /health")
            .WithRequest("GET", "/health");

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => tester.WillRespondWith(statusCode));
        Assert.Equal("statusCode", ex.ParamName);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(599)]
    public void WillRespondWith_StatusAtBoundaries_IsAccepted(int statusCode)
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var contract = tester.UponReceiving("GET /health")
            .WithRequest("GET", "/health")
            .WillRespondWith(statusCode)
            .Build();

        Assert.Equal(statusCode, contract.Interactions[0].Response.StatusCode);
    }
}
