using Settle.Chromium;
using Settle.Files;
using Settle.Settings;
using Settle.State;

namespace Settle.Features.Chromium;

/// <summary>The built-in search engines settle knows, by the ID each has in the browser's built-in list.</summary>
internal static class SearchEngines
{
    public static IReadOnlyList<(string Id, int PrepopulateId)> BuiltInto(ChromiumBrowser browser) => browser == ChromiumBrowser.Edge
        ? [("google", 3), ("yahoo", 2), ("bing", 1), ("yandex", 15), ("duckDuckGo", 92)]
        : [("google", 1), ("yahoo", 2), ("bing", 3), ("yandex", 15), ("duckDuckGo", 92), ("ecosia", 101), ("brave", 109)];

    public static IReadOnlyList<Setting> For(ChromiumBrowser browser) =>
        [.. BuiltInto(browser).Select(e => new SearchEngine(browser, e.Id, e.PrepopulateId))];
}

/// <summary>
/// Whether a profile has one of the browser's built-in search engines: whether a row of the keywords table in its Web Data
/// database has the engine's ID. settle deletes the rows for false. It cannot add one back, because each row holds a hash that
/// the browser checks, so for true it has the browser add every missing built-in engine at its next launch, as an update that
/// changes the browser's list does. The browser adds the default engine back at once, so settle never deletes it.
/// </summary>
/// <param name="prepopulateId">The engine's ID in the browser's built-in list.</param>
internal sealed class SearchEngine(ChromiumBrowser browser, string id, int prepopulateId) : Setting
{
    public override FileType FileType => browser.FileType;
    public override string Key => $"profile.search.engines.{id}";
    public override SettingType Type => SettingType.Boolean;
    public override WritePrecondition WritePrecondition => browser;

    public override bool IsPresent(SettingContext context) => browser.IsInstalled(context);

    public override StateTarget Target(SettingContext context) => new(FileType, browser.LastUsedProfile(context));

    public override string DescribeTarget(SettingContext context) => browser.DescribeLastUsedProfile(context);

    /// <summary>Search engines sync with the browser's settings, apart from its preferences.</summary>
    public override bool Syncs => true;

    public override bool WouldSync(SettingContext context) =>
        ChromiumBrowser.SyncsSettings(ChromiumBrowser.ReadObject(browser.PreferencesPath(context), context));

    public override Reading Read(SettingContext context)
    {
        var value = context.Env.SearchEngines.BuiltIns(browser.WebDataPath(context)).Contains(prepopulateId) ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    /// <summary>
    /// Which engines the browser offers depends on the country, and one it does not offer would never come. Asking it takes seconds,
    /// so settle asks only for a wanted engine that is missing.
    /// </summary>
    public override string? Unsatisfiable(SettingContext context, Value desired)
    {
        if (desired == BoolValue.False)
        {
            return IsDefault(context)
                ? $"\"{id}\" is the default search engine, so false cannot take effect. Choose another default search engine in {browser.Name}, then run settle again."
                : null;
        }
        return Offered(context)?.Contains(prepopulateId) == false
            ? $"{browser.Name} does not offer this engine in your country, so true cannot take effect."
            : null;
    }

    public override string? ToFinish(SettingContext context, Value? stored) =>
        stored != BoolValue.True ? null
        : $"start {browser.Name} to finish changing this to true."
            + (Offered(context) is null ? $" {browser.Name} adds the engine only if it offers it in your country." : "");

    /// <summary>The IDs of the engines the browser offers in the profile's country, or null if settle cannot tell. Asks once per run.</summary>
    IReadOnlySet<int>? Offered(SettingContext context)
    {
        if (!context.OfferedEngines.TryGetValue(browser, out var offered))
        {
            offered = browser.Program(context) is { } program && context.Env.SearchEngines.Country(browser.WebDataPath(context)) is { } country
                ? context.Env.HiddenBrowser.BuiltInEngines(browser, program, country)
                : null;
            context.OfferedEngines.Add(browser, offered);
        }
        return offered;
    }

    bool IsDefault(SettingContext context) => browser.DefaultSearchEngine(context).PrepopulateId == prepopulateId;

    public override void Write(SettingContext context, Value? stored)
    {
        var path = browser.WebDataPath(context);
        switch (stored)
        {
            case BoolValue { On: true }:
                context.Env.SearchEngines.AddMissingAtNextLaunch(path);
                break;
            case BoolValue when IsDefault(context):
                throw new ByHandException("it is the default search engine");
            case BoolValue:
                context.Env.SearchEngines.Delete(path, prepopulateId);
                break;
            default:
                throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        }
    }
}
