using System.Text;
using System.Text.Json.Nodes;
using ContractTesting;

namespace ContractTesting.Tests;

public class ContractSerializerRoundTripPropertyTests
{
    private const int SeedCount = 200;
    private const int MaxBodyDepth = 3;

    private static readonly string[] TextPool =
    [
        "a", "Z", " ", "\"", "\\", "\n", "\u0001", "é", "😀", "שלום", "/", "{}", "[]", "+&<>",
    ];

    private static readonly string[] Methods = ["GET", "POST", "PUT", "DELETE", "PATCH"];

    private static readonly IReadOnlyDictionary<string, string> NoHeaders = new Dictionary<string, string>();

    public static IEnumerable<object[]> Seeds() =>
        Enumerable.Range(1, SeedCount).Select(seed => new object[] { seed });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void RoundTrip_RandomContract_PreservesContent(int seed)
    {
        var contract = new RandomContractGenerator(new Random(seed)).NextContract();

        var copy = ContractSerializer.Deserialize(ContractSerializer.Serialize(contract));

        AssertSameContract(seed, contract, copy);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Serialize_RandomContract_IsDeterministic(int seed)
    {
        var contract = new RandomContractGenerator(new Random(seed)).NextContract();

        var first = ContractSerializer.Serialize(contract);
        var second = ContractSerializer.Serialize(contract);

        Check(seed, first == second, "two Serialize calls on the same contract produced different JSON");
    }

    private static void AssertSameContract(int seed, IContract expected, IContract actual)
    {
        Check(seed, expected.Consumer == actual.Consumer, "consumer differs");
        Check(seed, expected.Provider == actual.Provider, "provider differs");
        Check(seed, expected.Interactions.Count == actual.Interactions.Count, "interaction count differs");

        for (var i = 0; i < expected.Interactions.Count; i++)
        {
            AssertSameInteraction(seed, i, expected.Interactions[i], actual.Interactions[i]);
        }
    }

    private static void AssertSameInteraction(int seed, int index, ContractInteraction expected, ContractInteraction actual)
    {
        var label = $"interaction {index}";

        Check(seed, expected.Description == actual.Description, $"{label} description differs");
        Check(seed, expected.ProviderState == actual.ProviderState, $"{label} providerState differs");

        Check(seed, expected.Request.Method == actual.Request.Method, $"{label} request method differs");
        Check(seed, expected.Request.Path == actual.Request.Path, $"{label} request path differs");
        AssertSameHeaders(seed, $"{label} request", expected.Request.Headers, actual.Request.Headers);
        AssertSameBody(seed, $"{label} request", expected.Request.Body, actual.Request.Body);

        Check(seed, expected.Response.StatusCode == actual.Response.StatusCode, $"{label} response status differs");
        AssertSameHeaders(seed, $"{label} response", expected.Response.Headers, actual.Response.Headers);
        AssertSameBody(seed, $"{label} response", expected.Response.Body, actual.Response.Body);
    }

    private static void AssertSameHeaders(
        int seed,
        string label,
        IReadOnlyDictionary<string, string>? expected,
        IReadOnlyDictionary<string, string>? actual)
    {
        var left = expected ?? NoHeaders;
        var right = actual ?? NoHeaders;

        Check(seed, left.Count == right.Count, $"{label} header count differs");
        foreach (var (name, value) in left)
        {
            Check(seed, right.TryGetValue(name, out var actualValue) && actualValue == value, $"{label} header differs");
        }
    }

    private static void AssertSameBody(int seed, string label, string? expected, string? actual)
    {
        Check(seed, (expected is null) == (actual is null), $"{label} body presence differs");
        if (expected is null || actual is null)
        {
            return;
        }

        Check(
            seed,
            JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)),
            $"{label} body differs");
    }

    private static void Check(int seed, bool condition, string what) =>
        Assert.True(condition, $"seed {seed}: {what}");

    private sealed class RandomContractGenerator
    {
        private readonly Random _random;

        public RandomContractGenerator(Random random) => _random = random;

        public IContract NextContract()
        {
            var interactions = new ContractInteraction[_random.Next(0, 26)];
            for (var i = 0; i < interactions.Length; i++)
            {
                interactions[i] = NextInteraction();
            }

            return new RandomContract(NextText(), NextText(), interactions);
        }

        private ContractInteraction NextInteraction() => new(
            NextText(),
            _random.Next(3) == 0 ? null : NextText(),
            NextRequest(),
            NextResponse());

        private ContractRequest NextRequest() => new(
            Methods[_random.Next(Methods.Length)],
            NextPath(),
            NextHeaders(),
            NextBody());

        private ContractResponse NextResponse() => new(
            _random.Next(100, 600),
            NextHeaders(),
            NextBody());

        private string NextPath() => "/" + string.Join("/", Enumerable.Range(0, _random.Next(1, 4)).Select(_ => NextText()));

        // Header names are unique ignoring case, so the generated dictionary matches what the serializer reads back.
        private IReadOnlyDictionary<string, string>? NextHeaders()
        {
            if (_random.Next(2) == 0)
            {
                return null;
            }

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var count = _random.Next(1, 4);
            while (headers.Count < count)
            {
                headers.TryAdd("X-" + NextText(), NextText());
            }

            return headers;
        }

        private string? NextBody() => _random.Next(3) == 0 ? null : NextObject(1).ToJsonString();

        private JsonObject NextObject(int depth)
        {
            var obj = new JsonObject();
            var count = _random.Next(0, 5);
            for (var i = 0; i < count; i++)
            {
                // The index suffix keeps property names unique within one object.
                obj.Add(NextText() + i, NextValue(depth));
            }

            return obj;
        }

        private JsonArray NextArray(int depth)
        {
            var array = new JsonArray();
            var count = _random.Next(0, 5);
            for (var i = 0; i < count; i++)
            {
                array.Add(NextValue(depth));
            }

            return array;
        }

        private JsonNode NextValue(int depth)
        {
            var kind = _random.Next(depth < MaxBodyDepth ? 4 : 2);
            return kind switch
            {
                0 => JsonValue.Create(_random.Next(-1000, 1000))!,
                1 => JsonValue.Create(NextText())!,
                2 => NextObject(depth + 1),
                _ => NextArray(depth + 1),
            };
        }

        // Mostly short strings from the pool; occasionally long ones to exercise large values.
        private string NextText()
        {
            var pieces = _random.Next(10) == 0 ? _random.Next(20, 60) : _random.Next(1, 4);
            var builder = new StringBuilder();
            for (var i = 0; i < pieces; i++)
            {
                builder.Append(TextPool[_random.Next(TextPool.Length)]);
            }

            return builder.ToString();
        }
    }

    private sealed record RandomContract(
        string Consumer,
        string Provider,
        IReadOnlyList<ContractInteraction> Interactions) : IContract;
}
