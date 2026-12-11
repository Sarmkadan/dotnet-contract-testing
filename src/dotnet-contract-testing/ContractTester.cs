using System.Net.Http.Headers;
using System.Text;

namespace ContractTesting;

/// <summary>
/// Default entry point that wires together contract building, stub generation and provider verification.
/// </summary>
public sealed class ContractTester : IContractBuilder, IContractVerifier, IStubGenerator
{
    private readonly ContractTestingOptions _options;
    private readonly List<ContractInteraction> _interactions = new();

    private string? _providerState;
    private string? _description;
    private ContractRequest? _request;
    private readonly Dictionary<string, string> _pendingResponseHeaders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a tester for the given consumer/provider pair.</summary>
    /// <param name="consumer">Consumer service name.</param>
    /// <param name="provider">Provider service name.</param>
    /// <param name="options">Optional configuration; defaults are used when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="consumer"/> or <paramref name="provider"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="consumer"/> or <paramref name="provider"/> is empty or white space.</exception>
    /// <exception cref="InvalidOperationException">The effective options are invalid; see <see cref="ContractTestingOptions.Validate"/>.</exception>
    public ContractTester(string consumer, string provider, ContractTestingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(consumer);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumer);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        Consumer = consumer;
        Provider = provider;
        _options = options ?? new ContractTestingOptions();
        _options.Validate();
    }

    /// <summary>Consumer service name.</summary>
    public string Consumer { get; }

    /// <summary>Provider service name.</summary>
    public string Provider { get; }

    /// <summary>Effective options.</summary>
    public ContractTestingOptions Options => _options;

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="providerState"/> is null, empty or white space.</exception>
    public IContractBuilder Given(string providerState)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerState);

        _providerState = providerState;
        return this;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="description"/> is null, empty or white space.</exception>
    public IContractBuilder UponReceiving(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        _description = description;
        return this;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="method"/> or <paramref name="path"/> is null, empty or white space; <paramref name="method"/> is not an RFC 7230 token; <paramref name="path"/> does not start with <c>/</c>, starts with <c>//</c> or <c>/\</c> (which would be read as an authority), or contains <c>#</c>, white space or control characters.</exception>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="UponReceiving"/> has not been called for the current interaction.</exception>
    public IContractBuilder WithRequest(string method, string path, string? body = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!IsHttpToken(method))
        {
            throw new ArgumentException("Method must be an RFC 7230 token (letters, digits and !#$%&'*+-.^_`|~).", nameof(method));
        }

        if (!path.StartsWith('/'))
        {
            throw new ArgumentException("Path must start with '/'.", nameof(path));
        }

        if (path.StartsWith("//", StringComparison.Ordinal) || path.StartsWith("/\\", StringComparison.Ordinal))
        {
            throw new ArgumentException("Path must not start with '//' or '/\\' because it would be read as an authority.", nameof(path));
        }

        if (path.Any(c => c == '#' || char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            throw new ArgumentException("Path must not contain '#', white space or control characters.", nameof(path));
        }

        if (_description is null)
        {
            throw new InvalidOperationException("WithRequest must be called after UponReceiving to describe the interaction.");
        }

        _request = new ContractRequest(method.ToUpperInvariant(), path, Headers: null, Body: body);
        return this;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when <see cref="WithRequest"/> has not been called for the current interaction.</exception>
    public IContractBuilder WithHeader(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);

        if (_request is null)
        {
            throw new InvalidOperationException("WithHeader must be called after WithRequest to describe the request.");
        }

        // Copy rather than mutate: the previous record's dictionary may already be referenced elsewhere.
        var headers = _request.Headers is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(_request.Headers, StringComparer.OrdinalIgnoreCase);
        headers[name] = value;

        _request = _request with { Headers = headers };
        return this;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="statusCode"/> is outside 100-599.</exception>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="WithRequest"/> has not been called for the current interaction.</exception>
    public IContractBuilder WillRespondWith(int statusCode, string? body = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(statusCode, 100);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(statusCode, 599);

        if (_description is null || _request is null)
        {
            throw new InvalidOperationException("WillRespondWith must be called after WithRequest to describe the request.");
        }

        // Empty stays null so the contract JSON carries no empty "headers" object.
        var headers = _pendingResponseHeaders.Count == 0
            ? null
            : new Dictionary<string, string>(_pendingResponseHeaders, StringComparer.OrdinalIgnoreCase);
        var response = new ContractResponse(statusCode, Headers: headers, Body: body);
        _interactions.Add(new ContractInteraction(_description, _providerState, _request, response));

        _pendingResponseHeaders.Clear();
        _description = null;
        _providerState = null;
        _request = null;
        return this;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or white-space.</exception>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="WithRequest"/> has not been called for the current interaction, or when it is called after <see cref="WillRespondWith"/>.</exception>
    public IContractBuilder WithResponseHeader(string name, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value);

        if (_request is null)
        {
            throw new InvalidOperationException("WithResponseHeader must be called after WithRequest and before WillRespondWith.");
        }

        _pendingResponseHeaders[name] = value;
        return this;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when no interactions have been recorded, or when an interaction is half-finished (for example <see cref="UponReceiving"/> or <see cref="WithRequest"/> was called without a matching <see cref="WillRespondWith"/>).</exception>
    public IContract Build()
    {
        if (_description is not null || _providerState is not null || _request is not null || _pendingResponseHeaders.Count > 0)
        {
            throw new InvalidOperationException("The current interaction is incomplete: call WillRespondWith to finish it before building the contract.");
        }

        if (_interactions.Count == 0)
        {
            throw new InvalidOperationException("A contract needs at least one interaction before it can be built.");
        }

        // Snapshot the list so later builder calls do not mutate the returned contract.
        return new Contract(Consumer, Provider, _interactions.ToArray());
    }

    /// <inheritdoc />
    /// <remarks>
    /// Each interaction is sent with its own timeout of <see cref="ContractTestingOptions.VerificationTimeout"/>.
    /// Transport errors and timeouts are recorded as failures rather than aborting the run; caller cancellation still propagates.
    /// The status code is checked first; the body (see <see cref="JsonBodyMatcher"/>) and then each expected header are checked only when it matches.
    /// Header names are case-insensitive and are looked up in both the response and its content headers.
    /// Contract paths are resolved against the root of <see cref="HttpClient.BaseAddress"/>: a leading <c>/</c> replaces any path already in the base address,
    /// so a base address such as <c>http://host/api</c> does not keep <c>api</c> for a contract path <c>/orders</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> or <paramref name="client"/> is <see langword="null"/>. Thrown synchronously, not through the returned task.</exception>
    /// <exception cref="ArgumentException"><paramref name="client"/> has no <see cref="HttpClient.BaseAddress"/> or it is not absolute. Thrown synchronously, not through the returned task.</exception>
    public Task<VerificationResult> VerifyAsync(IContract contract, HttpClient client, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(client);

        if (client.BaseAddress is null || !client.BaseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("client.BaseAddress must be set to the provider's absolute base URL.", nameof(client));
        }

        return VerifyCoreAsync(contract, client, cancellationToken);
    }

    private async Task<VerificationResult> VerifyCoreAsync(IContract contract, HttpClient client, CancellationToken cancellationToken)
    {
        var failures = new List<VerificationFailure>();

        foreach (var interaction in contract.Interactions)
        {
            using var request = BuildRequest(interaction.Request);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_options.VerificationTimeout);

            try
            {
                using var response = await client.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);

                var expectedStatus = interaction.Response.StatusCode;
                var actualStatus = (int)response.StatusCode;
                if (actualStatus != expectedStatus)
                {
                    failures.Add(new VerificationFailure(interaction, $"expected status {expectedStatus} but got {actualStatus}"));
                    continue;
                }

                var actualBody = response.Content is null
                    ? null
                    : await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);

                if (!JsonBodyMatcher.Matches(interaction.Response.Body, actualBody, _options.AllowUnexpectedKeys, out var reason))
                {
                    failures.Add(new VerificationFailure(interaction, reason ?? "body does not match"));
                }

                failures.AddRange(CompareHeaders(interaction, response));
            }
            catch (HttpRequestException ex)
            {
                failures.Add(new VerificationFailure(interaction, ex.Message));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Timeout of the per-interaction linked source, not caller cancellation. Covers both the send and
                // the body read, and a plain OperationCanceledException thrown by a custom HttpContent.
                failures.Add(new VerificationFailure(interaction, FormattableString.Invariant($"timed out after {_options.VerificationTimeout.TotalSeconds:0.###}s")));
            }
            catch (InvalidOperationException ex)
            {
                failures.Add(new VerificationFailure(interaction, $"request failed: {ex.Message}"));
            }
        }

        return new VerificationResult(contract, failures);
    }

    /// <inheritdoc />
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> is <see langword="null"/>.</exception>
    public HttpMessageHandler CreateHandler(IContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);

        return new StubHttpMessageHandler(contract, Options.StrictStubs);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The class is named after <paramref name="contract"/>'s provider: non-alphanumeric characters are dropped, the words are PascalCased and <c>Stub</c> is appended.
    /// Each interaction becomes an <c>if</c> that matches the method and the absolute path; unmatched requests return 404.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="namespace"/> is null, empty, white space, or not a dotted chain of C# identifiers.</exception>
    public string GenerateSource(IContract contract, string @namespace)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentException.ThrowIfNullOrWhiteSpace(@namespace);

        if (!IsValidNamespace(@namespace))
        {
            throw new ArgumentException($"'{@namespace}' is not a valid namespace.", nameof(@namespace));
        }

        return StubSourceEmitter.Emit(contract, @namespace);
    }

    /// <summary>Serializes the contract to JSON and writes it to <see cref="ContractTestingOptions.ContractsDirectory"/>.</summary>
    /// <param name="contract">Contract to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The full path of the written file, named <c>{consumer}-{provider}.json</c>. Each name part is lower-cased and every character
    /// other than an ASCII letter, digit, <c>-</c>, <c>_</c> or <c>.</c> becomes <c>-</c>; runs of <c>-</c> are collapsed and leading or
    /// trailing <c>-</c> and <c>.</c> are trimmed. A part that ends up empty is written as <c>unnamed</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> is <see langword="null"/>. Thrown synchronously, not through the returned task.</exception>
    public Task<string> WriteAsync(IContract contract, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contract);

        return WriteCoreAsync(contract, cancellationToken);
    }

    private async Task<string> WriteCoreAsync(IContract contract, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_options.ContractsDirectory);

        var fileName = $"{ToFileNamePart(contract.Consumer)}-{ToFileNamePart(contract.Provider)}.json";
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_options.ContractsDirectory)) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(root, fileName));
        if (!path.StartsWith(root, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Contract file '{path}' would be written outside '{root}'.");
        }

        var json = ContractSerializer.Serialize(contract);
        await File.WriteAllTextAsync(path, json, cancellationToken).ConfigureAwait(false);
        return path;
    }

    private static IEnumerable<VerificationFailure> CompareHeaders(ContractInteraction interaction, HttpResponseMessage response)
    {
        if (interaction.Response.Headers is null)
        {
            yield break;
        }

        foreach (var (name, expected) in interaction.Response.Headers)
        {
            if (!TryGetHeaderValue(response, name, out var actual))
            {
                yield return new VerificationFailure(interaction, $"header '{name}' expected '{expected}' but got missing");
            }
            else if (!HeaderValueMatches(name, expected, actual))
            {
                yield return new VerificationFailure(interaction, $"header '{name}' expected '{expected}' but got '{actual}'");
            }
        }
    }

    private static bool HeaderValueMatches(string name, string expected, string? actual)
    {
        if (string.Equals(expected, actual, StringComparison.Ordinal))
        {
            return true;
        }

        if (!string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase)
            || !MediaTypeHeaderValue.TryParse(expected, out var expectedMedia)
            || !MediaTypeHeaderValue.TryParse(actual, out var actualMedia))
        {
            return false;
        }

        if (!string.Equals(expectedMedia.MediaType, actualMedia.MediaType, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Every parameter declared by the contract must be present on the provider; extra provider parameters are allowed.
        foreach (var expectedParameter in expectedMedia.Parameters)
        {
            var actualParameter = actualMedia.Parameters.FirstOrDefault(p =>
                string.Equals(p.Name, expectedParameter.Name, StringComparison.OrdinalIgnoreCase));
            if (actualParameter is null)
            {
                return false;
            }

            var comparison = string.Equals(expectedParameter.Name, "charset", StringComparison.OrdinalIgnoreCase)
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!string.Equals(expectedParameter.Value, actualParameter.Value, comparison))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryGetHeaderValue(HttpResponseMessage response, string name, out string? value)
    {
        if (response.Headers.TryGetValues(name, out var values) ||
            (response.Content is not null && response.Content.Headers.TryGetValues(name, out values)))
        {
            value = string.Join(", ", values);
            return true;
        }

        value = null;
        return false;
    }

    private static bool IsHttpToken(string value)
    {
        foreach (var c in value)
        {
            var isTchar = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                || "!#$%&'*+-.^_`|~".Contains(c);
            if (!isTchar)
            {
                return false;
            }
        }

        return true;
    }

    private static HttpRequestMessage BuildRequest(ContractRequest contractRequest)
    {
        var request = new HttpRequestMessage(new HttpMethod(contractRequest.Method), new Uri(contractRequest.Path, UriKind.Relative));

        string? contentType = null;
        if (contractRequest.Headers is not null)
        {
            foreach (var (key, value) in contractRequest.Headers)
            {
                if (string.Equals(key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    contentType ??= value;
                }
            }
        }

        if (contractRequest.Body is not null)
        {
            request.Content = CreateContent(contractRequest.Body, contentType);
        }

        if (contractRequest.Headers is not null)
        {
            foreach (var (key, value) in contractRequest.Headers)
            {
                if (string.Equals(key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Content headers (Content-Language, Content-Encoding, ...) are rejected by request.Headers and must go to Content.Headers.
                if (!request.Headers.TryAddWithoutValidation(key, value) && request.Content is not null)
                {
                    request.Content.Headers.TryAddWithoutValidation(key, value);
                }
            }
        }

        return request;
    }

    private static StringContent CreateContent(string body, string? contentType)
    {
        var content = new StringContent(body, Encoding.UTF8, "application/json");
        if (contentType is null)
        {
            return content;
        }

        // The StringContent constructor appends charset=utf-8 to the media type; replace the default with the declared value as written.
        content.Headers.ContentType = null;
        if (System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var mediaType))
        {
            content.Headers.ContentType = mediaType;
        }
        else
        {
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }

        return content;
    }

    private static bool IsValidNamespace(string value) =>
        value.Split('.').All(segment =>
            segment.Length > 0 &&
            (char.IsLetter(segment[0]) || segment[0] == '_') &&
            segment.All(c => char.IsLetterOrDigit(c) || c == '_'));

    private static string ToFileNamePart(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var c in name.ToLowerInvariant())
        {
            var allowed = c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' or '.';
            var mapped = allowed ? c : '-';
            if (mapped == '-' && builder.Length > 0 && builder[^1] == '-')
            {
                continue;
            }

            builder.Append(mapped);
        }

        var part = builder.ToString().Trim('-', '.');
        return part.Length == 0 ? "unnamed" : part;
    }
}
