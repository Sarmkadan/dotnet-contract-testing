using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContractTesting;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that answers requests according to a contract.
/// Requests the contract does not describe either throw (strict) or receive a 404 (non-strict).
/// </summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly IContract _contract;
    private readonly bool _strict;
    private readonly object _receivedLock = new();
    private readonly List<HttpRequestMessage> _receivedRequests = new();

    /// <summary>Creates a handler that stubs the given contract.</summary>
    /// <param name="contract">The contract whose interactions are served.</param>
    /// <param name="strict">When true, undeclared requests throw <see cref="InvalidOperationException"/>; otherwise they return 404.</param>
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> is <see langword="null"/>.</exception>
    public StubHttpMessageHandler(IContract contract, bool strict)
    {
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _strict = strict;
    }

    /// <summary>
    /// Every request this handler has processed, in the order they were received.
    /// Includes requests that matched no interaction. The returned list is a snapshot and does not change afterwards.
    /// </summary>
    public IReadOnlyList<HttpRequestMessage> ReceivedRequests
    {
        get
        {
            lock (_receivedLock)
            {
                return _receivedRequests.ToArray();
            }
        }
    }

    /// <summary>
    /// Finds the first interaction whose method (case-insensitive), path and body match the request, and builds the stubbed response.
    /// The path is matched against both the path-and-query and the absolute path of the request URI, first as written and then
    /// percent-decoded on both sides, so a declared path such as "/files/my report.pdf" matches the encoded request.
    /// An interaction with a null <see cref="ContractRequest.Body"/> matches any body; otherwise the request body must equal the
    /// declared one, compared as JSON (<see cref="JsonNode.DeepEquals(JsonNode?, JsonNode?)"/>) when both parse,
    /// or as trimmed text otherwise.
    /// Each request is recorded in <see cref="ReceivedRequests"/> before matching.
    /// </summary>
    /// <param name="request">The outgoing request.</param>
    /// <param name="cancellationToken">Cancellation token (not observed; body buffering does not accept one).</param>
    /// <returns>The stubbed response, or a 404 when no interaction matches and the handler is not strict.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The request has no <see cref="HttpRequestMessage.RequestUri"/>, or no interaction matches and the handler is strict.</exception>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.RequestUri is null)
        {
            throw new InvalidOperationException("Request has no URI");
        }

        lock (_receivedLock)
        {
            _receivedRequests.Add(request);
        }

        var method = request.Method.Method;
        var pathAndQuery = request.RequestUri.PathAndQuery;
        var absolutePath = request.RequestUri.AbsolutePath;

        string? requestBody = null;
        ContractInteraction? interaction = null;

        foreach (var candidate in _contract.Interactions)
        {
            if (!string.Equals(candidate.Request.Method, method, StringComparison.OrdinalIgnoreCase) ||
                !PathMatches(candidate.Request.Path, pathAndQuery, absolutePath))
            {
                continue;
            }

            if (candidate.Request.Body is not null)
            {
                requestBody ??= await ReadBodyAsync(request);

                if (!BodiesMatch(candidate.Request.Body, requestBody))
                {
                    continue;
                }
            }

            interaction = candidate;
            break;
        }

        if (interaction is null)
        {
            if (_strict)
            {
                throw new InvalidOperationException(
                    $"No contract interaction found for {method} {pathAndQuery}. " +
                    $"Contract '{_contract.Consumer}' -> '{_contract.Provider}' does not declare this request.");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        var response = new HttpResponseMessage((HttpStatusCode)interaction.Response.StatusCode);

        if (interaction.Response.Body is not null)
        {
            response.Content = new StringContent(interaction.Response.Body, Encoding.UTF8, "application/json");
        }

        if (interaction.Response.Headers is not null)
        {
            foreach (var (key, value) in interaction.Response.Headers)
            {
                if (response.Headers.TryAddWithoutValidation(key, value))
                {
                    continue;
                }

                // Content headers (Content-Type, Content-Language, Last-Modified, ...) are rejected by response.Headers.
                // A declared value replaces any default (e.g. the application/json Content-Type of a text body).
                response.Content ??= new ByteArrayContent(Array.Empty<byte>());
                response.Content.Headers.Remove(key);
                response.Content.Headers.TryAddWithoutValidation(key, value);
            }
        }

        return response;
    }

    /// <summary>
    /// Matches a declared path against the request's path-and-query or absolute path. Exact comparison is tried first;
    /// otherwise both sides are percent-decoded and compared ordinally.
    /// </summary>
    private static bool PathMatches(string declaredPath, string pathAndQuery, string absolutePath)
    {
        if (declaredPath == pathAndQuery || declaredPath == absolutePath)
        {
            return true;
        }

        var declared = Uri.UnescapeDataString(declaredPath);
        return string.Equals(declared, Uri.UnescapeDataString(pathAndQuery), StringComparison.Ordinal) ||
               string.Equals(declared, Uri.UnescapeDataString(absolutePath), StringComparison.Ordinal);
    }

    /// <summary>
    /// Reads the request body without consuming it, so it can still be read from <see cref="ReceivedRequests"/> later.
    /// </summary>
    private static async Task<string> ReadBodyAsync(HttpRequestMessage request)
    {
        if (request.Content is null)
        {
            return string.Empty;
        }

        await request.Content.LoadIntoBufferAsync();
        return await request.Content.ReadAsStringAsync();
    }

    /// <summary>
    /// Compares a declared body with an actual one: as JSON when both parse, otherwise as trimmed strings.
    /// </summary>
    private static bool BodiesMatch(string expected, string actual)
    {
        var expectedJson = TryParseJson(expected);
        var actualJson = TryParseJson(actual);

        if (expectedJson is not null && actualJson is not null)
        {
            return JsonNode.DeepEquals(expectedJson, actualJson);
        }

        return string.Equals(expected.Trim(), actual.Trim(), StringComparison.Ordinal);
    }

    /// <summary>Parses text as JSON, returning null when it is not valid JSON.</summary>
    private static JsonNode? TryParseJson(string text)
    {
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
