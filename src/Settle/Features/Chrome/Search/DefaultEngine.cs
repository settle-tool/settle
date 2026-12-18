using System.Text.Json;
using Settle.Chromium;
using Settle.Files;
using Settle.Settings;
using Settle.State;

namespace Settle.Features.Chrome;

/// <summary>
/// The search engine Chrome uses in the address bar. Chrome protects its record of the choice with an integrity hash, and its
/// dialog does not respond to UI Automation, so settle reads the choice and leaves changing it to the user.
/// </summary>
internal sealed class DefaultEngine : Setting
{
    static readonly ChromiumBrowser Browser = ChromiumBrowser.Chrome;

    /// <summary>The engines settle knows, by the ID Chrome gives each in its built-in list.</summary>
    static readonly (int PrepopulateId, string Name)[] Engines =
        [(1, "google"), (2, "yahoo"), (3, "bing"), (15, "yandex"), (92, "duckDuckGo")];

    /// <summary>China, as Chrome encodes a country from its two letters.</summary>
    const int China = ('C' << 8) | 'N';

    public override FileType FileType => Browser.FileType;
    public override string Key => "profile.search.defaultEngine";
    public override SettingType Type { get; } = SettingType.Choice("a search engine", orFalse: false, [.. Engines.Select(e => e.Name)]);

    public override WritePath WritePathTo(SettingContext context, Value? stored) => WritePath.Manual;

    public override bool IsPresent(SettingContext context) => Browser.IsInstalled(context);

    public override StateTarget Target(SettingContext context) => new(FileType, Browser.LastUsedProfile(context));

    public override string DescribeTarget(SettingContext context) => Browser.DescribeLastUsedProfile(context);

    public override Reading Read(SettingContext context)
    {
        var path = Browser.SecurePreferencesPath(context);
        var value = Chosen(path, context) ?? Fallback(context);
        return new Reading(value, value);
    }

    /// <summary>The engine Chrome records as chosen, or null if it records none.</summary>
    static TextValue? Chosen(string path, SettingContext context)
    {
        if (!context.Env.FileExists(path)
            || !new Preference("default_search_provider_data.template_url_data").TryGet(ChromiumBrowser.ReadObject(path, context), path, out var engine))
            return null;
        if (engine.ValueKind == JsonValueKind.Object)
        {
            if (engine.TryGetProperty("prepopulate_id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number)
                && Engines.FirstOrDefault(e => e.PrepopulateId == number).Name is { } name)
                return new TextValue(name);
            if ((!engine.TryGetProperty("prepopulate_id", out id) || id.ValueKind == JsonValueKind.Number)
                && engine.TryGetProperty("short_name", out var shortName) && shortName.ValueKind == JsonValueKind.String)
                return new TextValue(shortName.GetString()!); // never one of the file's values, so check reports it by name
        }
        throw new SettingReadException($"default_search_provider_data.template_url_data in {path} is not an engine settle understands.");
    }

    /// <summary>Without a choice, Chrome uses Google wherever its list of engines for the country has it, which is everywhere but China.</summary>
    static TextValue Fallback(SettingContext context)
    {
        var path = Browser.PreferencesPath(context);
        return ChromiumBrowser.ReadObject(path, context).TryGetProperty("countryid_at_install", out var country)
            && country.ValueKind == JsonValueKind.Number && country.TryGetInt32(out var id) && id == China
                ? new TextValue("Baidu")
                : new TextValue("google");
    }

    /// <summary>
    /// The default search policies replace the choice, but Chrome ignores them on a PC that its organization does not manage, which
    /// settle cannot tell. Fail safe: either way, the user's choice may not be what applies.
    /// </summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser.ReadNumberPolicy(context, "DefaultSearchProviderEnabled", [(0, BoolValue.False), (1, BoolValue.True)]) is { } policy
            ? policy with { Forces = null, Prevents = [.. Engines.Select(e => new TextValue(e.Name))] }
            : null;

    public override void Write(SettingContext context, Value? stored) =>
        throw new InvalidOperationException($"settle cannot write {QualifiedKey}.");
}
