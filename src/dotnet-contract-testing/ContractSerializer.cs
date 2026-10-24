using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ContractTesting;

/// <summary>
/// Serializes contracts to a Pact-v3 compatible JSON document.
/// </summary>
public static class ContractSerializer
{
    private const string PactSpecificationVersion = "3.0.0";

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        // Keep characters such as '+' and '&' readable instead of escaping them as \u sequences.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Serializes <paramref name="contract"/> to an indented Pact-v3 JSON document.
    /// Request and response bodies that are valid JSON are embedded as raw JSON;
    /// any other body is emitted as a JSON string.
    /// </summary>
    /// <param name="contract">The contract to serialize.</param>
    /// <returns>The contract as a Pact-v3 JSON string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="contract"/> is <see langword="null"/>.</exception>
    public static string Serialize(IContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();

            writer.WriteStartObject("consumer");
            writer.WriteString("name", contract.Consumer);
            writer.WriteEndObject();

            writer.WriteStartObject("provider");
            writer.WriteString("name", contract.Provider);
            writer.WriteEndObject();

            writer.WriteStartArray("interactions");
            foreach (var interaction in contract.Interactions)
            {
                WriteInteraction(writer, interaction);
            }

            writer.WriteEndArray();

            writer.WriteStartObject("metadata");
            writer.WriteStartObject("pactSpecification");
            writer.WriteString("version", PactSpecificationVersion);
            writer.WriteEndObject();
            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void WriteInteraction(Utf8JsonWriter writer, ContractInteraction interaction)
    {
        writer.WriteStartObject();
        writer.WriteString("description", interaction.Description);

        if (interaction.ProviderState is null)
        {
            writer.WriteNull("providerState");
        }
        else
        {
            writer.WriteString("providerState", interaction.ProviderState);
        }

        writer.WriteStartObject("request");
        writer.WriteString("method", interaction.Request.Method);
        writer.WriteString("path", interaction.Request.Path);
        WriteHeaders(writer, interaction.Request.Headers);
        WriteBody(writer, interaction.Request.Body);
        writer.WriteEndObject();

        writer.WriteStartObject("response");
        writer.WriteNumber("status", interaction.Response.StatusCode);
        WriteHeaders(writer, interaction.Response.Headers);
        WriteBody(writer, interaction.Response.Body);
        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    private static void WriteHeaders(Utf8JsonWriter writer, IReadOnlyDictionary<string, string>? headers)
    {
        writer.WriteStartObject("headers");
        if (headers is not null)
        {
            foreach (var (name, value) in headers)
            {
                writer.WriteString(name, value);
            }
        }

        writer.WriteEndObject();
    }

    private static void WriteBody(Utf8JsonWriter writer, string? body)
    {
        if (body is null)
        {
            writer.WriteNull("body");
            return;
        }

        using var document = TryParseJson(body);
        if (document is null)
        {
            writer.WriteString("body", body);
            return;
        }

        writer.WritePropertyName("body");
        document.RootElement.WriteTo(writer);
    }

    private static JsonDocument? TryParseJson(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
