using System.Text.Json;
using ContractTesting;

namespace ContractTesting.Tests;

public class ContractTesterWriteAsyncTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task WriteAsync_ReturnsPathInsideContractsDirectory_AndFileExists()
    {
        var tester = CreateTester();

        var path = await tester.WriteAsync(CreateContract(interactionCount: 1));

        Assert.StartsWith(Path.GetFullPath(_directory) + Path.DirectorySeparatorChar, path, StringComparison.Ordinal);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task WriteAsync_NamesFileAfterConsumerAndProvider()
    {
        var tester = CreateTester();

        var path = await tester.WriteAsync(CreateContract(interactionCount: 1));

        Assert.Equal("orders-web-orders-api.json", Path.GetFileName(path));
    }

    [Fact]
    public async Task WriteAsync_CreatesDirectoryWhenMissing()
    {
        var nested = Path.Combine(_directory, "nested", "contracts");
        var tester = new ContractTester("orders-web", "orders-api", new ContractTestingOptions { ContractsDirectory = nested });
        Assert.False(Directory.Exists(nested));

        var path = await tester.WriteAsync(CreateContract(interactionCount: 1));

        Assert.True(Directory.Exists(nested));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task WriteAsync_WritesJsonWithConsumerName()
    {
        var tester = CreateTester();

        var path = await tester.WriteAsync(CreateContract(interactionCount: 1));

        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal("orders-web", document.RootElement.GetProperty("consumer").GetProperty("name").GetString());
    }

    [Fact]
    public async Task WriteAsync_CalledTwice_OverwritesFile()
    {
        var tester = CreateTester();

        var path = await tester.WriteAsync(CreateContract(interactionCount: 1));
        var firstLength = new FileInfo(path).Length;

        var secondPath = await tester.WriteAsync(CreateContract(interactionCount: 2));
        var secondLength = new FileInfo(secondPath).Length;

        Assert.Equal(path, secondPath);
        Assert.NotEqual(firstLength, secondLength);
    }

    [Fact]
    public async Task WriteAsync_PreCancelledToken_ThrowsOperationCanceledException()
    {
        var tester = CreateTester();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => tester.WriteAsync(CreateContract(interactionCount: 1), cts.Token));
    }

    [Fact]
    public async Task WriteAsync_ProviderWithParentSegments_StaysInsideDirectory()
    {
        var tester = CreateTester();

        var path = await tester.WriteAsync(CreateContract(interactionCount: 1, provider: "../../escape"));

        Assert.StartsWith(Path.GetFullPath(_directory) + Path.DirectorySeparatorChar, path, StringComparison.Ordinal);
        Assert.Equal("orders-web-escape.json", Path.GetFileName(path));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task WriteAsync_InvalidFileNameChars_AreReplaced()
    {
        var tester = CreateTester();

        var path = await tester.WriteAsync(CreateContract(interactionCount: 1, consumer: "Orders:Web*v2"));

        Assert.Equal("orders-web-v2-orders-api.json", Path.GetFileName(path));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task WriteAsync_NameOfOnlySymbols_UsesFallback()
    {
        var tester = CreateTester();

        var path = await tester.WriteAsync(CreateContract(interactionCount: 1, provider: "///"));

        Assert.Equal("orders-web-unnamed.json", Path.GetFileName(path));
        Assert.True(File.Exists(path));
    }

    private ContractTester CreateTester() =>
        new("orders-web", "orders-api", new ContractTestingOptions { ContractsDirectory = _directory });

    private static Contract CreateContract(int interactionCount, string consumer = "orders-web", string provider = "orders-api")
    {
        var interactions = Enumerable.Range(1, interactionCount)
            .Select(i => new ContractInteraction(
                $"GET /orders/{i} returns the order",
                null,
                new ContractRequest("GET", $"/orders/{i}"),
                new ContractResponse(200, null, $"{{\"id\":{i}}}")))
            .ToArray();

        return new Contract(consumer, provider, interactions);
    }
}
