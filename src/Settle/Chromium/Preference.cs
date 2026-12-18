using System.Text.Encodings.Web;
using System.Text.Json;
using Settle.Settings;

namespace Settle.Chromium;

/// <summary>
/// A preference in one of the browser's JSON files, by its dotted name. The browsers store each part of the name as an
/// object inside the one before, so autofill.profile_enabled is {"autofill":{"profile_enabled":...}}.
/// </summary>
internal sealed class Preference(string name)
{
    readonly string[] path = name.Split('.');

    public string Name { get; } = name;

    public override string ToString() => Name;

    /// <summary>Finds the preference's stored value under <paramref name="root"/>.</summary>
    /// <param name="file">The file's path, for messages.</param>
    /// <exception cref="SettingReadException">Something other than an object is where an object should be.</exception>
    public bool TryGet(JsonElement root, string file, out JsonElement value)
    {
        value = root;
        for (var i = 0; i < path.Length; i++)
        {
            if (value.ValueKind != JsonValueKind.Object)
                throw new SettingReadException($"{string.Join('.', path[..i])} in {file} is {value.GetRawText()}; expected an object.");
            if (!value.TryGetProperty(path[i], out value))
                return false;
        }
        return true;
    }

    /// <summary>The stored boolean, or null if there is none.</summary>
    /// <exception cref="SettingReadException">The stored value is not a boolean.</exception>
    public bool? ReadBool(JsonElement root, string file) =>
        !TryGet(root, file, out var stored) ? null
        : stored.ValueKind is JsonValueKind.True or JsonValueKind.False ? stored.GetBoolean()
        : throw new SettingReadException($"{Name} in {file} is {stored.GetRawText()}; expected true or false.");

    /// <summary>
    /// Sets the preference in the file's text, under the objects named by <paramref name="prefix"/>, which must exist. Objects the
    /// preference is in are added where missing; everything else stays as it was.
    /// </summary>
    /// <param name="json">The value as JSON.</param>
    public string Set(string text, string json, params string[] prefix)
    {
        using var document = JsonDocument.Parse(text);
        var owner = document.RootElement;
        foreach (var name in prefix)
            owner = owner.GetProperty(name);
        var existing = 0;
        while (existing < path.Length - 1 && owner.TryGetProperty(path[existing], out var inner))
        {
            if (inner.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException($"{string.Join('.', path[..(existing + 1)])} is not an object.");
            owner = inner;
            existing++;
        }
        // Wrap the value in the objects that are missing, innermost first.
        for (var i = path.Length - 1; i > existing; i--)
            json = $"{{\"{JsonEncodedText.Encode(path[i], JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\":{json}}}";
        return JsonText.Set(text, [.. prefix, .. path[..(existing + 1)]], json);
    }

    /// <summary>Removes the preference from the file's text, leaving the objects it was in. A missing one is not an error.</summary>
    public string Remove(string text, params string[] prefix)
    {
        try
        {
            return JsonText.Remove(text, [.. prefix, .. path]);
        }
        catch (InvalidOperationException)
        {
            return text; // an object it would be in is missing
        }
    }
}
