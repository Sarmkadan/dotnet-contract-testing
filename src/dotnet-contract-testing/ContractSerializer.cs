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
    /// Request and response bodies that are JSON objects or arrays are embedded as raw JSON;
    /// any other body, including scalars, JSON string literals and plain text, is emitted as a JSON string.
    /// Null or empty headers are omitted from the output.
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

    /// <summary>
    /// Parses a Pact-v3 JSON document into a <see cref="Contract"/>.
    /// Request and response bodies that are JSON objects or arrays are kept as their raw JSON text;
    /// string bodies are returned unchanged and a missing or null body becomes <see langword="null"/>.
    /// A missing, null or empty headers object becomes <see langword="null"/>; header names are matched case-insensitively.
    /// </summary>
    /// <param name="json">The Pact-v3 JSON document.</param>
    /// <returns>The contract described by the document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The document is not valid JSON, a required field is missing or has the wrong type, or two header names differ only in case.</exception>
    public static IContract Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = ParseDocument(json);
        var root = RequireObject(document.RootElement, "$");

        var consumer = RequireString(RequireObject(RequireProperty(root, "consumer", "$"), "$.consumer"), "name", "$.consumer");
        var provider = RequireString(RequireObject(RequireProperty(root, "provider", "$"), "$.provider"), "name", "$.provider");

        var interactionsElement = RequireProperty(root, "interactions", "$");
        if (interactionsElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException($"Pact JSON property '$.interactions' must be an array but was {interactionsElement.ValueKind}.");
        }

        var interactions = new List<ContractInteraction>();
        var index = 0;
        foreach (var element in interactionsElement.EnumerateArray())
        {
            interactions.Add(ReadInteraction(element, $"$.interactions[{index}]"));
            index++;
        }

        return new Contract(consumer, provider, interactions.ToArray());
    }

    private static ContractInteraction ReadInteraction(JsonElement element, string path)
    {
        RequireObject(element, path);

        var description = RequireString(element, "description", path);
        var providerState = ReadOptionalString(element, "providerState", path);

        var requestElement = RequireObject(RequireProperty(element, "request", path), $"{path}.request");
        var request = new ContractRequest(
            Method: RequireString(requestElement, "method", $"{path}.request"),
            Path: RequireString(requestElement, "path", $"{path}.request"),
            Headers: ReadHeaders(requestElement, $"{path}.request"),
            Body: ReadBody(requestElement));

        var responseElement = RequireObject(RequireProperty(element, "response", path), $"{path}.response");
        var response = new ContractResponse(
            StatusCode: RequireInt(responseElement, "status", $"{path}.response"),
            Headers: ReadHeaders(responseElement, $"{path}.response"),
            Body: ReadBody(responseElement));

        return new ContractInteraction(description, providerState, request, response);
    }

    private static JsonDocument ParseDocument(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new JsonException($"Pact JSON is not valid JSON: {ex.Message}", ex);
        }
    }

    private static JsonElement RequireObject(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException($"Pact JSON property '{path}' must be an object but was {element.ValueKind}.");
        }

        return element;
    }

    private static JsonElement RequireProperty(JsonElement parent, string name, string path)
    {
        if (!parent.TryGetProperty(name, out var value))
        {
            throw new JsonException($"Pact JSON is missing required property '{path}.{name}'.");
        }

        return value;
    }

    private static string RequireString(JsonElement parent, string name, string path)
    {
        var value = RequireProperty(parent, name, path);
        if (value.ValueKind != JsonValueKind.String)
        {
            throw new JsonException($"Pact JSON property '{path}.{name}' must be a string but was {value.ValueKind}.");
        }

        return value.GetString()!;
    }

    private static int RequireInt(JsonElement parent, string name, string path)
    {
        var value = RequireProperty(parent, name, path);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number))
        {
            throw new JsonException($"Pact JSON property '{path}.{name}' must be a 32-bit integer.");
        }

        return number;
    }

    private static string? ReadOptionalString(JsonElement parent, string name, string path)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new JsonException($"Pact JSON property '{path}.{name}' must be a string or null but was {value.ValueKind}.");
        }

        return value.GetString();
    }

    private static IReadOnlyDictionary<string, string>? ReadHeaders(JsonElement parent, string path)
    {
        if (!parent.TryGetProperty("headers", out var headers) || headers.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        RequireObject(headers, $"{path}.headers");

        // An empty object is treated like a missing one so that Serialize(null headers) round-trips to null.
        if (!headers.EnumerateObject().Any())
        {
            return null;
        }

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in headers.EnumerateObject())
        {
            if (result.ContainsKey(header.Name))
            {
                throw new JsonException(
                    $"Pact JSON property '{path}.headers.{header.Name}' duplicates a header name that differs only in case.");
            }

            result[header.Name] = ReadHeaderValue(header.Value, $"{path}.headers.{header.Name}");
        }

        return result;
    }

    // Pact v3 allows a header to carry several values as an array; HTTP joins those with ", ".
    private static string ReadHeaderValue(JsonElement value, string path) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String
            ? item.GetString()
            : throw new JsonException($"Pact JSON property '{path}' must contain only strings."))),
        _ => throw new JsonException($"Pact JSON property '{path}' must be a string or an array of strings but was {value.ValueKind}."),
    };

    // Bodies may be JSON objects or arrays in the document; they are stored as their raw JSON text.
    private static string? ReadBody(JsonElement parent)
    {
        if (!parent.TryGetProperty("body", out var body) || body.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return body.ValueKind == JsonValueKind.String ? body.GetString() : body.GetRawText();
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
        if (headers is null || headers.Count == 0)
        {
            return;
        }

        writer.WriteStartObject("headers");
        foreach (var (name, value) in headers)
        {
            writer.WriteString(name, value);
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

        // Only objects and arrays are embedded as JSON; scalars and string literals would be ambiguous on read-back.
        using var document = TryParseJson(body);
        if (document is null || !IsObjectOrArray(document.RootElement))
        {
            writer.WriteString("body", body);
            return;
        }

        writer.WritePropertyName("body");
        document.RootElement.WriteTo(writer);
    }

    private static bool IsObjectOrArray(JsonElement element) =>
        element.ValueKind is JsonValueKind.Object or JsonValueKind.Array;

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
