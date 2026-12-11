namespace ContractTesting.Tests;

public class JsonBodyMatcherEdgeCaseTests
{
    [Fact]
    public void ExpectedNullValue_ActualMissingKey_Fails()
    {
        var matched = JsonBodyMatcher.Matches("""{ "a": null }""", "{}", allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.Contains("key is missing", reason);
    }

    [Fact]
    public void ExpectedNullValue_ActualNull_Matches()
    {
        var matched = JsonBodyMatcher.Matches("""{ "a": null }""", """{ "a": null }""", allowUnexpectedKeys: false, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void EmptyExpectedObject_MatchesAnyObjectWhenExtraKeysAllowed()
    {
        var matched = JsonBodyMatcher.Matches("{}", """{ "a": 1, "b": [2] }""", allowUnexpectedKeys: true, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void EmptyExpectedObject_FailsOnExtraKeyWhenForbidden()
    {
        var matched = JsonBodyMatcher.Matches("{}", """{ "a": 1 }""", allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.Contains("$.a", reason);
        Assert.Contains("unexpected key", reason);
    }

    [Fact]
    public void EmptyArrays_Match()
    {
        var matched = JsonBodyMatcher.Matches("""{ "items": [] }""", """{ "items": [] }""", allowUnexpectedKeys: false, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void UnicodeEscape_EqualsLiteral()
    {
        const string expected = """{"n":"é"}""";
        const string actual = "{\"n\":\"é\"}";

        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: false, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void TrueVsStringTrue_Fails()
    {
        var matched = JsonBodyMatcher.Matches("""{ "b": true }""", """{ "b": "true" }""", allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.Contains("$.b", reason);
    }

    [Fact]
    public void TopLevelScalars_Compare()
    {
        var equal = JsonBodyMatcher.Matches("42", "42", allowUnexpectedKeys: false, out var equalReason);
        Assert.True(equal);
        Assert.Null(equalReason);

        var different = JsonBodyMatcher.Matches("\"a\"", "\"b\"", allowUnexpectedKeys: false, out var differentReason);
        Assert.False(different);
        Assert.NotNull(differentReason);
        Assert.StartsWith("$:", differentReason);
    }

    // Documents a current limitation: JsonNode.Parse uses the default max depth of 64, so deeper bodies throw
    // JsonException and are silently compared as text. Identical text still matches, but the same document with
    // different whitespace fails. If the matcher ever parses deeper documents, this test should change.
    [Fact]
    public void NestingDeeperThan64_FallsBackToText()
    {
        const int depth = 70;
        var deepOpen = new string('[', depth);
        var deepClose = new string(']', depth);
        var compact = deepOpen + "1" + deepClose;
        var spaced = deepOpen + " 1 " + deepClose;

        var identical = JsonBodyMatcher.Matches(compact, compact, allowUnexpectedKeys: false, out var identicalReason);
        Assert.True(identical);
        Assert.Null(identicalReason);

        var reformatted = JsonBodyMatcher.Matches(compact, spaced, allowUnexpectedKeys: false, out var reformattedReason);
        Assert.False(reformatted);
        Assert.NotNull(reformattedReason);
        Assert.StartsWith("$:", reformattedReason);
    }

    [Fact]
    public void KeyWithDot_ReasonShowsKey()
    {
        var matched = JsonBodyMatcher.Matches("""{ "a.b": 1 }""", "{}", allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.StartsWith("$.a.b:", reason);
        Assert.Contains("key is missing", reason);
    }

    [Fact]
    public void EmptyStringBodies_Match()
    {
        var matched = JsonBodyMatcher.Matches(string.Empty, string.Empty, allowUnexpectedKeys: false, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void WhitespaceVsEmpty_DoesNotMatch()
    {
        var matched = JsonBodyMatcher.Matches("   ", string.Empty, allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.StartsWith("$:", reason);
    }
}
