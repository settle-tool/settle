using System.Text.Json;
using Settle.Files;
using Settle.Settings;
using Settle.State;

namespace Settle.Chromium;

/// <summary>
/// A preference in a profile's Preferences file, in a browser built on Chromium. Only for preferences that the browser does
/// not protect with an integrity hash; it would reset an edit to one of those.
/// </summary>
/// <remarks>
/// While a Chrome profile syncs, the same file can hold a second value for a preference, under account_values. That one
/// then takes effect, and changing it changes the user's other devices. settle reads and writes only the value in effect, so
/// restore puts back exactly what settle changed. The browser's own settings page writes both, so after a sign-out
/// the older value can take effect again; check reports that.
/// <para>
/// Edge keeps one value. While a profile syncs its settings, Edge puts the server's value back after each launch, so settle
/// edits the file and then also turns the switch on Edge's page, which sync takes over. Only a boolean has such a switch.
/// </para>
/// </remarks>
internal abstract class ProfilePreferenceSetting(ChromiumBrowser browser) : Setting
{
    const string AccountValues = "account_values";

    protected ChromiumBrowser Browser { get; } = browser;

    /// <summary>The preference's dotted name in the Preferences file.</summary>
    protected abstract Preference Preference { get; }

    /// <summary>
    /// Preferences that go with the main one, which settle writes and removes with it. They hold the same value, as a cache does that
    /// the browser goes by instead, unless <see cref="ToMirror"/> says otherwise. settle does not read them, unless
    /// <see cref="ReadStored"/> does.
    /// </summary>
    protected virtual IReadOnlyList<Preference> Mirrors => [];

    /// <summary>What one of <see cref="Mirrors"/> holds while the main preference holds a value, as JSON.</summary>
    protected virtual string ToMirror(Preference mirror, Value value) => ToStored(value);

    /// <summary>
    /// Whether Edge has a switch for the setting on its settings pages. Without one, settle cannot hand a change to sync, so it is
    /// left to the user while the profile syncs.
    /// </summary>
    protected virtual bool HasSettingsSwitch => true;

    /// <summary>
    /// The boolean whose switch, on the same page, greys out this setting's while it is off, or null. It must not sync, so that settle
    /// can always put it back in the file.
    /// </summary>
    protected virtual ProfilePreferenceSetting? GreyedOutBy => null;

    /// <summary>The value that applies when the preference is not stored.</summary>
    protected abstract Value Missing { get; }

    /// <summary>The file value of a stored one.</summary>
    /// <param name="file">The file's path, for messages.</param>
    /// <exception cref="SettingReadException">settle does not know the stored value.</exception>
    protected abstract Value FromStored(JsonElement stored, string file);

    /// <summary>The value the preferences stand for, or null if none is stored.</summary>
    /// <param name="owner">The object that holds the preferences in effect.</param>
    /// <param name="file">The file's path, for messages.</param>
    /// <exception cref="SettingReadException">settle does not know the stored value.</exception>
    protected virtual Value? ReadStored(JsonElement owner, string file) =>
        Preference.TryGet(owner, file, out var json) ? FromStored(json, file) : null;

    /// <summary>The stored form of a file value, as JSON.</summary>
    protected abstract string ToStored(Value value);

    public sealed override FileType FileType => Browser.FileType;
    public sealed override WritePrecondition WritePrecondition => Browser;

    public sealed override bool IsPresent(SettingContext context) => Browser.IsInstalled(context);

    public sealed override StateTarget Target(SettingContext context) => new(FileType, Browser.LastUsedProfile(context));

    public sealed override string DescribeTarget(SettingContext context) => Browser.DescribeLastUsedProfile(context);

    public sealed override Reading Read(SettingContext context) => Read(Browser.PreferencesPath(context), context);

    Reading Read(string path, SettingContext context)
    {
        var preferences = ChromiumBrowser.ReadObject(path, context);
        var owner = HasAccountValue(preferences, path) ? preferences.GetProperty(AccountValues) : preferences;
        var stored = ReadStored(owner, path);
        return new Reading(stored, stored ?? Missing);
    }

    public sealed override SettingBatch Batch => Browser.SyncedSwitches;

    /// <summary>Writes the value directly. Through the UI, the batch writes it, together with the browser's other switches.</summary>
    public sealed override void Write(SettingContext context, Value? stored)
    {
        if (WritePathTo(context, stored) != WritePath.Direct)
            throw new InvalidOperationException($"{QualifiedKey} goes through the UI, which its batch does.");
        Edit(Browser.PreferencesPath(context), stored, context);
    }

    /// <summary>
    /// Writes the wanted value into the file while the browser is closed, which shows when sync has started, and returns the switch
    /// that hands the value to sync.
    /// </summary>
    internal SyncedSwitch EditForSwitch(SettingContext context, Value? stored)
    {
        if (stored is not BoolValue on)
            throw new InvalidOperationException($"{QualifiedKey} has no switch to set {stored} with.");
        var (path, steps) = (Browser.PreferencesPath(context), ManualSteps.For(this, stored));
        Browser.WhileClosed(context, () => Edit(path, stored, context));
        return new(
            steps.Uri!,
            steps.Steps[^1],
            on.On,
            saved: () => HasSaved(path, stored, context),
            TurnsOnBriefly(context) is ProfilePreferenceSetting by ? by.OffAgain(path, context) : null);
    }

    /// <summary>Null also when a policy controls that setting, because settle never works around one.</summary>
    public sealed override Setting? TurnsOnBriefly(SettingContext context) =>
        GreyedOutBy is { } by && ChromiumBrowser.HasSaved(() => by.Read(context).Stored == BoolValue.False && by.ReadPolicy(context) is null) ? by : null;

    /// <summary>The switch of a setting that is off, for turning it on for a moment.</summary>
    SyncedSwitch OffAgain(string path, SettingContext context)
    {
        var steps = ManualSteps.For(this, BoolValue.False);
        return new(steps.Uri!, steps.Steps[^1], on: false, saved: () => HasSaved(path, BoolValue.False, context));
    }

    /// <summary>
    /// Makes sure that the setting that was on for a moment is off again. If its switch failed, settle turns it off in the file,
    /// which lasts, because it does not sync.
    /// </summary>
    /// <param name="turned">This setting's switch, after the browser has closed.</param>
    internal void EnsureOffAgain(SettingContext context, SyncedSwitch turned)
    {
        if (turned.GreyedOutBy is not { } off || (off.Error is null && off.Saved()))
            return;
        try
        {
            Browser.WhileClosed(context, () => GreyedOutBy!.Edit(Browser.PreferencesPath(context), BoolValue.False, context));
        }
        catch (Exception e) when (e is ByHandException || Engine.IsStorageError(e))
        {
            context.LeftOn[GreyedOutBy!] = e;
        }
    }

    bool HasSaved(string path, Value? stored, SettingContext context) => ChromiumBrowser.HasSaved(() => Read(path, context).Stored == stored);

    void Edit(string path, Value? stored, SettingContext context)
    {
        var text = context.Env.ReadAllText(path);
        string[] owner = HasAccountValue(ChromiumBrowser.ReadObject(path, context), path) ? [AccountValues] : [];
        foreach (var preference in (Preference[])[.. Mirrors, Preference])
            text = stored is null ? preference.Remove(text, owner)
                : preference.Set(text, preference == Preference ? ToStored(stored) : ToMirror(preference, stored), owner);
        context.Env.WriteAllTextAtomically(path, text);
    }

    public override WritePath WritePathTo(SettingContext context, Value? stored) =>
        !SyncUndoesEdits(Preferences(context, out var path), path) ? WritePath.Direct : HasSettingsSwitch ? WritePath.Uia : WritePath.Manual;

    public sealed override bool WouldSync(SettingContext context) => WouldSync(Preferences(context, out var path), path);

    /// <summary>A removed value would come back from the server, so where the setting syncs, absent becomes what it means.</summary>
    public sealed override Value? Restorable(SettingContext context, Value? original) =>
        original ?? (WouldSync(Preferences(context, out var path), path) ? Missing : null);

    JsonElement Preferences(SettingContext context, out string path) =>
        ChromiumBrowser.ReadObject(path = Browser.PreferencesPath(context), context);

    /// <summary>Whether the browser would replace an edited value with the server's at its next launch.</summary>
    protected bool SyncUndoesEdits(SettingContext context) => SyncUndoesEdits(Preferences(context, out var path), path);

    bool WouldSync(JsonElement preferences, string path) => Syncs && (HasAccountValue(preferences, path) || SyncUndoesEdits(preferences, path));

    /// <summary>Whether the browser would replace an edited value with the server's at its next launch.</summary>
    bool SyncUndoesEdits(JsonElement preferences, string path) =>
        Syncs && !Browser.KeepsAccountValues && !HasAccountValue(preferences, path) && ChromiumBrowser.SyncsSettings(preferences);

    /// <summary>
    /// Whether an account value is in effect. The browsers ignore one left over from before a sign-out, and keep none for a preference
    /// that does not sync.
    /// </summary>
    bool HasAccountValue(JsonElement preferences, string path) =>
        Syncs && ChromiumBrowser.IsSignedIn(preferences)
        && preferences.TryGetProperty(AccountValues, out var values) && values.ValueKind == JsonValueKind.Object
        && Preference.TryGet(values, $"{AccountValues} in {path}", out _);
}

/// <summary>
/// The writes of a browser's profile preferences. Direct ones are made one by one. Those through the UI, while the profile syncs,
/// share one launch of the browser, because sync starts once per launch: settle writes each wanted value into the file while the
/// browser is closed, then opens it once and turns each switch on its page.
/// </summary>
internal sealed class SyncedSwitchBatch(ChromiumBrowser browser) : SettingBatch
{
    public override void Write(SettingContext context, IReadOnlyList<SettingWrite> writes)
    {
        List<(SettingWrite Write, SyncedSwitch Switch)> switches = [];
        foreach (var w in writes)
        {
            if (w.Path == WritePath.Direct)
                w.Attempt(context);
            else
                w.Attempt(context, write: () => switches.Add((w, ((ProfilePreferenceSetting)w.Setting).EditForSwitch(context, w.Stored))));
        }
        if (switches.Count == 0)
            return;
        try
        {
            context.Env.ChromiumUi.SetSynced(browser.ProgramPath(context), browser.LastUsedProfile(context), [.. switches.Select(s => s.Switch)]);
        }
        catch (Exception e) when (e is ByHandException || Engine.IsStorageError(e))
        {
            foreach (var (write, _) in switches)
                write.Fail(e);
            return;
        }
        finally
        {
            foreach (var (write, s) in switches)
                ((ProfilePreferenceSetting)write.Setting).EnsureOffAgain(context, s);
        }
        foreach (var (write, s) in switches)
        {
            if (s.Error is { } error)
                write.Fail(error);
        }
    }
}
