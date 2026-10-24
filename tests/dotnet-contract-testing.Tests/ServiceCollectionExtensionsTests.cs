using ContractTesting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace dotnet_contract_testing.Tests;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void ResolvingContractTester_ReturnsConsumerAndProvider()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api")
            .BuildServiceProvider();

        var tester = provider.GetRequiredService<ContractTester>();

        Assert.Equal("orders-ui", tester.Consumer);
        Assert.Equal("orders-api", tester.Provider);
    }

    [Fact]
    public void AllThreeInterfaces_ResolveToSameInstanceAsContractTester()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api")
            .BuildServiceProvider();

        var tester = provider.GetRequiredService<ContractTester>();

        Assert.Same(tester, provider.GetRequiredService<IContractBuilder>());
        Assert.Same(tester, provider.GetRequiredService<IContractVerifier>());
        Assert.Same(tester, provider.GetRequiredService<IStubGenerator>());
    }

    [Fact]
    public void ContractTester_IsSingleton()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api")
            .BuildServiceProvider();

        Assert.Same(provider.GetRequiredService<ContractTester>(), provider.GetRequiredService<ContractTester>());
    }

    [Fact]
    public void ConfigureCallback_IsVisibleThroughOptions()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api", o => o.StrictStubs = false)
            .BuildServiceProvider();

        var tester = provider.GetRequiredService<ContractTester>();

        Assert.False(tester.Options.StrictStubs);
    }

    [Fact]
    public void InvalidOptions_FailValidationWhenResolved()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api", o => o.VerificationTimeout = TimeSpan.Zero)
            .BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<ContractTester>());
    }
}
