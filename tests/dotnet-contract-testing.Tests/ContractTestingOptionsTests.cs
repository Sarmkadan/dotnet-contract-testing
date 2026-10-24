using ContractTesting;

namespace ContractTesting.Tests;

public class ContractTestingOptionsTests
{
    [Fact]
    public void Defaults_ContractsDirectory_IsDotSlashContracts()
    {
        var options = new ContractTestingOptions();

        Assert.Equal("./contracts", options.ContractsDirectory);
    }

    [Fact]
    public void Defaults_BrokerUrl_IsNull()
    {
        var options = new ContractTestingOptions();

        Assert.Null(options.BrokerUrl);
    }

    [Fact]
    public void Defaults_BrokerToken_IsNull()
    {
        var options = new ContractTestingOptions();

        Assert.Null(options.BrokerToken);
    }

    [Fact]
    public void Defaults_ConsumerVersion_IsNull()
    {
        var options = new ContractTestingOptions();

        Assert.Null(options.ConsumerVersion);
    }

    [Fact]
    public void Defaults_VerificationTimeout_Is30Seconds()
    {
        var options = new ContractTestingOptions();

        Assert.Equal(TimeSpan.FromSeconds(30), options.VerificationTimeout);
    }

    [Fact]
    public void Defaults_AllowUnexpectedKeys_IsTrue()
    {
        var options = new ContractTestingOptions();

        Assert.True(options.AllowUnexpectedKeys);
    }

    [Fact]
    public void Defaults_StrictStubs_IsTrue()
    {
        var options = new ContractTestingOptions();

        Assert.True(options.StrictStubs);
    }

    [Fact]
    public void ContractTester_Options_ReturnsSameInstancePassedToConstructor()
    {
        var options = new ContractTestingOptions { ContractsDirectory = "./custom" };

        var tester = new ContractTester("orders-web", "orders-api", options);

        Assert.Same(options, tester.Options);
    }

    [Fact]
    public void ContractTester_NullOptions_YieldsNonNullDefaultInstance()
    {
        var tester = new ContractTester("orders-web", "orders-api", null);

        Assert.NotNull(tester.Options);
        Assert.Equal("./contracts", tester.Options.ContractsDirectory);
        Assert.Null(tester.Options.BrokerUrl);
        Assert.Null(tester.Options.BrokerToken);
        Assert.Null(tester.Options.ConsumerVersion);
        Assert.Equal(TimeSpan.FromSeconds(30), tester.Options.VerificationTimeout);
        Assert.True(tester.Options.AllowUnexpectedKeys);
        Assert.True(tester.Options.StrictStubs);
    }

    [Fact]
    public void ContractTester_NullOptions_DefaultsAreNotSharedAcrossTesters()
    {
        var first = new ContractTester("orders-web", "orders-api");
        var second = new ContractTester("orders-web", "orders-api");

        Assert.NotSame(first.Options, second.Options);
    }
}
