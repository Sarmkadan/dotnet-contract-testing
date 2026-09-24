using ContractTesting;

namespace ContractTesting.Tests;

public class ContractTesterTests
{
    [Fact]
    public void Constructor_SetsConsumerAndProvider()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.Equal("orders-web", tester.Consumer);
        Assert.Equal("orders-api", tester.Provider);
        Assert.Equal("./contracts", tester.Options.ContractsDirectory);
    }

    [Fact]
    public void Constructor_NullConsumer_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new ContractTester(null!, "orders-api"));
    }

    [Fact]
    public void VerificationResult_NoFailures_IsSuccess()
    {
        var contract = new FakeContract();
        var result = new VerificationResult(contract, Array.Empty<VerificationFailure>());

        Assert.True(result.Success);
    }

    private sealed class FakeContract : IContract
    {
        public string Consumer => "c";
        public string Provider => "p";
        public IReadOnlyList<ContractInteraction> Interactions => Array.Empty<ContractInteraction>();
    }
}
