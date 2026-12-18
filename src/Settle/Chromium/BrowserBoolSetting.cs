using Settle.Files;
using Settle.Settings;
using Settle.Windows;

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

    /// <summary>
    /// A copy of the value in the registry that the browser goes by at launch where it exists, copying it into Local State; without
    /// it, the browser goes by Local State and makes the copy. settle reads the copy first, and writes both.
    /// </summary>
    protected virtual RegistryValueName? RegistryCopy => null;

    public sealed override FileType FileType => Browser.FileType;
    public sealed override SettingType Type => SettingType.Boolean;
    public sealed override WritePrecondition WritePrecondition => Browser;

    public sealed override bool IsPresent(SettingContext context) => Browser.IsInstalled(context);

    public sealed override Reading Read(SettingContext context)
    {
        var path = Browser.LocalStatePath(context);
        var stored = RegistryCopy is { } copy && context.Registry.Read(copy) is { } data
            ? data is DwordData { Value: 0 or 1 } dword ? Of(dword.Value == 1) : throw new SettingReadException($"{copy} holds {data}; expected 0 or 1.")
            : Preference.ReadBool(ChromiumBrowser.ReadObject(path, context), path) is { } on ? Of(on) : null;
        return new Reading(stored, stored ?? Of(WhenMissing));
    }

    public sealed override void Write(SettingContext context, Value? stored)
    {
        if (stored is not (null or BoolValue))
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored}.", nameof(stored));
        var path = Browser.LocalStatePath(context);
        var text = context.Env.ReadAllText(path);
        context.Env.WriteAllTextAtomically(path, stored is null ? Preference.Remove(text) : Preference.Set(text, stored.ToJson()));
        if (RegistryCopy is not { } copy)
            return;
        if (stored is null)
            context.Registry.Delete(copy);
        else
            context.Registry.Write(copy, new DwordData(stored == BoolValue.True ? 1u : 0u));
    }

    static BoolValue Of(bool on) => on ? BoolValue.True : BoolValue.False;
}
