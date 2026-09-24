namespace ContractTesting;

/// <summary>
/// A consumer-driven contract: the set of interactions a consumer expects from a provider.
/// </summary>
public interface IContract
{
    /// <summary>Name of the consumer service that owns this contract.</summary>
    string Consumer { get; }

    /// <summary>Name of the provider service the contract is written against.</summary>
    string Provider { get; }

    /// <summary>Interactions (request/response pairs) that make up the contract.</summary>
    IReadOnlyList<ContractInteraction> Interactions { get; }
}

/// <summary>
/// A single expected request/response exchange between consumer and provider.
/// </summary>
/// <param name="Description">Human-readable description, e.g. "GET /orders/42 returns the order".</param>
/// <param name="ProviderState">Optional provider state that must hold before the request is sent.</param>
/// <param name="Request">The request the consumer will issue.</param>
/// <param name="Response">The response the consumer requires.</param>
public sealed record ContractInteraction(
    string Description,
    string? ProviderState,
    ContractRequest Request,
    ContractResponse Response);

/// <summary>An HTTP request as described by a contract.</summary>
/// <param name="Method">HTTP method (GET, POST, ...).</param>
/// <param name="Path">Request path, e.g. "/orders/42".</param>
/// <param name="Headers">Required request headers.</param>
/// <param name="Body">Optional JSON body.</param>
public sealed record ContractRequest(
    string Method,
    string Path,
    IReadOnlyDictionary<string, string>? Headers = null,
    string? Body = null);

/// <summary>An HTTP response as required by a contract.</summary>
/// <param name="StatusCode">Expected HTTP status code.</param>
/// <param name="Headers">Expected response headers.</param>
/// <param name="Body">Expected JSON body (may contain matchers).</param>
public sealed record ContractResponse(
    int StatusCode,
    IReadOnlyDictionary<string, string>? Headers = null,
    string? Body = null);
