using System.Text.Json;
using Settle.Files;
using Settle.Settings;
using Settle.State;

namespace Settle.Chromium;

/// <summary>
/// A boolean at the top level of a profile's preferences, in a browser built on Chromium. Only for preferences that the
/// browser does not protect with an integrity hash; it would reset an edit to one of those.
/// </summary>
/// <remarks>
/// While a Chrome profile syncs, the same file can hold a second value for a preference, under account_values. That one
/// then takes effect, and changing it changes the user's other devices. settle reads and writes only the value in effect, so
/// restore puts back exactly what settle changed. The browser's own settings page writes both, so after a sign-out
/// the older value can take effect again; check reports that.
/// <para>
/// Edge keeps one value. While a profile syncs its settings, Edge puts the server's value back after each launch, so settle
/// edits the file and then also turns the switch on Edge's page, which sync takes over.
/// </para>
/// </remarks>
internal abstract class ProfileBoolSetting(ChromiumBrowser browser) : Setting
{
    const string AccountValues = "account_values";

    protected ChromiumBrowser Browser { get; } = browser;

    /// <summary>The preference's dotted name in the Preferences file.</summary>
    protected abstract Preference Preference { get; }

    /// <summary>The value that applies when the preference is not stored.</summary>
    protected abstract bool WhenMissing { get; }

    public sealed override FileType FileType => Browser.FileType;
    public sealed override SettingType Type => SettingType.Boolean;
    public sealed override WritePrecondition WritePrecondition => Browser;

    public sealed override bool IsPresent(SettingContext context) => Browser.IsInstalled(context);

    public sealed override StateTarget Target(SettingContext context) => new(FileType, Browser.LastUsedProfile(context));

    public sealed override string DescribeTarget(SettingContext context) => Browser.DescribeLastUsedProfile(context);

    public sealed override Reading Read(SettingContext context) => Read(Browser.PreferencesPath(context), context);

    Reading Read(string path, SettingContext context)
    {
        var preferences = ChromiumBrowser.ReadObject(path, context);
        var owner = HasAccountValue(preferences, path) ? preferences.GetProperty(AccountValues) : preferences;
        var stored = Preference.ReadBool(owner, path) is { } on ? Of(on) : null;
        return new Reading(stored, stored ?? Of(WhenMissing));
    }

    public sealed override void Write(SettingContext context, Value? stored)
    {
        if (stored is not (null or BoolValue))
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored}.", nameof(stored));
        var path = Browser.PreferencesPath(context);
        if (WritePathTo(context, stored) == WritePath.Direct)
        {
            Edit(path, stored, context);
            return;
        }
        var (program, profile, steps) = (Browser.ProgramPath(context), Browser.LastUsedProfile(context), ManualSteps.For(this, stored!));
        Browser.WhileClosed(context, () => Edit(path, stored, context));
        context.Env.ChromiumUi.SetSynced(
            program, profile, steps.Uri!, steps.Steps[^1], stored == BoolValue.True,
            saved: () => ChromiumBrowser.HasSaved(() => Read(path, context).Stored == stored));
    }

    void Edit(string path, Value? stored, SettingContext context)
    {
        var text = context.Env.ReadAllText(path);
        string[] owner = HasAccountValue(ChromiumBrowser.ReadObject(path, context), path) ? [AccountValues] : [];
        context.Env.WriteAllTextAtomically(path, stored is null ? Preference.Remove(text, owner) : Preference.Set(text, stored.ToJson(), owner));
    }

    public sealed override WritePath WritePathTo(SettingContext context, Value? stored) =>
        SyncUndoesEdits(Preferences(context, out var path), path) ? WritePath.Uia : WritePath.Direct;

    public sealed override bool WouldSync(SettingContext context) => WouldSync(Preferences(context, out var path), path);

    /// <summary>A removed value would come back from the server, so where the setting syncs, absent becomes what it means.</summary>
    public sealed override Value? Restorable(SettingContext context, Value? original) =>
        original ?? (WouldSync(Preferences(context, out var path), path) ? Of(WhenMissing) : null);

    JsonElement Preferences(SettingContext context, out string path) =>
        ChromiumBrowser.ReadObject(path = Browser.PreferencesPath(context), context);

    bool WouldSync(JsonElement preferences, string path) => Syncs && (HasAccountValue(preferences, path) || SyncUndoesEdits(preferences, path));

    /// <summary>Whether the browser would replace an edited value with the server's at its next launch.</summary>
    bool SyncUndoesEdits(JsonElement preferences, string path) =>
        Syncs && !Browser.KeepsAccountValues && !HasAccountValue(preferences, path) && SyncsSettings(preferences);

    /// <summary>Whether an account value is in effect. The browsers ignore one left over from before a sign-out.</summary>
    bool HasAccountValue(JsonElement preferences, string path) =>
        ChromiumBrowser.IsSignedIn(preferences)
        && preferences.TryGetProperty(AccountValues, out var values) && values.ValueKind == JsonValueKind.Object
        && Preference.TryGet(values, $"{AccountValues} in {path}", out _);

    /// <summary>Whether the profile syncs its settings: any signed-in one does, unless it clearly says otherwise.</summary>
    static bool SyncsSettings(JsonElement preferences) =>
        ChromiumBrowser.IsSignedIn(preferences)
        && !(preferences.TryGetProperty("sync", out var sync) && sync.ValueKind == JsonValueKind.Object
            && sync.TryGetProperty("keep_everything_synced", out var everything) && everything.ValueKind == JsonValueKind.False
            && sync.TryGetProperty("preferences", out var settings) && settings.ValueKind == JsonValueKind.False);

    static BoolValue Of(bool on) => on ? BoolValue.True : BoolValue.False;
}
