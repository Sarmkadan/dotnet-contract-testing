namespace ContractTesting;

/// <summary>
/// Fluent builder used on the consumer side to describe expected interactions.
/// </summary>
public interface IContractBuilder
{
    /// <summary>Starts a new interaction with the given description.</summary>
    IContractBuilder Given(string providerState);

    /// <summary>Describes the request the consumer will send.</summary>
    IContractBuilder UponReceiving(string description);

    /// <summary>Specifies the HTTP method and path of the request.</summary>
    IContractBuilder WithRequest(string method, string path, string? body = null);

    /// <summary>Specifies the response the consumer expects.</summary>
    IContractBuilder WillRespondWith(int statusCode, string? body = null);

    /// <summary>Materializes the accumulated interactions into an immutable contract.</summary>
    IContract Build();
}
