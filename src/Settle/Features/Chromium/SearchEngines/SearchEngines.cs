using Settle.Chromium;
using Settle.Files;
using Settle.Settings;
using Settle.State;

namespace Settle.Features.Chromium;

/// <summary>The built-in search engines settle knows, by the ID each has in the browser's built-in list.</summary>
internal static class SearchEngines
{
    public static IReadOnlyList<Setting> For(ChromiumBrowser browser) =>
    [
        new SearchEngine(browser, "google", browser == ChromiumBrowser.Edge ? 3 : 1),
        new SearchEngine(browser, "yahoo", 2),
        new SearchEngine(browser, "bing", browser == ChromiumBrowser.Edge ? 1 : 3),
        new SearchEngine(browser, "yandex", 15),
        new SearchEngine(browser, "duckDuckGo", 92),
    ];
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

    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        desired == BoolValue.False && IsDefault(context)
            ? $"\"{id}\" is the default search engine, so false cannot take effect. Choose another default search engine in {browser.Name}, then run settle again."
            : null;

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
