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
    /// Registers <see cref="ContractTestingOptions"/> and a singleton <see cref="ContractTester"/> that is also
    /// exposed as <see cref="IContractBuilder"/>, <see cref="IContractVerifier"/> and <see cref="IStubGenerator"/>.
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
            .Configure(configure ?? (_ => { }))
            .Validate(o =>
            {
                try
                {
                    o.Validate();
                    return true;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }, "ContractTestingOptions are invalid");

        services.TryAddSingleton(sp =>
            new ContractTester(consumer, provider, sp.GetRequiredService<IOptions<ContractTestingOptions>>().Value));
        services.TryAddSingleton<IContractBuilder>(sp => sp.GetRequiredService<ContractTester>());
        services.TryAddSingleton<IContractVerifier>(sp => sp.GetRequiredService<ContractTester>());
        services.TryAddSingleton<IStubGenerator>(sp => sp.GetRequiredService<ContractTester>());

        return services;
    }
}
