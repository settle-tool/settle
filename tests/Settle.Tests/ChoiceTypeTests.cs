using System.Text.Json;
using Settle.Settings;

namespace Settle.Tests;

/// <summary>Settings whose values are the names of choices, and false where no choice means off (shape rule 5).</summary>
public class ChoiceTypeTests
{
    static readonly SettingType Words = SettingType.Choice("a location choice", orFalse: false, "ask", "block");
    static readonly SettingType OrFalse = SettingType.Choice("a preloading choice", orFalse: true, "standard", "extended");

    static Value? Parse(SettingType type, string json, out string? error)
    {
        using var document = JsonDocument.Parse(json);
        return type.Parse(document.RootElement, out error);
    }

    [Fact]
    public void A_choice_is_its_name()
    {
        Assert.Equal(new TextValue("block"), Parse(Words, "\"block\"", out var error));
        Assert.Null(error);
        Assert.Equal(new TextValue("extended"), Parse(OrFalse, "\"extended\"", out _));
    }

    [Fact]
    public void False_is_a_value_only_where_no_choice_means_off()
    {
        Assert.Equal(BoolValue.False, Parse(OrFalse, "false", out var error));
        Assert.Null(error);
        Assert.Null(Parse(Words, "false", out error));
        Assert.Equal("must be one of \"ask\", \"block\"", error);
    }

    /// <summary>True would not say which choice is on.</summary>
    [Theory]
    [InlineData("true")]
    [InlineData("\"Standard\"")]
    [InlineData("\"off\"")]
    [InlineData("0")]
    public void Anything_else_is_invalid(string json)
    {
        Assert.Null(Parse(OrFalse, json, out var error));
        Assert.Equal("must be false or one of \"standard\", \"extended\"", error);
    }

    [Fact]
    public void The_schema_lists_the_values()
    {
        Assert.Equal("string", Words.SchemaType);
        Assert.Equal(["\"ask\"", "\"block\""], Words.SchemaEnum);
        Assert.Null(OrFalse.SchemaType);
        Assert.Equal(["false", "\"standard\"", "\"extended\""], OrFalse.SchemaEnum);
        Assert.Null(SettingType.Boolean.SchemaEnum);
    }
}
