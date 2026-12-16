using Settle.Settings;

namespace Settle.Tests;

/// <summary>Edits to a file settle does not own must change one member and nothing else.</summary>
public class JsonTextTests
{
    [Theory]
    [InlineData("""{"a":1,"k":false,"z":2}""", """{"a":1,"k":true,"z":2}""")]
    [InlineData("""{"a":{"k":false},"k":false}""", """{"a":{"k":false},"k":true}""")]
    [InlineData("""{ "k" : {"x":[1,{"k":2}]} , "z":2 }""", """{ "k" : true , "z":2 }""")]
    [InlineData("""{"k":false}""", """{"k":true}""")]
    public void Set_replaces_a_value(string text, string expected) =>
        Assert.Equal(expected, JsonText.Set(text, ["k"], "true"));

    [Theory]
    [InlineData("""{}""", """{"k":true}""")]
    [InlineData("""{ }""", """{"k":true }""")]
    [InlineData("""{"a":{"k":false}}""", """{"k":true,"a":{"k":false}}""")]
    public void Set_adds_a_missing_member(string text, string expected) =>
        Assert.Equal(expected, JsonText.Set(text, ["k"], "true"));

    [Fact]
    public void Set_reaches_into_an_object()
    {
        Assert.Equal("""{"k":1,"o":{"k":true}}""", JsonText.Set("""{"k":1,"o":{"k":false}}""", ["o", "k"], "true"));
        Assert.Equal("""{"k":1,"o":{"k":true}}""", JsonText.Set("""{"k":1,"o":{}}""", ["o", "k"], "true"));
    }

    [Theory]
    [InlineData("""{"a":1}""")]
    [InlineData("""{"o":1}""")]
    public void Set_never_creates_a_parent(string text) =>
        Assert.Throws<InvalidOperationException>(() => JsonText.Set(text, ["o", "k"], "true"));

    [Theory]
    [InlineData("""{"k":true}""", """{}""")]
    [InlineData("""{"k":true,"a":1}""", """{"a":1}""")]
    [InlineData("""{"a":1,"k":true}""", """{"a":1}""")]
    [InlineData("""{"a":1,"k":true,"z":2}""", """{"a":1,"z":2}""")]
    [InlineData("""{"a":1}""", """{"a":1}""")]
    public void Remove_takes_out_the_member_and_one_comma(string text, string expected) =>
        Assert.Equal(expected, JsonText.Remove(text, ["k"]));

    /// <summary>Numbers, escapes, and non-ASCII text that a parse and rewrite could change.</summary>
    [Theory]
    [InlineData("""{"n":1.0,"e":1E+2,"big":123456789012345678901234567890,"s":"<b>\/ \uD800 é 😀"}""")]
    [InlineData("{\r\n  \"s\" : \"x\"\r\n}\n")]
    public void Adding_then_removing_restores_the_text_exactly(string text)
    {
        var added = JsonText.Set(text, ["k"], "true");

        Assert.Equal(text.Insert(1, "\"k\":true,"), added);
        Assert.Equal(text, JsonText.Remove(added, ["k"]));
    }
}
