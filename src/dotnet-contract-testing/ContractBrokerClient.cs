using System.Net.Http.Headers;
using System.Reflection;
using System.Text;

namespace ContractTesting;

/// <summary>
/// Publishes consumer contracts to a Pact-compatible contract broker over HTTP.
/// </summary>
public sealed class ContractBrokerClient
{
    private const string FallbackVersion = "0.0.0";
    private const int MaxErrorBodyBytes = 4096;

    private readonly HttpClient _httpClient;
    private readonly ContractTestingOptions _options;

    /// <summary>
    /// Creates a client that publishes contracts using <paramref name="httpClient"/>.
    /// The client is not disposed by this class.
    /// </summary>
    /// <param name="httpClient">HTTP client used for every broker request.</param>
    /// <param name="options">Options that supply the broker URL, bearer token and consumer version.</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public ContractBrokerClient(HttpClient httpClient, ContractTestingOptions options)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        _httpClient = httpClient;
        _options = options;
    }

    /// <summary>
    /// Uploads <paramref name="contract"/> to the broker as a Pact-v3 document, stored under the
    /// consumer version from <see cref="ContractTestingOptions.ConsumerVersion"/>. When that is not set,
    /// the informational version of the entry assembly is used, falling back to <c>0.0.0</c>.
    /// Any query string or fragment on <see cref="ContractTestingOptions.BrokerUrl"/> is ignored.
    /// </summary>
    /// <param name="contract">Contract to publish.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The URI the contract was published to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><see cref="ContractTestingOptions.BrokerUrl"/> is <see langword="null"/>.</exception>
    /// <exception cref="HttpRequestException">The broker responded with a non-success status code. The message includes
    /// the start of the broker's response body (at most 4 KB, then <c>...</c>); the bearer token is never included.</exception>
    public async Task<Uri> PublishAsync(IContract contract, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contract);

        if (_options.BrokerUrl is null)
        {
            throw new InvalidOperationException("Cannot publish contracts: ContractTestingOptions.BrokerUrl is not set.");
        }

        var baseUrl = new UriBuilder(_options.BrokerUrl) { Query = string.Empty, Fragment = string.Empty }.Uri;
        var version = _options.ConsumerVersion ?? GetEntryAssemblyVersion() ?? FallbackVersion;
        var uri = new Uri(
            $"{baseUrl.ToString().TrimEnd('/')}" +
            $"/pacts/provider/{Uri.EscapeDataString(contract.Provider)}" +
            $"/consumer/{Uri.EscapeDataString(contract.Consumer)}" +
            $"/version/{Uri.EscapeDataString(version)}");

        using var request = new HttpRequestMessage(HttpMethod.Put, uri)
        {
            Content = new StringContent(ContractSerializer.Serialize(contract), Encoding.UTF8, "application/json"),
        };

        if (!string.IsNullOrEmpty(_options.BrokerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.BrokerToken);
        }

        using var response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await ReadBodyPreviewAsync(response, ct).ConfigureAwait(false);
            body = RedactToken(body);
            throw new HttpRequestException(
                $"Broker rejected the contract {contract.Consumer} -> {contract.Provider} version {version}: " +
                $"{(int)response.StatusCode} {response.ReasonPhrase}.{(body.Length > 0 ? " " + body : string.Empty)}",
                null,
                response.StatusCode);
        }

        return uri;
    }

    private static async Task<string> ReadBodyPreviewAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content is null)
        {
            return string.Empty;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buffer = new byte[MaxErrorBodyBytes + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        var truncated = total > MaxErrorBodyBytes;
        var text = Encoding.UTF8.GetString(buffer, 0, Math.Min(total, MaxErrorBodyBytes)).Trim();
        return truncated ? text + "..." : text;
    }

    private string RedactToken(string text)
    {
        return string.IsNullOrEmpty(_options.BrokerToken)
            ? text
            : text.Replace(_options.BrokerToken, "[redacted]", StringComparison.Ordinal);
    }

    private static string? GetEntryAssemblyVersion()
    {
        return Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
    }
}
