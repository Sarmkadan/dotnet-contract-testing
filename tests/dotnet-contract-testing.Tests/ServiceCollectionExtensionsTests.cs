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
    public void VerifierAndStubGenerator_ResolveToSameInstanceAsContractTester()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api")
            .BuildServiceProvider();

        var tester = provider.GetRequiredService<ContractTester>();

        Assert.Same(tester, provider.GetRequiredService<IContractVerifier>());
        Assert.Same(tester, provider.GetRequiredService<IStubGenerator>());
    }

    [Fact]
    public void ContractBuilder_IsTransient()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api")
            .BuildServiceProvider();

        var first = provider.GetRequiredService<IContractBuilder>();
        var second = provider.GetRequiredService<IContractBuilder>();

        Assert.NotSame(first, second);
    }

    [Fact]
    public void ContractBuilder_DoesNotShareInteractions()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api")
            .BuildServiceProvider();

        var first = provider.GetRequiredService<IContractBuilder>();
        var second = provider.GetRequiredService<IContractBuilder>();

        first.UponReceiving("GET /orders/42 returns the order")
            .WithRequest("GET", "/orders/42")
            .WillRespondWith(200);
        first.Build();

        var ex = Assert.Throws<InvalidOperationException>(() => second.Build());
        Assert.Contains("at least one interaction", ex.Message);
    }

    [Fact]
    public void Verifier_IsStillSingleton()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api")
            .BuildServiceProvider();

        Assert.Same(provider.GetRequiredService<IContractVerifier>(), provider.GetRequiredService<IContractVerifier>());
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

    [Fact]
    public void InvalidOptions_ExceptionNamesProperty()
    {
        using var provider = new ServiceCollection()
            .AddContractTesting("orders-ui", "orders-api", o => o.VerificationTimeout = TimeSpan.Zero)
            .BuildServiceProvider();

        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<ContractTester>());

        Assert.Contains("VerificationTimeout", ex.Message);
    }
}
