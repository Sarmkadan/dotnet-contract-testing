using System.Reflection;
using ContractTesting;

namespace ContractTesting.Tests;

public class StubHttpMessageHandlerGuardTests
{
    private static readonly MethodInfo SendAsyncMethod = typeof(StubHttpMessageHandler)
        .GetMethod("SendAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Constructor_NullContract_Throws(bool strict)
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new StubHttpMessageHandler(null!, strict));

        Assert.Equal("contract", ex.ParamName);
    }

    [Fact]
    public async Task SendAsync_NullRequest_Throws()
    {
        using var handler = new StubHttpMessageHandler(EmptyContract(), strict: true);

        // HttpMessageInvoker and HttpClient reject null requests before reaching the handler,
        // so the protected SendAsync is called directly.
        var task = (Task<HttpResponseMessage>)SendAsyncMethod.Invoke(handler, new object?[] { null, CancellationToken.None })!;

        var ex = await Assert.ThrowsAsync<ArgumentNullException>(() => task);
        Assert.Equal("request", ex.ParamName);
    }

    [Fact]
    public async Task SendAsync_RequestWithoutUri_ThrowsInvalidOperationException()
    {
        using var handler = new StubHttpMessageHandler(EmptyContract(), strict: false);
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, (Uri?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => invoker.SendAsync(request, CancellationToken.None));

        Assert.Equal("Request has no URI", ex.Message);
    }

    [Fact]
    public async Task SendAsync_RequestWithoutUri_IsNotRecorded()
    {
        var handler = new StubHttpMessageHandler(EmptyContract(), strict: false);
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, (Uri?)null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => invoker.SendAsync(request, CancellationToken.None));

        Assert.Empty(handler.ReceivedRequests);
    }

    [Fact]
    public void BrokerClientConstructor_NullHttpClient_Throws()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new ContractBrokerClient(null!, new ContractTestingOptions()));

        Assert.Equal("httpClient", ex.ParamName);
    }

    [Fact]
    public void BrokerClientConstructor_NullOptions_Throws()
    {
        using var httpClient = new HttpClient();

        var ex = Assert.Throws<ArgumentNullException>(() => new ContractBrokerClient(httpClient, null!));

        Assert.Equal("options", ex.ParamName);
    }

    private static IContract EmptyContract()
    {
        return new ContractTester("orders-web", "orders-api").UponReceiving("GET /health")
            .WithRequest("GET", "/health")
            .WillRespondWith(200)
            .Build();
    }
}
