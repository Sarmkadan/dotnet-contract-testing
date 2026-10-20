using System.Net;
using System.Text;

namespace ContractTesting;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that answers requests according to a contract
/// and either throws or returns 404 for undeclared requests depending on <see cref="ContractTestingOptions.StrictStubs"/>.
/// </summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly IContract _contract;
    private readonly ContractTestingOptions _options;

    /// <summary>Creates a handler that stubs the given contract.</summary>
    public StubHttpMessageHandler(IContract contract, ContractTestingOptions options)
    {
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var method = request.Method.Method.ToUpperInvariant();
        var path = request.RequestUri?.AbsolutePath ?? "/";

        var interaction = _contract.Interactions.FirstOrDefault(i =>
            string.Equals(i.Request.Method, method, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(i.Request.Path, path, StringComparison.OrdinalIgnoreCase));

        if (interaction is null)
        {
            if (_options.StrictStubs)
            {
                throw new InvalidOperationException(
                    $"No contract interaction found for {method} {path}. " +
                    $"Contract '{_contract.Consumer}' -> '{_contract.Provider}' does not declare this request.");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        var response = new HttpResponseMessage((HttpStatusCode)interaction.Response.StatusCode);

        if (interaction.Response.Body is not null)
        {
            response.Content = new StringContent(interaction.Response.Body, Encoding.UTF8, "application/json");
        }

        if (interaction.Response.Headers is not null)
        {
            foreach (var (key, value) in interaction.Response.Headers)
            {
                response.Headers.TryAddWithoutValidation(key, value);
            }
        }

        return Task.FromResult(response);
    }
}
