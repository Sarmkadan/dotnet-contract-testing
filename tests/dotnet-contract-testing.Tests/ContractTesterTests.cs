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

    [Fact]
    public void Build_WithoutInteractions_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.Throws<InvalidOperationException>(() => tester.Build());
    }

    [Fact]
    public void Build_WithPendingRequest_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /orders/42").WithRequest("GET", "/orders/42");

        Assert.Throws<InvalidOperationException>(() => tester.Build());
    }

    [Fact]
    public void Build_ReturnsContractWithConsumerProviderAndInteractions()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.Given("order 42 exists")
            .UponReceiving("GET /orders/42 returns the order")
            .WithRequest("get", "/orders/42")
            .WillRespondWith(200, "{}");

        var contract = tester.Build();

        Assert.Equal("orders-web", contract.Consumer);
        Assert.Equal("orders-api", contract.Provider);
        var interaction = Assert.Single(contract.Interactions);
        Assert.Equal("GET /orders/42 returns the order", interaction.Description);
        Assert.Equal("order 42 exists", interaction.ProviderState);
        Assert.Equal("GET", interaction.Request.Method);
        Assert.Equal(200, interaction.Response.StatusCode);
    }

    [Fact]
    public void Build_SnapshotIsNotMutatedByLaterInteractions()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("first")
            .WithRequest("GET", "/a")
            .WillRespondWith(200);

        var contract = tester.Build();

        tester.UponReceiving("second")
            .WithRequest("GET", "/b")
            .WillRespondWith(404);

        Assert.Single(contract.Interactions);
        Assert.Equal(2, tester.Build().Interactions.Count);
    }

    private sealed class FakeContract : IContract
    {
        public string Consumer => "c";
        public string Provider => "p";
        public IReadOnlyList<ContractInteraction> Interactions => Array.Empty<ContractInteraction>();
    }
}
