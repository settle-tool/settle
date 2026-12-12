using System.Text.Json;

namespace Settle.Settings;

/// <summary>The values a setting accepts. settle validates files with these, not with a JSON Schema library.</summary>
internal abstract class SettingType
{
    public static readonly SettingType Boolean = new BooleanType();

    /// <summary>The JSON Schema type the setting's schema fragment must declare.</summary>
    public abstract string SchemaType { get; }

    /// <summary>Converts a file's JSON to a value.</summary>
    /// <returns>The value, or null with <paramref name="error"/> describing what was expected.</returns>
    public abstract Value? Parse(JsonElement json, out string? error);

    sealed class BooleanType : SettingType
    {
        public override string SchemaType => "boolean";

        public override Value? Parse(JsonElement json, out string? error)
        {
            error = json.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : "must be true or false";
            return error is null ? (json.GetBoolean() ? BoolValue.True : BoolValue.False) : null;
        }
    }
}
