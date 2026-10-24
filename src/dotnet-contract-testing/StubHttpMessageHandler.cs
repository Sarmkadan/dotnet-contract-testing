using System.Net;
using System.Text;

namespace ContractTesting;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that answers requests according to a contract.
/// Requests the contract does not describe either throw (strict) or receive a 404 (non-strict).
/// </summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly IContract _contract;
    private readonly bool _strict;

    /// <summary>Creates a handler that stubs the given contract.</summary>
    /// <param name="contract">The contract whose interactions are served.</param>
    /// <param name="strict">When true, undeclared requests throw <see cref="InvalidOperationException"/>; otherwise they return 404.</param>
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> is <see langword="null"/>.</exception>
    public StubHttpMessageHandler(IContract contract, bool strict)
    {
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _strict = strict;
    }

    /// <summary>
    /// Finds the first interaction whose method (case-insensitive) and path match the request, and builds the stubbed response.
    /// The path is matched against both the path-and-query and the absolute path of the request URI.
    /// </summary>
    /// <param name="request">The outgoing request.</param>
    /// <param name="cancellationToken">Cancellation token (not observed; the stub answers synchronously).</param>
    /// <returns>The stubbed response, or a 404 when no interaction matches and the handler is not strict.</returns>
    /// <exception cref="InvalidOperationException">No interaction matches and the handler is strict.</exception>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var method = request.Method.Method;
        var pathAndQuery = request.RequestUri?.PathAndQuery ?? "/";
        var absolutePath = request.RequestUri?.AbsolutePath ?? "/";

        var interaction = _contract.Interactions.FirstOrDefault(i =>
            string.Equals(i.Request.Method, method, StringComparison.OrdinalIgnoreCase) &&
            (i.Request.Path == pathAndQuery || i.Request.Path == absolutePath));

        if (interaction is null)
        {
            if (_strict)
            {
                throw new InvalidOperationException(
                    $"No contract interaction found for {method} {pathAndQuery}. " +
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
