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

    /// <summary>
    /// Checks that the options are internally consistent. All problems are collected and reported together,
    /// one per line, so a single failure shows every misconfigured property.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when one or more options are invalid. The message names each offending property.</exception>
    public void Validate()
    {
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(ContractsDirectory))
        {
            problems.Add($"{nameof(ContractsDirectory)} must not be null or white space.");
        }

        if (VerificationTimeout <= TimeSpan.Zero)
        {
            problems.Add($"{nameof(VerificationTimeout)} must be greater than zero.");
        }

        if (BrokerUrl is not null &&
            (!BrokerUrl.IsAbsoluteUri ||
             (BrokerUrl.Scheme != Uri.UriSchemeHttp && BrokerUrl.Scheme != Uri.UriSchemeHttps)))
        {
            problems.Add($"{nameof(BrokerUrl)} must be an absolute http or https URI.");
        }

        if (!string.IsNullOrWhiteSpace(BrokerToken) && BrokerUrl is null)
        {
            problems.Add($"{nameof(BrokerToken)} requires {nameof(BrokerUrl)} to be set.");
        }

        if (ConsumerVersion is not null && string.IsNullOrWhiteSpace(ConsumerVersion))
        {
            problems.Add($"{nameof(ConsumerVersion)} must not be white space when set.");
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, problems));
        }
    }
}
