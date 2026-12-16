using System.Text.Json;
using Settle.Chromium;
using Settle.Files;
using Settle.Settings;
using Settle.State;

namespace Settle.Features.Chrome;

/// <summary>
/// Whether the last-used profile has the Google Docs Offline extension, turned on or off. Chrome protects its record of
/// extensions with integrity hashes, so settle reads it, and leaves changing it to Chrome.
/// </summary>
internal sealed class GoogleDocsOffline : Setting
{
    const string Id = "ghbmnnjooekpmoecnnnilnnbdlolhkhi";

    /// <summary>The location Chrome records for an extension that a policy installed.</summary>
    const int InstalledByPolicy = 7;

    static readonly ChromiumBrowser Browser = ChromiumBrowser.Chrome;

    public override FileType FileType => Browser.FileType;
    public override string Key => "profile.extensions.googleDocsOffline";
    public override SettingType Type => SettingType.Boolean;
    public override WritePrecondition WritePrecondition => Browser;

    /// <summary>Removing it takes a few controls in Chrome. Adding it means the Chrome Web Store, a website, which is left to the user.</summary>
    public override WritePath WritePathTo(Value? stored) => stored == BoolValue.False ? WritePath.Uia : WritePath.Manual;

    public override bool Syncs => true;

    public override bool IsPresent(SettingContext context) => Browser.IsInstalled(context);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override StateTarget Target(SettingContext context) => new(FileType, Browser.LastUsedProfile(context));

    public override string DescribeTarget(SettingContext context) => Browser.DescribeLastUsedProfile(context);

    public override Reading Read(SettingContext context)
    {
        var value = ReadLocation(context) is null ? BoolValue.False : BoolValue.True;
        return new Reading(value, value);
    }

    /// <summary>Extensions sync in a signed-in profile. Chrome's finer switches for that are not read, so it may ask for more than it needs to.</summary>
    public override SyncEffect SyncEffect(SettingContext context) =>
        ChromiumBrowser.IsSignedIn(ChromiumBrowser.ReadObject(Browser.PreferencesPath(context), context))
            ? Settings.SyncEffect.Spreads
            : Settings.SyncEffect.None;

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored != BoolValue.False)
            throw new ArgumentException($"settle cannot write {stored} to {QualifiedKey}.", nameof(stored));
        var steps = ManualSteps.For(this, stored);
        var preferences = Browser.SecurePreferencesPath(context); // found now, because a running Chrome replaces the files that say where it is
        context.Env.ChromiumUi.RemoveExtension(
            Browser.ProgramPath(context), Browser.LastUsedProfile(context), steps.Uri!, steps.AutomationId!, Removed);

        bool Removed()
        {
            try
            {
                return ReadLocation(preferences, context) is null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SettingReadException)
            {
                return false; // Chrome is replacing the file.
            }
        }
    }

    public override PolicyReading? ReadPolicy(SettingContext context) =>
        ReadLocation(context) == InstalledByPolicy
            ? new PolicyReading(BoolValue.True, [], "ExtensionInstallForcelist or ExtensionSettings installs the extension")
            : null;

    /// <summary>Where Chrome got the extension, or null if it is not installed. Chrome keeps an empty entry for a removed one.</summary>
    static int? ReadLocation(SettingContext context) => ReadLocation(Browser.SecurePreferencesPath(context), context);

    static int? ReadLocation(string path, SettingContext context)
    {
        var entry = ChromiumBrowser.ReadObject(path, context);
        foreach (var name in (string[])["extensions", "settings", Id])
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new SettingReadException($"{path} does not hold its extensions where settle expects them.");
            if (!entry.TryGetProperty(name, out entry))
                return null;
        }
        if (entry.ValueKind == JsonValueKind.Object)
        {
            if (!entry.EnumerateObject().Any())
                return null;
            if (entry.TryGetProperty("location", out var location) && location.ValueKind == JsonValueKind.Number && location.TryGetInt32(out var number))
                return number;
        }
        throw new SettingReadException(
            $"extensions.settings.{Id} in {path} is neither an installed extension nor an empty entry.");
    }
}
