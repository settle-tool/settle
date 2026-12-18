using Settle.Files;
using Settle.Settings;

namespace Settle.Chromium;

/// <summary>
/// A boolean in the browser's Local State, which holds what applies to every profile. Local State does not sync, and
/// has no integrity hashes.
/// </summary>
internal abstract class BrowserBoolSetting(ChromiumBrowser browser) : Setting
{
    protected ChromiumBrowser Browser { get; } = browser;

    /// <summary>The preference's dotted name in Local State.</summary>
    protected abstract Preference Preference { get; }

    /// <summary>The value that applies when the preference is not stored.</summary>
    protected abstract bool WhenMissing { get; }

    public sealed override FileType FileType => Browser.FileType;
    public sealed override SettingType Type => SettingType.Boolean;
    public sealed override WritePrecondition WritePrecondition => Browser;

    public sealed override bool IsPresent(SettingContext context) => Browser.IsInstalled(context);

    public sealed override Reading Read(SettingContext context)
    {
        var path = Browser.LocalStatePath(context);
        var stored = Preference.ReadBool(ChromiumBrowser.ReadObject(path, context), path) is { } on ? Of(on) : null;
        return new Reading(stored, stored ?? Of(WhenMissing));
    }

    public sealed override void Write(SettingContext context, Value? stored)
    {
        if (stored is not (null or BoolValue))
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored}.", nameof(stored));
        var path = Browser.LocalStatePath(context);
        var text = context.Env.ReadAllText(path);
        context.Env.WriteAllTextAtomically(path, stored is null ? Preference.Remove(text) : Preference.Set(text, stored.ToJson()));
    }

    static BoolValue Of(bool on) => on ? BoolValue.True : BoolValue.False;
}
