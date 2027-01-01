using Settle.Chromium;
using Settle.Files;
using Settle.Settings;
using Settle.State;

namespace Settle.Features.Chromium;

/// <summary>
/// The search engine the browser uses in the address bar. The browser protects its record of the choice with an integrity hash, so
/// settle reads the choice and leaves changing it to the user. Chrome's dialog does not respond to UI Automation; Edge's menu does,
/// but settle does not use it.
/// </summary>
internal sealed class DefaultEngine(ChromiumBrowser browser) : Setting
{
    readonly IReadOnlyList<(string Id, int PrepopulateId)> engines = SearchEngines.BuiltInto(browser);

    public override FileType FileType => browser.FileType;
    public override string Key => "profile.search.defaultEngine";
    public override SettingType Type => SettingType.Choice("a search engine", orFalse: false, [.. engines.Select(e => e.Id)]);

    public override WritePath WritePathTo(SettingContext context, Value? stored) => WritePath.Manual;

    public override bool IsPresent(SettingContext context) => browser.IsInstalled(context);

    public override StateTarget Target(SettingContext context) => new(FileType, browser.LastUsedProfile(context));

    public override string DescribeTarget(SettingContext context) => browser.DescribeLastUsedProfile(context);

    public override Reading Read(SettingContext context)
    {
        var (prepopulateId, name) = browser.DefaultSearchEngine(context);
        // An engine settle does not know is never one of the file's values, so check reports it by name. The user names the engines
        // they add, and can give one the same name as a value.
        var value = new TextValue(
            engines.FirstOrDefault(e => e.PrepopulateId == prepopulateId).Id ?? (Type.Accepts(name) ? $"{name} (not built in)" : name));
        return new Reading(value, value);
    }

    /// <summary>
    /// The default search policies replace the choice, but the browser ignores them on a PC that its organization does not manage,
    /// which settle cannot tell. Fail safe: either way, the user's choice may not be what applies.
    /// </summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        browser.ReadNumberPolicy(context, "DefaultSearchProviderEnabled", [(0, BoolValue.False), (1, BoolValue.True)]) is { } policy
            ? policy with { Forces = null, Prevents = [.. engines.Select(e => new TextValue(e.Id))] }
            : null;

    public override void Write(SettingContext context, Value? stored) =>
        throw new InvalidOperationException($"settle cannot write {QualifiedKey}.");
}
