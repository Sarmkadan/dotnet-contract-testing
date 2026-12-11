using System.Net;
using System.Text;
using ContractTesting;

namespace ContractTesting.Tests;

public class StubHttpMessageHandlerConcurrencyTests
{
    private const int OrderIdCount = 10;
    private const string CompactOrderBody = "{\"item\":\"pizza\",\"qty\":2}";
    private const string SpacedOrderBody = "{ \"item\" : \"pizza\",\n  \"qty\":   2 }";

    private static IContract BuildContract()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        for (var id = 1; id <= OrderIdCount; id++)
        {
            tester.UponReceiving($"GET /orders/{id} returns the order")
                .WithRequest("GET", $"/orders/{id}")
                .WillRespondWith(200, $"{{\"id\":{id}}}");
        }

        tester.UponReceiving("POST /orders creates an order")
            .WithRequest("POST", "/orders", CompactOrderBody)
            .WillRespondWith(201, "{\"id\":1}");

        return tester.Build();
    }

    [Fact]
    public async Task ParallelRequests_AllAnsweredAndRecorded()
    {
        using var handler = new StubHttpMessageHandler(BuildContract(), strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var requests = Enumerable.Range(0, 200)
            .Select(i => client.GetAsync($"/orders/{i % OrderIdCount + 1}"))
            .ToArray();
        var responses = await Task.WhenAll(requests);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        var recorded = handler.ReceivedRequests;
        Assert.Equal(200, recorded.Count);

        var countsByPath = recorded
            .GroupBy(request => request.RequestUri!.AbsolutePath)
            .ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(OrderIdCount, countsByPath.Count);
        Assert.All(countsByPath, pair => Assert.Equal(200 / OrderIdCount, pair.Value));
    }

    [Fact]
    public async Task ParallelPostsWithBodies_AllMatch()
    {
        using var handler = new StubHttpMessageHandler(BuildContract(), strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var requests = Enumerable.Range(0, 100)
            .Select(i => client.PostAsync(
                "/orders",
                new StringContent(i % 2 == 0 ? CompactOrderBody : SpacedOrderBody, Encoding.UTF8, "application/json")))
            .ToArray();
        var responses = await Task.WhenAll(requests);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Equal(100, handler.ReceivedRequests.Count);
        Assert.All(handler.ReceivedRequests, request => Assert.Equal(HttpMethod.Post, request.Method));
    }

    [Fact]
    public async Task ReceivedRequests_SnapshotDoesNotChangeAfterLaterRequests()
    {
        using var handler = new StubHttpMessageHandler(BuildContract(), strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        using var first = await client.GetAsync("/orders/1");
        var snapshot = handler.ReceivedRequests;
        Assert.Single(snapshot);

        using var second = await client.GetAsync("/orders/2");

        Assert.Single(snapshot);
        Assert.Equal("/orders/1", snapshot[0].RequestUri!.AbsolutePath);
        Assert.Equal(2, handler.ReceivedRequests.Count);
    }

    [Fact]
    public async Task ReceivedRequests_ReadDuringSends_DoesNotThrow()
    {
        using var handler = new StubHttpMessageHandler(BuildContract(), strict: true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var sends = Task.WhenAll(Enumerable.Range(0, 100)
            .Select(i => client.GetAsync($"/orders/{i % OrderIdCount + 1}")));

        // Stops once the sends complete (or fault), so a failing send cannot leave this loop spinning.
        var reader = Task.Run(() =>
        {
            var lastCount = 0;
            do
            {
                var count = handler.ReceivedRequests.Count;
                Assert.True(count >= lastCount, $"Recorded count went backwards from {lastCount} to {count}.");
                lastCount = count;
            }
            while (!sends.IsCompleted);

            return lastCount;
        });

        var responses = await sends;
        await reader;

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(100, handler.ReceivedRequests.Count);
    }

    [Fact]
    public async Task MixedMatchedAndUnmatched_NonStrict_RecordsAll()
    {
        using var handler = new StubHttpMessageHandler(BuildContract(), strict: false);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://orders-api") };

        var requests = Enumerable.Range(0, 100)
            .Select(i => client.GetAsync(i % 2 == 0
                ? $"/orders/{i % OrderIdCount + 1}"
                : $"/orders/{1000 + i}"))
            .ToArray();
        var responses = await Task.WhenAll(requests);

        Assert.Equal(50, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(50, responses.Count(response => response.StatusCode == HttpStatusCode.NotFound));
        Assert.Equal(100, handler.ReceivedRequests.Count);
    }
}
