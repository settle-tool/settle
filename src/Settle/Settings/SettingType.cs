using System.Text.Json;
using System.Text.RegularExpressions;

namespace Settle.Settings;

/// <summary>The values a setting accepts. settle validates files with these, not with a JSON Schema library.</summary>
internal abstract class SettingType
{
    public static readonly SettingType Boolean = new BooleanType();

    /// <summary>Text that matches a pattern.</summary>
    /// <param name="description">What the text is, for example "a date format".</param>
    /// <param name="rules">What the text may contain, for error messages.</param>
    public static SettingType Text(Regex pattern, int maxLength, string description, string rules) =>
        new TextType(pattern, maxLength, description, rules);

    /// <summary>The names of choices, and false too where no choice means off (shape rule 5).</summary>
    /// <param name="description">What a value is, for example "a location choice".</param>
    public static SettingType Choice(string description, bool orFalse, params string[] names) => new ChoiceType(description, orFalse, names);

    /// <summary>The JSON Schema type the setting's schema fragment must declare, or null for none, where its enum mixes types.</summary>
    public abstract string? SchemaType { get; }

    /// <summary>The JSON Schema enum the fragment must declare, each value as JSON, or null for none.</summary>
    public virtual IReadOnlyList<string>? SchemaEnum => null;

    /// <summary>The JSON Schema pattern the fragment must declare, or null for none.</summary>
    public virtual string? Pattern => null;

    /// <summary>The JSON Schema maxLength the fragment must declare, or null for none.</summary>
    public virtual int? MaxLength => null;

    /// <summary>What a value is, for messages about storage, for example "a date format".</summary>
    public abstract string Description { get; }

    /// <summary>Whether the setting accepts this text.</summary>
    public virtual bool Accepts(string text) => false;

    /// <summary>Converts a file's JSON to a value.</summary>
    /// <returns>The value, or null with <paramref name="error"/> describing what was expected.</returns>
    public abstract Value? Parse(JsonElement json, out string? error);

    sealed class BooleanType : SettingType
    {
        public override string SchemaType => "boolean";
        public override string Description => "true or false";

        public override Value? Parse(JsonElement json, out string? error)
        {
            error = json.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : "must be true or false";
            return error is null ? (json.GetBoolean() ? BoolValue.True : BoolValue.False) : null;
        }
    }

    sealed class ChoiceType(string description, bool orFalse, string[] names) : SettingType
    {
        public override string? SchemaType => orFalse ? null : "string";
        public override IReadOnlyList<string> SchemaEnum => [.. (orFalse ? ["false"] : (string[])[]), .. names.Select(n => new TextValue(n).ToJson())];
        public override string Description => description;

        public override bool Accepts(string text) => names.Contains(text, StringComparer.Ordinal);

        public override Value? Parse(JsonElement json, out string? error)
        {
            error = null;
            if (orFalse && json.ValueKind == JsonValueKind.False)
                return BoolValue.False;
            if (json.ValueKind == JsonValueKind.String && json.GetString() is { } text && Accepts(text))
                return new TextValue(text);
            error = $"must be {(orFalse ? "false or " : "")}one of {string.Join(", ", names.Select(n => new TextValue(n).ToJson()))}";
            return null;
        }
    }

    sealed class TextType(Regex pattern, int maxLength, string description, string rules) : SettingType
    {
        public override string SchemaType => "string";
        public override string Pattern => pattern.ToString();
        public override int? MaxLength => maxLength;
        public override string Description => description;

        public override bool Accepts(string text) => text.Length <= maxLength && pattern.IsMatch(text);

        public override Value? Parse(JsonElement json, out string? error)
        {
            if (json.ValueKind == JsonValueKind.String && json.GetString() is { } text && Accepts(text))
            {
                error = null;
                return new TextValue(text);
            }
            error = $"must be {description} of at most {maxLength} characters, {rules}";
            return null;
        }
    }
}
