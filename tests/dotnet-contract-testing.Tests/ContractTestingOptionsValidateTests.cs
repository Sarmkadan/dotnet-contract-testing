using ContractTesting;

namespace ContractTesting.Tests;

public class ContractTestingOptionsValidateTests
{
    [Fact]
    public void Validate_Defaults_DoesNotThrow()
    {
        var options = new ContractTestingOptions();

        options.Validate();
    }

    [Fact]
    public void Validate_ValidBrokerAndVersion_DoesNotThrow()
    {
        var options = new ContractTestingOptions
        {
            BrokerUrl = new Uri("https://broker.example.com"),
            BrokerToken = "token",
            ConsumerVersion = "1.2.3",
        };

        options.Validate();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Validate_BlankContractsDirectory_ThrowsMentioningProperty(string? directory)
    {
        var options = new ContractTestingOptions { ContractsDirectory = directory! };

        var ex = Assert.Throws<InvalidOperationException>(() => options.Validate());

        Assert.Contains(nameof(ContractTestingOptions.ContractsDirectory), ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_NonPositiveVerificationTimeout_ThrowsMentioningProperty(int seconds)
    {
        var options = new ContractTestingOptions { VerificationTimeout = TimeSpan.FromSeconds(seconds) };

        var ex = Assert.Throws<InvalidOperationException>(() => options.Validate());

        Assert.Contains(nameof(ContractTestingOptions.VerificationTimeout), ex.Message);
    }

    [Theory]
    [InlineData("ftp://broker.example.com")]
    [InlineData("file:///var/broker")]
    [InlineData("/relative/path")]
    public void Validate_BrokerUrlNotHttpOrHttps_ThrowsMentioningProperty(string url)
    {
        var options = new ContractTestingOptions { BrokerUrl = new Uri(url, UriKind.RelativeOrAbsolute) };

        var ex = Assert.Throws<InvalidOperationException>(() => options.Validate());

        Assert.Contains(nameof(ContractTestingOptions.BrokerUrl), ex.Message);
    }

    [Fact]
    public void Validate_BrokerTokenWithoutBrokerUrl_ThrowsMentioningProperty()
    {
        var options = new ContractTestingOptions { BrokerToken = "token" };

        var ex = Assert.Throws<InvalidOperationException>(() => options.Validate());

        Assert.Contains(nameof(ContractTestingOptions.BrokerToken), ex.Message);
        Assert.Contains(nameof(ContractTestingOptions.BrokerUrl), ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhitespaceConsumerVersion_ThrowsMentioningProperty(string version)
    {
        var options = new ContractTestingOptions { ConsumerVersion = version };

        var ex = Assert.Throws<InvalidOperationException>(() => options.Validate());

        Assert.Contains(nameof(ContractTestingOptions.ConsumerVersion), ex.Message);
    }

    [Fact]
    public void Validate_MultipleProblems_ReportsAllOnSeparateLines()
    {
        var options = new ContractTestingOptions
        {
            ContractsDirectory = " ",
            VerificationTimeout = TimeSpan.Zero,
            ConsumerVersion = " ",
        };

        var ex = Assert.Throws<InvalidOperationException>(() => options.Validate());

        var lines = ex.Message.Split(Environment.NewLine);
        Assert.Equal(3, lines.Length);
        Assert.Contains(lines, line => line.Contains(nameof(ContractTestingOptions.ContractsDirectory)));
        Assert.Contains(lines, line => line.Contains(nameof(ContractTestingOptions.VerificationTimeout)));
        Assert.Contains(lines, line => line.Contains(nameof(ContractTestingOptions.ConsumerVersion)));
    }

    [Fact]
    public void ContractTester_InvalidOptions_ThrowsOnConstruction()
    {
        var options = new ContractTestingOptions { VerificationTimeout = TimeSpan.Zero };

        var ex = Assert.Throws<InvalidOperationException>(() => new ContractTester("orders-web", "orders-api", options));

        Assert.Contains(nameof(ContractTestingOptions.VerificationTimeout), ex.Message);
    }
}
