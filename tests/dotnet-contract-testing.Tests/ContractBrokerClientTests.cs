using System.Net;
using System.Text;
using System.Text.Json;
using ContractTesting;

namespace ContractTesting.Tests;

public class ContractBrokerClientTests
{
    private const string BrokerHost = "https://broker.example.com/";

    [Fact]
    public async Task PublishAsync_SendsPutToPactPath()
    {
        var handler = new RecordingBrokerHandler();
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri(BrokerHost),
            ConsumerVersion = "abc123",
        });

        var uri = await client.PublishAsync(CreateContract());

        const string expected = "https://broker.example.com/pacts/provider/orders-api/consumer/orders-web/version/abc123";
        Assert.Equal(HttpMethod.Put, handler.Method);
        Assert.Equal(expected, handler.RequestUri?.AbsoluteUri);
        Assert.Equal(expected, uri.AbsoluteUri);
    }

    [Fact]
    public async Task PublishAsync_BrokerUrlWithBasePath_KeepsPath()
    {
        var handler = new RecordingBrokerHandler();
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri("https://host/pact-broker/"),
            ConsumerVersion = "1",
        });

        var uri = await client.PublishAsync(CreateContract());

        const string expected = "https://host/pact-broker/pacts/provider/orders-api/consumer/orders-web/version/1";
        Assert.Equal(expected, handler.RequestUri?.AbsoluteUri);
        Assert.Equal(expected, uri.AbsoluteUri);
    }

    [Fact]
    public async Task PublishAsync_EscapesNamesAndVersion()
    {
        var handler = new RecordingBrokerHandler();
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri(BrokerHost),
            ConsumerVersion = "1.0+build/7",
        });

        var uri = await client.PublishAsync(CreateContract(provider: "orders api"));

        const string expected = "https://broker.example.com/pacts/provider/orders%20api/consumer/orders-web/version/1.0%2Bbuild%2F7";
        Assert.Equal(expected, uri.AbsoluteUri);
        Assert.Equal(expected, handler.RequestUri?.AbsoluteUri);
    }

    [Fact]
    public async Task PublishAsync_WithToken_SendsBearer()
    {
        var handler = new RecordingBrokerHandler();
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri(BrokerHost),
            BrokerToken = "tok-test-value",
            ConsumerVersion = "1",
        });

        await client.PublishAsync(CreateContract());

        Assert.Equal("Bearer tok-test-value", handler.Authorization);
    }

    [Fact]
    public async Task PublishAsync_WithoutToken_SendsNoAuthorization()
    {
        var handler = new RecordingBrokerHandler();
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri(BrokerHost),
            ConsumerVersion = "1",
        });

        await client.PublishAsync(CreateContract());

        Assert.Null(handler.Authorization);
    }

    [Fact]
    public async Task PublishAsync_BodyIsPactJson()
    {
        var handler = new RecordingBrokerHandler();
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri(BrokerHost),
            ConsumerVersion = "1",
        });

        await client.PublishAsync(CreateContract());

        Assert.NotNull(handler.Body);
        using var document = JsonDocument.Parse(handler.Body);
        Assert.Equal("orders-web", document.RootElement.GetProperty("consumer").GetProperty("name").GetString());
    }

    [Fact]
    public async Task PublishAsync_NoBrokerUrl_ThrowsInvalidOperation()
    {
        var handler = new RecordingBrokerHandler();
        var client = CreateClient(handler, new ContractTestingOptions());

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.PublishAsync(CreateContract()));

        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task PublishAsync_ErrorStatus_ThrowsHttpRequestException()
    {
        var handler = new RecordingBrokerHandler { StatusCode = HttpStatusCode.Conflict };
        var client = CreateClient(handler, new ContractTestingOptions
        {
            BrokerUrl = new Uri(BrokerHost),
            ConsumerVersion = "1",
        });

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.PublishAsync(CreateContract()));

        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
    }

    [Fact]
    public async Task PublishAsync_NoConsumerVersion_UsesEntryAssemblyOrFallback()
    {
        var handler = new RecordingBrokerHandler();
        var client = CreateClient(handler, new ContractTestingOptions { BrokerUrl = new Uri(BrokerHost) });

        var uri = await client.PublishAsync(CreateContract());

        var lastSegment = uri.Segments[^1];
        Assert.False(string.IsNullOrEmpty(lastSegment));
    }

    private static ContractBrokerClient CreateClient(RecordingBrokerHandler handler, ContractTestingOptions options) =>
        new(new HttpClient(handler), options);

    private static Contract CreateContract(string provider = "orders-api") =>
        new("orders-web", provider, new[]
        {
            new ContractInteraction(
                "GET /orders/1 returns the order",
                null,
                new ContractRequest("GET", "/orders/1"),
                new ContractResponse(200, null, "{\"id\":1}")),
        });

    private sealed class RecordingBrokerHandler : HttpMessageHandler
    {
        public HttpStatusCode StatusCode { get; init; } = HttpStatusCode.OK;

        public int Calls { get; private set; }

        public HttpMethod? Method { get; private set; }

        public Uri? RequestUri { get; private set; }

        public string? Authorization { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Method = request.Method;
            RequestUri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            return new HttpResponseMessage(StatusCode)
            {
                Content = new StringContent("{\"error\":\"rejected\"}", Encoding.UTF8, "application/json"),
            };
        }
    }
}
