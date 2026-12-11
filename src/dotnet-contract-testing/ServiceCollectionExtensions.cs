using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ContractTesting;

/// <summary>
/// Dependency injection registration for <see cref="ContractTester"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ContractTestingOptions"/> and the contract testing services.
    /// <list type="bullet">
    /// <item><see cref="IContractBuilder"/> is transient: every resolution creates a new <see cref="ContractTester"/>
    /// with its own interactions, so separate consumers or tests never share a contract being built.</item>
    /// <item><see cref="ContractTester"/>, <see cref="IContractVerifier"/> and <see cref="IStubGenerator"/> are singletons
    /// that resolve to one shared instance. Verification and stub generation keep no per-contract state.</item>
    /// </list>
    /// Invalid options fail with an <see cref="OptionsValidationException"/> whose message names each invalid property.
    /// </summary>
    /// <param name="services">Service collection to add the registrations to.</param>
    /// <param name="consumer">Consumer service name.</param>
    /// <param name="provider">Provider service name.</param>
    /// <param name="configure">Optional callback that adjusts the options. Validation runs when the options are first resolved.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/>, <paramref name="consumer"/> or <paramref name="provider"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddContractTesting(
        this IServiceCollection services,
        string consumer,
        string provider,
        Action<ContractTestingOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(consumer);
        ArgumentNullException.ThrowIfNull(provider);

        services.AddOptions<ContractTestingOptions>()
            .Configure(configure ?? (_ => { }));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<ContractTestingOptions>, ContractTestingOptionsValidator>());

        services.TryAddSingleton(sp =>
            new ContractTester(consumer, provider, sp.GetRequiredService<IOptions<ContractTestingOptions>>().Value));
        services.TryAddTransient<IContractBuilder>(sp =>
            new ContractTester(consumer, provider, sp.GetRequiredService<IOptions<ContractTestingOptions>>().Value));
        services.TryAddSingleton<IContractVerifier>(sp => sp.GetRequiredService<ContractTester>());
        services.TryAddSingleton<IStubGenerator>(sp => sp.GetRequiredService<ContractTester>());

        return services;
    }
}
