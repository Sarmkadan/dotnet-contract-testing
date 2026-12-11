using Microsoft.Extensions.Options;

namespace ContractTesting;

/// <summary>
/// Reports <see cref="ContractTestingOptions.Validate"/> failures through the options pipeline, keeping the
/// per-property messages so that <see cref="OptionsValidationException"/> names the offending property.
/// </summary>
internal sealed class ContractTestingOptionsValidator : IValidateOptions<ContractTestingOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ContractTestingOptions options)
    {
        try
        {
            options.Validate();
            return ValidateOptionsResult.Success;
        }
        catch (InvalidOperationException ex)
        {
            return ValidateOptionsResult.Fail(ex.Message);
        }
    }
}
