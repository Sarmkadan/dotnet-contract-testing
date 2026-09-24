namespace ContractTesting;

/// <summary>
/// Verifies a real provider implementation against one or more consumer contracts.
/// </summary>
public interface IContractVerifier
{
    /// <summary>
    /// Replays every interaction of <paramref name="contract"/> against the provider
    /// reachable through <paramref name="client"/> and collects mismatches.
    /// </summary>
    /// <param name="contract">The consumer contract to verify.</param>
    /// <param name="client">An <see cref="HttpClient"/> pointed at the running provider.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<VerificationResult> VerifyAsync(IContract contract, HttpClient client, CancellationToken cancellationToken = default);
}

/// <summary>Outcome of a provider verification run.</summary>
/// <param name="Contract">The contract that was verified.</param>
/// <param name="Failures">Mismatches found; empty when the provider honours the contract.</param>
public sealed record VerificationResult(IContract Contract, IReadOnlyList<VerificationFailure> Failures)
{
    /// <summary>True when no interaction failed.</summary>
    public bool Success => Failures.Count == 0;
}

/// <summary>Describes a single interaction the provider did not satisfy.</summary>
/// <param name="Interaction">The failing interaction.</param>
/// <param name="Reason">Human-readable explanation of the mismatch.</param>
public sealed record VerificationFailure(ContractInteraction Interaction, string Reason);
