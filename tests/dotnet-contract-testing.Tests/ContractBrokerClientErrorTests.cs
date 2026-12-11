using System.Net;
using ContractTesting;

namespace ContractTesting.Tests;

public class ContractBrokerClientErrorTests
{
    private const string Token = "tok-7f3a9c-secret";

    [Fact]
    public async Task PublishAsync_Conflict_MessageContainsBrokerBody()
    {
        var handler = new FakeBrokerHandler(_ => Json(HttpStatusCode.Conflict, "{\"error\":\"pact changed\"}"));
        var client = CreateClient(handler, new ContractTestingOptions { BrokerUrl = new Uri("https://broker.example.com") });

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.PublishAsync(CreateContract()));

        Assert.Contains("pact changed", ex.Message, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
    }

    [Fact]
    public async Task PublishAsync_HugeErrorBody_IsTruncated()
    {
        var handler = new FakeBrokerHandler(_ => Json(HttpStatusCode.BadRequest, new string('x', 100_000)));
        var client = CreateClient(handler, new ContractTestingOptions { BrokerUrl = new Uri("https://broker.example.com") });

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.PublishAsync(CreateContract()));

        Assert.True(ex.Message.Length < 5000, $"Message was {ex.Message.Length} characters.");
        Assert.EndsWith("...", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublishAsync_ErrorMessage_DoesNotContainToken()
    {
        var handler = new FakeBrokerHandler(_ => Json(HttpStatusCode.Unauthorized, "{\"error\":\"unauthorized\"}"));
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri("https://broker.example.com"),
            BrokerToken = Token,
        });

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.PublishAsync(CreateContract()));

        Assert.DoesNotContain(Token, ex.Message, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
    }

    [Fact]
    public async Task PublishAsync_BodyEchoingToken_IsRedacted()
    {
        var handler = new FakeBrokerHandler(_ => Json(HttpStatusCode.Unauthorized, $"{{\"error\":\"bad token {Token}\"}}"));
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri("https://broker.example.com"),
            BrokerToken = Token,
        });

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.PublishAsync(CreateContract()));

        Assert.DoesNotContain(Token, ex.Message, StringComparison.Ordinal);
        Assert.Contains("[redacted]", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublishAsync_BrokerUrlWithQuery_QueryIsDropped()
    {
        var handler = new FakeBrokerHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri("https://broker.example.com/base/?x=1#top"),
        });

        var uri = await client.PublishAsync(CreateContract());

        Assert.Equal(string.Empty, uri.Query);
        Assert.Equal(string.Empty, uri.Fragment);
        Assert.StartsWith("/base/pacts/provider/", uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(uri, handler.LastRequestUri);
    }

    private static ContractBrokerClient CreateClient(FakeBrokerHandler handler, ContractTestingOptions options) =>
        new(new HttpClient(handler), options);

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    private static Contract CreateContract() =>
        new("orders-web", "orders-api", new[]
        {
            new ContractInteraction(
                "GET /orders/1 returns the order",
                null,
                new ContractRequest("GET", "/orders/1"),
                new ContractResponse(200, null, "{\"id\":1}")),
        });

    private sealed class FakeBrokerHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public FakeBrokerHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _respond = respond;
        }

        public Uri? LastRequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            return Task.FromResult(_respond(request));
        }
    }
}
