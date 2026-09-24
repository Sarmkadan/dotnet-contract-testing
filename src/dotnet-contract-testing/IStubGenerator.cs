namespace ContractTesting;

/// <summary>
/// Produces provider stubs (fake HTTP handlers) from a contract so the consumer can be tested
/// without a running provider. Intended to be backed by a Roslyn source generator that emits
/// strongly typed stubs at compile time.
/// </summary>
public interface IStubGenerator
{
    /// <summary>
    /// Creates an <see cref="HttpMessageHandler"/> that answers requests exactly as the contract prescribes
    /// and fails on any request the contract does not describe.
    /// </summary>
    /// <param name="contract">The contract to stub.</param>
    HttpMessageHandler CreateHandler(IContract contract);

    /// <summary>
    /// Emits C# source for a strongly typed stub class that can be included in the consumer's test project.
    /// </summary>
    /// <param name="contract">The contract to generate code for.</param>
    /// <param name="namespace">Namespace of the generated class.</param>
    string GenerateSource(IContract contract, string @namespace);
}
