using System.Text.Encodings.Web;
using System.Text.Json;

namespace Settle.Settings;

/// <summary>A setting's value, in the form a settings file writes it.</summary>
internal abstract record Value
{
    /// <summary>The value as JSON, as a settings file would write it.</summary>
    public abstract string ToJson();

    public sealed override string ToString() => ToJson();
}

internal sealed record BoolValue(bool On) : Value
{
    public static readonly BoolValue True = new(true);
    public static readonly BoolValue False = new(false);

    public override string ToJson() => On ? "true" : "false";
}

internal sealed record TextValue(string Text) : Value
{
    /// <summary>Escapes only what JSON requires, because this is also how output shows the value.</summary>
    public override string ToJson() =>
        $"\"{JsonEncodedText.Encode(Text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";
}
