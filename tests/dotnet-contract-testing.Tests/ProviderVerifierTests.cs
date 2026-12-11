using System.Text;
using ContractTesting;

namespace ContractTesting.Tests;

public class ProviderVerifierTests
{
    private const string OrderBody = """{"id":42,"total":10}""";

    [Fact]
    public async Task ExactStatusAndBody_Succeeds()
    {
        var contract = SingleInteractionContract(body: OrderBody);
        using var client = CreateClient(_ => JsonResponse(200, OrderBody));

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        Assert.True(result.Success);
        Assert.Empty(result.Failures);
    }

    [Fact]
    public async Task ServerError_RecordsOneFailureMentioningStatusAndInteraction()
    {
        var healthy = new ContractInteraction("GET /health", null, new ContractRequest("GET", "/health"), new ContractResponse(200));
        var failing = new ContractInteraction("GET /orders/42", null, new ContractRequest("GET", "/orders/42"), new ContractResponse(200));
        var contract = new Contract("orders-web", "orders-api", new[] { healthy, failing });
        using var client = CreateClient(request => request.RequestUri!.AbsolutePath == "/health"
            ? new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            : new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("500", failure.Reason);
        Assert.Same(failing, failure.Interaction);
    }

    [Fact]
    public async Task BodyMismatch_ReportsDifferingProperty()
    {
        var contract = SingleInteractionContract(body: OrderBody);
        using var client = CreateClient(_ => JsonResponse(200, """{"id":42,"total":12}"""));

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("total", failure.Reason);
    }

    [Fact]
    public async Task ExtraKeys_ToleratedWhenAllowUnexpectedKeysIsTrue()
    {
        var contract = SingleInteractionContract(body: """{"id":42}""");
        using var client = CreateClient(_ => JsonResponse(200, """{"id":42,"extra":true}"""));
        var tester = new ContractTester("orders-web", "orders-api", new ContractTestingOptions { AllowUnexpectedKeys = true });

        var result = await tester.VerifyAsync(contract, client);

        Assert.True(result.Success);
    }

    [Fact]
    public async Task ExtraKeys_RejectedWhenAllowUnexpectedKeysIsFalse()
    {
        var contract = SingleInteractionContract(body: """{"id":42}""");
        using var client = CreateClient(_ => JsonResponse(200, """{"id":42,"extra":true}"""));
        var tester = new ContractTester("orders-web", "orders-api", new ContractTestingOptions { AllowUnexpectedKeys = false });

        var result = await tester.VerifyAsync(contract, client);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("extra", failure.Reason);
    }

    [Fact]
    public async Task TransportError_RecordsFailureAndStillVerifiesOtherInteractions()
    {
        var broken = new ContractInteraction("GET /broken", null, new ContractRequest("GET", "/broken"), new ContractResponse(200));
        var healthy = new ContractInteraction("GET /health", null, new ContractRequest("GET", "/health"), new ContractResponse(200));
        var contract = new Contract("orders-web", "orders-api", new[] { broken, healthy });
        using var client = CreateClient(request => request.RequestUri!.AbsolutePath == "/broken"
            ? throw new HttpRequestException("connection refused")
            : new HttpResponseMessage(System.Net.HttpStatusCode.OK));

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        var failure = Assert.Single(result.Failures);
        Assert.Same(broken, failure.Interaction);
        Assert.Contains("connection refused", failure.Reason);
    }

    [Fact]
    public async Task Result_ReferencesTheSameContractInstance()
    {
        var contract = SingleInteractionContract(body: OrderBody);
        using var client = CreateClient(_ => JsonResponse(200, OrderBody));

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        Assert.Same(contract, result.Contract);
    }

    [Fact]
    public async Task Timeout_DuringBodyRead_IsRecordedAsFailure()
    {
        var contract = SingleInteractionContract(body: OrderBody);
        using var client = new HttpClient(new AsyncProviderHandler((_, _) =>
                Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StallingContent() })))
        {
            BaseAddress = new Uri("http://orders-api.test"),
        };
        var tester = new ContractTester("orders-web", "orders-api", new ContractTestingOptions { VerificationTimeout = TimeSpan.FromMilliseconds(100) });

        var result = await tester.VerifyAsync(contract, client);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("timed out after 0.1s", failure.Reason);
    }

    [Fact]
    public async Task Timeout_DuringSend_ReasonMentionsTimeout()
    {
        var contract = SingleInteractionContract(body: OrderBody);
        using var client = new HttpClient(new AsyncProviderHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return JsonResponse(200, OrderBody);
        }))
        {
            BaseAddress = new Uri("http://orders-api.test"),
        };
        var tester = new ContractTester("orders-web", "orders-api", new ContractTestingOptions { VerificationTimeout = TimeSpan.FromMilliseconds(100) });

        var result = await tester.VerifyAsync(contract, client);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("timed out after 0.1s", failure.Reason);
    }

    [Fact]
    public async Task HandlerThrowsInvalidOperation_IsRecordedAndNextInteractionStillVerified()
    {
        var broken = new ContractInteraction("GET /boom", null, new ContractRequest("GET", "/boom"), new ContractResponse(200));
        var healthy = new ContractInteraction("GET /health", null, new ContractRequest("GET", "/health"), new ContractResponse(200));
        var contract = new Contract("orders-web", "orders-api", new[] { broken, healthy });
        var seen = new List<string>();
        using var client = new HttpClient(new AsyncProviderHandler((request, _) =>
        {
            seen.Add(request.RequestUri!.AbsolutePath);
            return request.RequestUri!.AbsolutePath == "/boom"
                ? throw new InvalidOperationException("stub is misconfigured")
                : Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }))
        {
            BaseAddress = new Uri("http://orders-api.test"),
        };

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        var failure = Assert.Single(result.Failures);
        Assert.Same(broken, failure.Interaction);
        Assert.Contains("request failed: stub is misconfigured", failure.Reason);
        Assert.Equal(new[] { "/boom", "/health" }, seen);
    }

    [Fact]
    public async Task CallerCancellation_StillPropagates()
    {
        var contract = SingleInteractionContract(body: OrderBody);
        using var client = CreateClient(_ => JsonResponse(200, OrderBody));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client, cts.Token));
    }

    [Fact]
    public async Task VerifyAsync_DeclaredContentType_IsSentToProvider()
    {
        string? mediaType = null;
        using var client = CreateClient(request =>
        {
            mediaType = request.Content?.Headers.ContentType?.MediaType;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        });
        var contract = PostContract("<order/>", new Dictionary<string, string> { ["Content-Type"] = "application/xml" });

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        Assert.True(result.Success);
        Assert.Equal("application/xml", mediaType);
    }

    [Fact]
    public async Task VerifyAsync_NoDeclaredContentType_DefaultsToJson()
    {
        string? mediaType = null;
        using var client = CreateClient(request =>
        {
            mediaType = request.Content?.Headers.ContentType?.MediaType;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        });
        var contract = PostContract("""{"id":42}""", headers: null);

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        Assert.True(result.Success);
        Assert.Equal("application/json", mediaType);
    }

    [Fact]
    public async Task VerifyAsync_ContentLanguageHeader_IsSent()
    {
        IEnumerable<string>? languages = null;
        using var client = CreateClient(request =>
        {
            languages = request.Content?.Headers.ContentLanguage.ToArray();
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        });
        var contract = PostContract("""{"id":42}""", new Dictionary<string, string> { ["Content-Language"] = "en-US" });

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        Assert.True(result.Success);
        Assert.Equal(new[] { "en-US" }, languages);
    }

    [Fact]
    public async Task VerifyAsync_AuthorizationHeader_StillSent()
    {
        string? authorization = null;
        using var client = CreateClient(request =>
        {
            authorization = request.Headers.Authorization?.ToString();
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        });
        var contract = PostContract("""{"id":42}""", new Dictionary<string, string> { ["Authorization"] = "Bearer test-token" });

        var result = await new ContractTester("orders-web", "orders-api").VerifyAsync(contract, client);

        Assert.True(result.Success);
        Assert.Equal("Bearer test-token", authorization);
    }

    private static Contract PostContract(string body, IReadOnlyDictionary<string, string>? headers) =>
        new("orders-web", "orders-api", new[]
        {
            new ContractInteraction(
                "POST /orders creates the order",
                null,
                new ContractRequest("POST", "/orders", headers, body),
                new ContractResponse(200)),
        });

    private static Contract SingleInteractionContract(string? body = null) =>
        new("orders-web", "orders-api", new[]
        {
            new ContractInteraction(
                "GET /orders/42 returns the order",
                null,
                new ContractRequest("GET", "/orders/42"),
                new ContractResponse(200, Body: body)),
        });

    private static HttpResponseMessage JsonResponse(int statusCode, string body) =>
        new((System.Net.HttpStatusCode)statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    private static HttpClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new FakeProviderHandler(respond)) { BaseAddress = new Uri("http://orders-api.test") };

    /// <summary>Simulates a provider by answering each request with the supplied delegate.</summary>
    private sealed class FakeProviderHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public FakeProviderHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _respond = respond;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Yield();
            return _respond(request);
        }
    }

    /// <summary>Simulates a provider whose handler can await, so it can stall until the request token fires.</summary>
    private sealed class AsyncProviderHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;

        public AsyncProviderHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        {
            _respond = respond;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _respond(request, cancellationToken);
    }

    /// <summary>Response body that never finishes writing until its token is cancelled.</summary>
    private sealed class StallingContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
