using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContractTesting;

/// <summary>
/// Compares a JSON request or response body against the body declared in a contract.
/// </summary>
/// <remarks>
/// Expected objects are matched as subsets: every expected key must be present in the actual object with a matching value.
/// Expected arrays must have the same length and match element by element.
/// Bodies that are not valid JSON on either side are compared as exact strings.
/// </remarks>
public static class JsonBodyMatcher
{
    private const string RootPath = "$";

    /// <summary>
    /// Determines whether <paramref name="actual"/> satisfies <paramref name="expected"/>.
    /// </summary>
    /// <param name="expected">The body declared in the contract. <see langword="null"/> matches any body.</param>
    /// <param name="actual">The body that was actually sent or received.</param>
    /// <param name="allowUnexpectedKeys">
    /// When <see langword="true"/>, object keys present in <paramref name="actual"/> but absent from
    /// <paramref name="expected"/> are ignored; otherwise they are reported as mismatches.
    /// </param>
    /// <param name="reason">
    /// When the bodies do not match, a description of the first mismatch, prefixed with a JSON-path-like
    /// location (for example <c>$.items[2].price: expected 10 but got 12</c>). <see langword="null"/> when they match.
    /// </param>
    /// <returns><see langword="true"/> when the bodies match; otherwise <see langword="false"/>.</returns>
    public static bool Matches(string? expected, string? actual, bool allowUnexpectedKeys, out string? reason)
    {
        if (expected is null)
        {
            reason = null;
            return true;
        }

        if (actual is null)
        {
            reason = $"{RootPath}: expected a body but got none";
            return false;
        }

        if (!TryParse(expected, out var expectedNode) || !TryParse(actual, out var actualNode))
        {
            return MatchesAsText(expected, actual, out reason);
        }

        return Compare(expectedNode, actualNode, RootPath, allowUnexpectedKeys, out reason);
    }

    private static bool TryParse(string text, out JsonNode? node)
    {
        try
        {
            node = JsonNode.Parse(text);
            return true;
        }
        catch (JsonException)
        {
            node = null;
            return false;
        }
    }

    private static bool MatchesAsText(string expected, string actual, out string? reason)
    {
        if (string.Equals(expected, actual, StringComparison.Ordinal))
        {
            reason = null;
            return true;
        }

        reason = $"{RootPath}: expected {Abbreviate(expected)} but got {Abbreviate(actual)}";
        return false;
    }

    private static string Abbreviate(string text, int max = 200)
    {
        var head = text.Length > max ? text[..max] : text;
        var escaped = head.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
        return text.Length > max ? $"{escaped}... ({text.Length} chars)" : escaped;
    }

    private static bool Compare(JsonNode? expected, JsonNode? actual, string path, bool allowUnexpectedKeys, out string? reason)
    {
        switch (expected)
        {
            case JsonObject expectedObject when actual is JsonObject actualObject:
                return CompareObjects(expectedObject, actualObject, path, allowUnexpectedKeys, out reason);

            case JsonArray expectedArray when actual is JsonArray actualArray:
                return CompareArrays(expectedArray, actualArray, path, allowUnexpectedKeys, out reason);

            case JsonObject or JsonArray:
                return Mismatch(path, Describe(expected), actual, out reason);

            default:
                if (!JsonNode.DeepEquals(expected, actual))
                {
                    return Mismatch(path, Describe(expected), actual, out reason);
                }

                reason = null;
                return true;
        }
    }

    private static bool CompareObjects(JsonObject expected, JsonObject actual, string path, bool allowUnexpectedKeys, out string? reason)
    {
        foreach (var (key, expectedValue) in expected)
        {
            var childPath = $"{path}.{key}";
            if (!actual.TryGetPropertyValue(key, out var actualValue))
            {
                reason = $"{childPath}: expected {Describe(expectedValue)} but key is missing";
                return false;
            }

            if (!Compare(expectedValue, actualValue, childPath, allowUnexpectedKeys, out reason))
            {
                return false;
            }
        }

        if (!allowUnexpectedKeys)
        {
            foreach (var (key, _) in actual)
            {
                if (!expected.ContainsKey(key))
                {
                    reason = $"{path}.{key}: unexpected key";
                    return false;
                }
            }
        }

        reason = null;
        return true;
    }

    private static bool CompareArrays(JsonArray expected, JsonArray actual, string path, bool allowUnexpectedKeys, out string? reason)
    {
        if (expected.Count != actual.Count)
        {
            reason = $"{path}: expected {expected.Count} items but got {actual.Count}";
            return false;
        }

        for (var i = 0; i < expected.Count; i++)
        {
            if (!Compare(expected[i], actual[i], $"{path}[{i}]", allowUnexpectedKeys, out reason))
            {
                return false;
            }
        }

        reason = null;
        return true;
    }

    private static bool Mismatch(string path, string expectedText, JsonNode? actual, out string? reason)
    {
        reason = $"{path}: expected {expectedText} but got {Describe(actual)}";
        return false;
    }

    private static string Describe(JsonNode? node) => node switch
    {
        null => "null",
        JsonObject => "object",
        JsonArray => "array",
        _ => Abbreviate(node.ToJsonString()),
    };
}
