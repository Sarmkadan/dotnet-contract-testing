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

    /// <summary>Adds a header the consumer sends with the current request. Repeating a name replaces its value.</summary>
    /// <param name="name">Header name; matched case-insensitively.</param>
    /// <param name="value">Header value.</param>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="WithRequest"/> has not been called for the current interaction.</exception>
    IContractBuilder WithHeader(string name, string value);

    /// <summary>Specifies the response the consumer expects.</summary>
    IContractBuilder WillRespondWith(int statusCode, string? body = null);

    /// <summary>Adds a header the consumer expects in the next response. Headers are cleared by <see cref="WillRespondWith"/>.</summary>
    /// <param name="name">Header name; matched case-insensitively.</param>
    /// <param name="value">Expected header value.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or white-space.</exception>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="WithRequest"/> has not been called for the current interaction, or when it is called after <see cref="WillRespondWith"/>.</exception>
    IContractBuilder WithResponseHeader(string name, string value);

    /// <summary>Materializes the accumulated interactions into an immutable contract.</summary>
    IContract Build();
}
