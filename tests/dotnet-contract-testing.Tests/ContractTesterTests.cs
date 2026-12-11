using ContractTesting;

namespace ContractTesting.Tests;

public class ContractTesterTests
{
    [Fact]
    public void Constructor_SetsConsumerAndProvider()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.Equal("orders-web", tester.Consumer);
        Assert.Equal("orders-api", tester.Provider);
        Assert.Equal("./contracts", tester.Options.ContractsDirectory);
    }

    [Fact]
    public void Constructor_NullConsumer_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new ContractTester(null!, "orders-api"));
    }

    [Fact]
    public void VerificationResult_NoFailures_IsSuccess()
    {
        var contract = new FakeContract();
        var result = new VerificationResult(contract, Array.Empty<VerificationFailure>());

        Assert.True(result.Success);
    }

    [Fact]
    public void Build_WithoutInteractions_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.Throws<InvalidOperationException>(() => tester.Build());
    }

    [Fact]
    public void Build_WithPendingRequest_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders/42").WithRequest("GET", "/orders/42");

        Assert.Throws<InvalidOperationException>(() => tester.Build());
    }

    [Fact]
    public void Build_ReturnsContractWithConsumerProviderAndInteractions()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.Given("order 42 exists")
            .UponReceiving("GET /orders/42 returns the order")
            .WithRequest("get", "/orders/42")
            .WillRespondWith(200, "{}");

        var contract = tester.Build();

        Assert.Equal("orders-web", contract.Consumer);
        Assert.Equal("orders-api", contract.Provider);
        var interaction = Assert.Single(contract.Interactions);
        Assert.Equal("GET /orders/42 returns the order", interaction.Description);
        Assert.Equal("order 42 exists", interaction.ProviderState);
        Assert.Equal("GET", interaction.Request.Method);
        Assert.Equal(200, interaction.Response.StatusCode);
    }

    [Fact]
    public void Build_SnapshotIsNotMutatedByLaterInteractions()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("first")
            .WithRequest("GET", "/a")
            .WillRespondWith(200);

        var contract = tester.Build();

        tester.UponReceiving("second")
            .WithRequest("GET", "/b")
            .WillRespondWith(404);

        Assert.Single(contract.Interactions);
        Assert.Equal(2, tester.Build().Interactions.Count);
    }

    [Fact]
    public void WithHeader_BeforeWithRequest_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders/42");

        Assert.Throws<InvalidOperationException>(() => tester.WithHeader("Accept", "application/json"));
    }

    [Fact]
    public void WithHeader_AddsRequestHeaders_ReplacingCaseInsensitiveDuplicates()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders/42")
            .WithRequest("GET", "/orders/42")
            .WithHeader("Accept", "text/plain")
            .WithHeader("accept", "application/json")
            .WithHeader("X-Trace", "abc")
            .WillRespondWith(200);

        var request = Assert.Single(tester.Build().Interactions).Request;

        Assert.NotNull(request.Headers);
        Assert.Equal(2, request.Headers.Count);
        Assert.Equal("application/json", request.Headers["ACCEPT"]);
        Assert.Equal("abc", request.Headers["x-trace"]);
    }

    [Fact]
    public void WithResponseHeader_IsAppliedToNextResponseOnly()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("first")
            .WithRequest("GET", "/a")
            .WithResponseHeader("X-Trace", "abc")
            .WillRespondWith(200);
        tester.UponReceiving("second")
            .WithRequest("GET", "/b")
            .WillRespondWith(204);

        var interactions = tester.Build().Interactions;

        var headers = interactions[0].Response.Headers;
        Assert.NotNull(headers);
        Assert.Equal("abc", headers["X-TRACE"]);
        Assert.Null(interactions[1].Response.Headers);
    }

    [Fact]
    public void WithResponseHeader_BeforeWithRequest_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders/42");

        Assert.Throws<InvalidOperationException>(() => tester.WithResponseHeader("ETag", "x"));
    }

    [Fact]
    public void WithResponseHeader_AfterWillRespondWith_ThenBuild_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders/42")
            .WithRequest("GET", "/orders/42")
            .WillRespondWith(200);

        Assert.Throws<InvalidOperationException>(() => tester.WithResponseHeader("ETag", "x"));

        var interactions = tester.Build().Interactions;
        Assert.Null(interactions[0].Response.Headers);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void WithResponseHeader_BlankName_Throws(string name)
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders/42")
            .WithRequest("GET", "/orders/42");

        Assert.Throws<ArgumentException>(() => tester.WithResponseHeader(name, "x"));
    }

    [Fact]
    public async Task VerifyAsync_MatchingBodyAndHeaders_Succeeds()
    {
        var expected = SingleInteractionContract(
            body: """{"id":42,"total":10}""",
            headers: new Dictionary<string, string> { ["X-Trace"] = "abc" });
        var provider = SingleInteractionContract(
            body: """{"id":42,"total":10,"currency":"EUR"}""",
            headers: new Dictionary<string, string> { ["x-trace"] = "abc" });

        var result = await VerifyAgainstProviderAsync(expected, provider);

        Assert.True(result.Success, string.Join("; ", result.Failures.Select(f => f.Reason)));
    }

    [Fact]
    public async Task VerifyAsync_BodyMismatch_AddsFailureWithJsonPath()
    {
        var expected = SingleInteractionContract(body: """{"id":42,"total":10}""");
        var provider = SingleInteractionContract(body: """{"id":42,"total":12}""");

        var result = await VerifyAgainstProviderAsync(expected, provider);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("$.total", failure.Reason);
    }

    [Fact]
    public async Task VerifyAsync_UnexpectedKeysRejected_WhenAllowUnexpectedKeysIsFalse()
    {
        var expected = SingleInteractionContract(body: """{"id":42}""");
        var provider = SingleInteractionContract(body: """{"id":42,"extra":true}""");

        var result = await VerifyAgainstProviderAsync(expected, provider, new ContractTestingOptions { AllowUnexpectedKeys = false });

        var failure = Assert.Single(result.Failures);
        Assert.Contains("$.extra", failure.Reason);
    }

    [Fact]
    public async Task VerifyAsync_MissingHeader_AddsFailure()
    {
        var expected = SingleInteractionContract(headers: new Dictionary<string, string> { ["X-Trace"] = "abc" });
        var provider = SingleInteractionContract();

        var result = await VerifyAgainstProviderAsync(expected, provider);

        var failure = Assert.Single(result.Failures);
        Assert.Equal("header 'X-Trace' expected 'abc' but got missing", failure.Reason);
    }

    [Fact]
    public async Task VerifyAsync_HeaderValueDiffers_AddsFailure()
    {
        var expected = SingleInteractionContract(headers: new Dictionary<string, string> { ["X-Trace"] = "abc" });
        var provider = SingleInteractionContract(headers: new Dictionary<string, string> { ["X-Trace"] = "xyz" });

        var result = await VerifyAgainstProviderAsync(expected, provider);

        var failure = Assert.Single(result.Failures);
        Assert.Equal("header 'X-Trace' expected 'abc' but got 'xyz'", failure.Reason);
    }

    [Fact]
    public async Task VerifyAsync_ContentTypeWithCharset_MatchesBareMediaType()
    {
        var expected = SingleInteractionContract(headers: new Dictionary<string, string> { ["Content-Type"] = "application/json" });

        var result = await VerifyAgainstContentTypeProviderAsync(expected, "application/json; charset=utf-8");

        Assert.True(result.Success, string.Join("; ", result.Failures.Select(f => f.Reason)));
    }

    [Fact]
    public async Task VerifyAsync_ContentTypeCaseDifference_Matches()
    {
        var expected = SingleInteractionContract(headers: new Dictionary<string, string> { ["Content-Type"] = "application/json" });

        var result = await VerifyAgainstContentTypeProviderAsync(expected, "Application/JSON");

        Assert.True(result.Success, string.Join("; ", result.Failures.Select(f => f.Reason)));
    }

    [Fact]
    public async Task VerifyAsync_ExpectedCharsetDiffers_Fails()
    {
        var expected = SingleInteractionContract(headers: new Dictionary<string, string> { ["Content-Type"] = "application/json; charset=utf-16" });

        var result = await VerifyAgainstContentTypeProviderAsync(expected, "application/json; charset=utf-8");

        var failure = Assert.Single(result.Failures);
        Assert.Equal("header 'Content-Type' expected 'application/json; charset=utf-16' but got 'application/json; charset=utf-8'", failure.Reason);
    }

    [Fact]
    public async Task VerifyAsync_DifferentMediaType_Fails()
    {
        var expected = SingleInteractionContract(headers: new Dictionary<string, string> { ["Content-Type"] = "application/json" });

        var result = await VerifyAgainstContentTypeProviderAsync(expected, "text/plain");

        var failure = Assert.Single(result.Failures);
        Assert.Equal("header 'Content-Type' expected 'application/json' but got 'text/plain'", failure.Reason);
    }

    [Fact]
    public async Task VerifyAsync_OtherHeaderStillOrdinal_Fails()
    {
        var expected = SingleInteractionContract(headers: new Dictionary<string, string> { ["ETag"] = "\"a\"" });
        var provider = SingleInteractionContract(headers: new Dictionary<string, string> { ["ETag"] = "\"A\"" });

        var result = await VerifyAgainstProviderAsync(expected, provider);

        var failure = Assert.Single(result.Failures);
        Assert.Equal("header 'ETag' expected '\"a\"' but got '\"A\"'", failure.Reason);
    }

    [Fact]
    public async Task VerifyAsync_StatusMismatch_SkipsBodyAndHeaderChecks()
    {
        var expected = SingleInteractionContract(body: """{"id":42}""", headers: new Dictionary<string, string> { ["X-Trace"] = "abc" });
        var provider = new Contract("p", "c", new[]
        {
            new ContractInteraction("d", null, new ContractRequest("GET", "/orders/42"), new ContractResponse(500)),
        });

        var result = await VerifyAgainstProviderAsync(expected, provider);

        var failure = Assert.Single(result.Failures);
        Assert.Equal("expected status 200 but got 500", failure.Reason);
    }

    private static async Task<VerificationResult> VerifyAgainstContentTypeProviderAsync(IContract expected, string providerContentType)
    {
        var tester = new ContractTester("orders-web", "orders-api");
        using var client = new HttpClient(new ContentTypeOnlyHandler(providerContentType))
        {
            BaseAddress = new Uri("http://orders-api.test"),
        };

        return await tester.VerifyAsync(expected, client);
    }

    private static Contract SingleInteractionContract(string? body = null, IReadOnlyDictionary<string, string>? headers = null) =>
        new("orders-web", "orders-api", new[]
        {
            new ContractInteraction(
                "GET /orders/42 returns the order",
                null,
                new ContractRequest("GET", "/orders/42"),
                new ContractResponse(200, headers, body)),
        });

    private static async Task<VerificationResult> VerifyAgainstProviderAsync(IContract expected, IContract provider, ContractTestingOptions? options = null)
    {
        var tester = new ContractTester("orders-web", "orders-api", options);
        using var client = new HttpClient(new StubHttpMessageHandler(provider, strict: false))
        {
            BaseAddress = new Uri("http://orders-api.test"),
        };

        return await tester.VerifyAsync(expected, client);
    }

    // StubHttpMessageHandler puts response headers into HttpResponseHeaders, which drops Content-Type.
    // Real providers report Content-Type on HttpContent.Headers, so this handler mirrors that.
    private sealed class ContentTypeOnlyHandler(string contentType) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Array.Empty<byte>()),
            };
            response.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);

            return Task.FromResult(response);
        }
    }

    private sealed class FakeContract : IContract
    {
        public string Consumer => "c";
        public string Provider => "p";
        public IReadOnlyList<ContractInteraction> Interactions => Array.Empty<ContractInteraction>();
    }
}
