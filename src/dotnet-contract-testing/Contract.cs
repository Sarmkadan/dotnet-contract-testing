namespace ContractTesting;

/// <summary>
/// Immutable snapshot of a consumer-driven contract produced by <see cref="ContractTester.Build"/>.
/// </summary>
/// <param name="Consumer">Name of the consumer service that owns this contract.</param>
/// <param name="Provider">Name of the provider service the contract is written against.</param>
/// <param name="Interactions">Interactions that make up the contract, in the order they were declared.</param>
public sealed record Contract(
    string Consumer,
    string Provider,
    IReadOnlyList<ContractInteraction> Interactions) : IContract;
