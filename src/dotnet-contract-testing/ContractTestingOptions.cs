namespace ContractTesting;

/// <summary>
/// Configuration for contract publishing, verification and stub generation.
/// </summary>
public sealed class ContractTestingOptions
{
    /// <summary>Directory where consumer contracts are written as JSON. Default: "./contracts".</summary>
    public string ContractsDirectory { get; set; } = "./contracts";

    /// <summary>Optional URL of a contract broker (e.g. a Pact Broker). Null disables publishing.</summary>
    public Uri? BrokerUrl { get; set; }

    /// <summary>Optional bearer token used when talking to the broker.</summary>
    public string? BrokerToken { get; set; }

    /// <summary>Version tag attached to published contracts. Defaults to the informational assembly version.</summary>
    public string? ConsumerVersion { get; set; }

    /// <summary>Timeout applied to every request during provider verification.</summary>
    public TimeSpan VerificationTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>When true, unexpected extra JSON properties in provider responses are tolerated.</summary>
    public bool AllowUnexpectedKeys { get; set; } = true;

    /// <summary>When true, the stub handler throws on requests not described by the contract; otherwise returns 404.</summary>
    public bool StrictStubs { get; set; } = true;
}
