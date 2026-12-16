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
/// </remarks>
internal abstract class ProfileBoolSetting(ChromiumBrowser browser) : Setting
{
    const string AccountValues = "account_values";

    protected ChromiumBrowser Browser { get; } = browser;

    /// <summary>The preference's name in the Preferences file.</summary>
    protected abstract string Preference { get; }

    /// <summary>The value that applies when the preference is not stored.</summary>
    protected abstract bool WhenMissing { get; }

    public sealed override FileType FileType => Browser.FileType;
    public sealed override SettingType Type => SettingType.Boolean;
    public sealed override WritePrecondition WritePrecondition => Browser;

    public sealed override bool IsPresent(SettingContext context) => Browser.IsInstalled(context);

    public sealed override StateTarget Target(SettingContext context) => new(FileType, Browser.LastUsedProfile(context));

    public sealed override string DescribeTarget(SettingContext context) => Browser.DescribeLastUsedProfile(context);

    public sealed override Reading Read(SettingContext context)
    {
        var path = Browser.PreferencesPath(context);
        var preferences = ChromiumBrowser.ReadObject(path, context);
        var owner = HasAccountValue(preferences) ? preferences.GetProperty(AccountValues) : preferences;
        if (!owner.TryGetProperty(Preference, out var stored))
            return new Reading(null, Of(WhenMissing));
        if (stored.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new SettingReadException($"{Preference} in {path} is {stored.GetRawText()}; expected true or false.");
        var value = Of(stored.GetBoolean());
        return new Reading(value, value);
    }

    public sealed override void Write(SettingContext context, Value? stored)
    {
        if (stored is not (null or BoolValue))
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored}.", nameof(stored));
        var path = Browser.PreferencesPath(context);
        var text = context.Env.ReadAllText(path);
        if (HasAccountValue(ChromiumBrowser.ReadObject(path, context)))
        {
            // The browser would fetch a removed account value from the server again, so write what absent means.
            text = JsonText.Set(text, [AccountValues, Preference], (stored ?? Of(WhenMissing)).ToJson());
        }
        else
        {
            text = stored is null ? JsonText.Remove(text, [Preference]) : JsonText.Set(text, [Preference], stored.ToJson());
        }
        context.Env.WriteAllTextAtomically(path, text);
    }

    public sealed override string? SyncUndoesAdvice => Browser.SyncUndoesAdvice;

    public sealed override SyncEffect SyncEffect(SettingContext context)
    {
        if (!Syncs)
            return Settings.SyncEffect.None;
        var preferences = ChromiumBrowser.ReadObject(Browser.PreferencesPath(context), context);
        if (HasAccountValue(preferences))
            return Settings.SyncEffect.Spreads;
        return !Browser.KeepsAccountValues && SyncsSettings(preferences) ? Settings.SyncEffect.Undone : Settings.SyncEffect.None;
    }

    /// <summary>Whether an account value is in effect. The browsers ignore one left over from before a sign-out.</summary>
    bool HasAccountValue(JsonElement preferences) =>
        IsSignedIn(preferences)
        && preferences.TryGetProperty(AccountValues, out var values) && values.ValueKind == JsonValueKind.Object
        && values.TryGetProperty(Preference, out _);

    /// <summary>Whether the profile syncs its settings: any signed-in one does, unless it clearly says otherwise.</summary>
    static bool SyncsSettings(JsonElement preferences) =>
        IsSignedIn(preferences)
        && !(preferences.TryGetProperty("sync", out var sync) && sync.ValueKind == JsonValueKind.Object
            && sync.TryGetProperty("keep_everything_synced", out var everything) && everything.ValueKind == JsonValueKind.False
            && sync.TryGetProperty("preferences", out var settings) && settings.ValueKind == JsonValueKind.False);

    static bool IsSignedIn(JsonElement preferences) =>
        preferences.TryGetProperty("account_info", out var accounts)
        && accounts.ValueKind == JsonValueKind.Array && accounts.GetArrayLength() > 0;

    static BoolValue Of(bool on) => on ? BoolValue.True : BoolValue.False;
}
