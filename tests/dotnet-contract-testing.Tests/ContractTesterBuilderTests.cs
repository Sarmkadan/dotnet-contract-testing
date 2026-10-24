using ContractTesting;

namespace ContractTesting.Tests;

public class ContractTesterBuilderTests
{
    [Fact]
    public void Build_SingleInteraction_MapsEveryBuilderCallIntoTheInteraction()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        var contract = tester.Given("order 42 exists")
            .UponReceiving("GET /orders/42 returns the order")
            .WithRequest("GET", "/orders/42")
            .WillRespondWith(200, "{\"id\":42}")
            .Build();

        var interaction = Assert.Single(contract.Interactions);
        Assert.Equal("GET /orders/42 returns the order", interaction.Description);
        Assert.Equal("order 42 exists", interaction.ProviderState);
        Assert.Equal("GET", interaction.Request.Method);
        Assert.Equal("/orders/42", interaction.Request.Path);
        Assert.Equal(200, interaction.Response.StatusCode);
        Assert.Equal("{\"id\":42}", interaction.Response.Body);
    }

    [Fact]
    public void Build_ChainedInteractions_KeepsDeclarationOrder()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        tester.Given("order 42 exists")
            .UponReceiving("GET /orders/42 returns the order")
            .WithRequest("GET", "/orders/42")
            .WillRespondWith(200, "{\"id\":42}");

        tester.UponReceiving("GET /orders/7 returns not found")
            .WithRequest("GET", "/orders/7")
            .WillRespondWith(404);

        var contract = tester.Build();

        Assert.Equal(2, contract.Interactions.Count);
        Assert.Equal("GET /orders/42 returns the order", contract.Interactions[0].Description);
        Assert.Equal("GET /orders/7 returns not found", contract.Interactions[1].Description);
    }

    [Fact]
    public void Build_ReturnsConsumerAndProviderFromConstructor()
    {
        var tester = new ContractTester("orders-web", "orders-api");
        tester.UponReceiving("GET /health")
            .WithRequest("GET", "/health")
            .WillRespondWith(200);

        var contract = tester.Build();

        Assert.Equal("orders-web", contract.Consumer);
        Assert.Equal("orders-api", contract.Provider);
    }

    [Fact]
    public void WillRespondWith_BeforeWithRequest_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.Throws<InvalidOperationException>(() =>
            tester.UponReceiving("GET /orders/42").WillRespondWith(200));
    }

    [Fact]
    public void Build_WithoutInteractions_Throws()
    {
        var tester = new ContractTester("orders-web", "orders-api");

        Assert.Throws<InvalidOperationException>(() => tester.Build());
    }
}
