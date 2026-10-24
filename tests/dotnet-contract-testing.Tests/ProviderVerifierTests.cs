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
}
