namespace ContractTesting.Tests;

public class JsonBodyMatcherTests
{
    [Fact]
    public void Matches_IdenticalObjects_ReturnsTrueWithoutReason()
    {
        const string body = """{ "id": 42, "name": "widget", "tags": ["a", "b"] }""";

        var matched = JsonBodyMatcher.Matches(body, body, allowUnexpectedKeys: false, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void Matches_DifferentKeyOrder_ReturnsTrue()
    {
        const string expected = """{ "id": 42, "name": "widget" }""";
        const string actual = """{ "name": "widget", "id": 42 }""";

        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: false, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void Matches_ExtraKeyInActual_ReturnsTrueWhenUnexpectedKeysAllowed()
    {
        const string expected = """{ "id": 42 }""";
        const string actual = """{ "id": 42, "createdAt": "2026-10-24" }""";

        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: true, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void Matches_ExtraKeyInActual_FailsWithKeyNameInReasonWhenUnexpectedKeysForbidden()
    {
        const string expected = """{ "id": 42 }""";
        const string actual = """{ "id": 42, "createdAt": "2026-10-24" }""";

        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.Contains("createdAt", reason);
    }

    [Fact]
    public void Matches_MissingExpectedKey_Fails()
    {
        const string expected = """{ "id": 42, "name": "widget" }""";
        const string actual = """{ "id": 42 }""";

        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: true, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.Contains("$.name", reason);
        Assert.Contains("missing", reason);
    }

    [Fact]
    public void Matches_NestedArrayElementMismatch_ReportsPathWithIndex()
    {
        const string expected = """{ "items": [ { "price": 1 }, { "price": 2 }, { "price": 3 } ] }""";
        const string actual = """{ "items": [ { "price": 1 }, { "price": 5 }, { "price": 3 } ] }""";

        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.Contains("items[1]", reason);
        Assert.Contains("$.items[1].price", reason);
    }

    [Fact]
    public void Matches_ArrayLengthDifference_Fails()
    {
        const string expected = """{ "items": [1, 2] }""";
        const string actual = """{ "items": [1, 2, 3] }""";

        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: true, out var reason);

        Assert.False(matched);
        Assert.Contains("$.items", reason);
    }

    // Documents the current choice: the matcher compares scalars with JsonNode.DeepEquals, which is
    // sensitive to the number's textual form, so 1 and 1.0 do NOT match. Pact's own matcher would treat
    // them as equal; if that is wanted, change the scalar comparison in JsonBodyMatcher and flip this test.
    [Fact]
    public void Matches_IntegerAndDecimalOneOfSameValue_DoNotMatch()
    {
        var matched = JsonBodyMatcher.Matches("""{ "qty": 1 }""", """{ "qty": 1.0 }""", allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.Contains("$.qty", reason);
    }

    [Fact]
    public void Matches_NullExpected_MatchesAnyActual()
    {
        Assert.True(JsonBodyMatcher.Matches(null, """{ "id": 1 }""", allowUnexpectedKeys: false, out var objectReason));
        Assert.Null(objectReason);

        Assert.True(JsonBodyMatcher.Matches(null, "plain text", allowUnexpectedKeys: false, out var textReason));
        Assert.Null(textReason);
    }

    [Fact]
    public void Matches_BothNull_Matches()
    {
        var matched = JsonBodyMatcher.Matches(null, null, allowUnexpectedKeys: false, out var reason);

        Assert.True(matched);
        Assert.Null(reason);
    }

    [Fact]
    public void Matches_ExpectedBodyButActualNull_Fails()
    {
        var matched = JsonBodyMatcher.Matches("""{ "id": 1 }""", null, allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
    }

    [Theory]
    [InlineData("not json", "not json", true)]
    [InlineData("plain text", "plain text", true)]
    [InlineData("plain text", "Plain text", false)]
    [InlineData("{ broken", "{ broken", true)]
    [InlineData("{ broken", "{ broken ", false)]
    public void Matches_InvalidJsonOnBothSides_ComparesAsOrdinalString(string expected, string actual, bool expectedResult)
    {
        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: true, out var reason);

        Assert.Equal(expectedResult, matched);
        Assert.Equal(expectedResult, reason is null);
    }

    [Theory]
    [InlineData("""{ "id": 1 }""", "not json")]
    [InlineData("not json", """{ "id": 1 }""")]
    public void Matches_InvalidJsonOnOneSide_FallsBackToStringComparison(string expected, string actual)
    {
        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: true, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
    }

    [Fact]
    public void Matches_LongTextBodies_ReasonIsAbbreviated()
    {
        var actual = new string('a', 10000);

        var matched = JsonBodyMatcher.Matches("plain", actual, allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.True(reason.Length < 300);
        Assert.Contains("(10000 chars)", reason);
    }

    [Fact]
    public void Matches_LongJsonString_ReasonIsAbbreviated()
    {
        var longValue = new string('x', 5000);

        var matched = JsonBodyMatcher.Matches("""{"s":"x"}""", $$"""{"s":"{{longValue}}"}""", allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.True(reason.Length < 300);
        Assert.Contains("$.s", reason);
        Assert.Contains("(5002 chars)", reason);
    }

    [Fact]
    public void Matches_MultilineText_ReasonIsSingleLine()
    {
        var matched = JsonBodyMatcher.Matches("line one\nline two", "line one\r\nline three", allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.NotNull(reason);
        Assert.DoesNotContain('\n', reason);
        Assert.DoesNotContain('\r', reason);
        Assert.Contains("\\n", reason);
        Assert.Contains("\\r", reason);
    }

    [Fact]
    public void Matches_ShortValues_ReasonUnchanged()
    {
        const string expected = """{ "items": [ { "price": 1 }, { "price": 2 }, { "price": 10 } ] }""";
        const string actual = """{ "items": [ { "price": 1 }, { "price": 2 }, { "price": 12 } ] }""";

        var matched = JsonBodyMatcher.Matches(expected, actual, allowUnexpectedKeys: false, out var reason);

        Assert.False(matched);
        Assert.Equal("$.items[2].price: expected 10 but got 12", reason);
    }
}
