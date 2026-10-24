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
    public IContractBuilder WithRequest(string method, string path, string? body = null) => throw new NotImplementedException();

    /// <inheritdoc />
    public IContractBuilder WillRespondWith(int statusCode, string? body = null) => throw new NotImplementedException();

    /// <inheritdoc />
    public IContract Build() => throw new NotImplementedException();

    /// <inheritdoc />
    public Task<VerificationResult> VerifyAsync(IContract contract, HttpClient client, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <inheritdoc />
    public HttpMessageHandler CreateHandler(IContract contract) => new StubHttpMessageHandler(contract, _options);

    /// <inheritdoc />
    public string GenerateSource(IContract contract, string @namespace) => throw new NotImplementedException();

    /// <summary>Serializes the contract to JSON and writes it to <see cref="ContractTestingOptions.ContractsDirectory"/>.</summary>
    /// <param name="contract">Contract to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task<string> WriteAsync(IContract contract, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
