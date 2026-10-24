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

    /// <summary>Creates a tester for the given consumer/provider pair.</summary>
    /// <param name="consumer">Consumer service name.</param>
    /// <param name="provider">Provider service name.</param>
    /// <param name="options">Optional configuration; defaults are used when null.</param>
    public ContractTester(string consumer, string provider, ContractTestingOptions? options = null)
    {
        Consumer = consumer ?? throw new ArgumentNullException(nameof(consumer));
        Provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _options = options ?? new ContractTestingOptions();
    }

    /// <summary>Consumer service name.</summary>
    public string Consumer { get; }

    /// <summary>Provider service name.</summary>
    public string Provider { get; }

    /// <summary>Effective options.</summary>
    public ContractTestingOptions Options => _options;

    /// <inheritdoc />
    public IContractBuilder Given(string providerState)
    {
        _providerState = providerState ?? throw new ArgumentNullException(nameof(providerState));
        return this;
    }

    /// <inheritdoc />
    public IContractBuilder UponReceiving(string description)
    {
        _description = description ?? throw new ArgumentNullException(nameof(description));
        return this;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when <see cref="UponReceiving"/> has not been called for the current interaction.</exception>
    public IContractBuilder WithRequest(string method, string path, string? body = null)
    {
        if (method is null)
        {
            throw new ArgumentNullException(nameof(method));
        }

        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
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
    public IContractBuilder WillRespondWith(int statusCode, string? body = null)
    {
        if (_description is null || _request is null)
        {
            throw new InvalidOperationException("WillRespondWith must be called after WithRequest to describe the request.");
        }

        var response = new ContractResponse(statusCode, Headers: null, Body: body);
        _interactions.Add(new ContractInteraction(_description, _providerState, _request, response));

        _description = null;
        _providerState = null;
        _request = null;
        return this;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when no interactions have been recorded, or when an interaction is half-finished (for example <see cref="UponReceiving"/> or <see cref="WithRequest"/> was called without a matching <see cref="WillRespondWith"/>).</exception>
    public IContract Build()
    {
        if (_description is not null || _providerState is not null || _request is not null)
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
    /// Only the status code is compared at this stage.
    /// </remarks>
    public async Task<VerificationResult> VerifyAsync(IContract contract, HttpClient client, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(client);

        var failures = new List<VerificationFailure>();

        foreach (var interaction in contract.Interactions)
        {
            using var request = BuildRequest(interaction.Request);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_options.VerificationTimeout);

            try
            {
                using var response = await client.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);

                var expected = interaction.Response.StatusCode;
                var actual = (int)response.StatusCode;
                if (actual != expected)
                {
                    failures.Add(new VerificationFailure(interaction, $"expected status {expected} but got {actual}"));
                }
            }
            catch (HttpRequestException ex)
            {
                failures.Add(new VerificationFailure(interaction, ex.Message));
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                // Timeout of the per-interaction linked source, not caller cancellation.
                failures.Add(new VerificationFailure(interaction, ex.Message));
            }
        }

        return new VerificationResult(contract, failures);
    }

    /// <inheritdoc />
    public HttpMessageHandler CreateHandler(IContract contract) => new StubHttpMessageHandler(contract, Options.StrictStubs);

    /// <inheritdoc />
    public string GenerateSource(IContract contract, string @namespace) => throw new NotImplementedException();

    /// <summary>Serializes the contract to JSON and writes it to <see cref="ContractTestingOptions.ContractsDirectory"/>.</summary>
    /// <param name="contract">Contract to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The full path of the written file, named <c>{consumer}-{provider}.json</c> in lower case with spaces replaced by <c>-</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> is <see langword="null"/>.</exception>
    public async Task<string> WriteAsync(IContract contract, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contract);

        Directory.CreateDirectory(_options.ContractsDirectory);

        var fileName = $"{ToFileNamePart(contract.Consumer)}-{ToFileNamePart(contract.Provider)}.json";
        var path = Path.GetFullPath(Path.Combine(_options.ContractsDirectory, fileName));

        var json = ContractSerializer.Serialize(contract);
        await File.WriteAllTextAsync(path, json, cancellationToken).ConfigureAwait(false);
        return path;
    }

    private static HttpRequestMessage BuildRequest(ContractRequest contractRequest)
    {
        var request = new HttpRequestMessage(new HttpMethod(contractRequest.Method), new Uri(contractRequest.Path, UriKind.Relative));

        if (contractRequest.Headers is not null)
        {
            foreach (var (key, value) in contractRequest.Headers)
            {
                request.Headers.TryAddWithoutValidation(key, value);
            }
        }

        if (contractRequest.Body is not null)
        {
            request.Content = new StringContent(contractRequest.Body, Encoding.UTF8, "application/json");
        }

        return request;
    }

    private static string ToFileNamePart(string name) => name.ToLowerInvariant().Replace(' ', '-');
}
