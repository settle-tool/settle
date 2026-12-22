using System.Text.Json;
using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>
/// Whether and how Edge's new tab page shows its feed of news and ads. The page goes by the feed's own preference only in the custom
/// layout; its other layouts each show the feed their own way. So settle reads the layout first, and writes the custom one along
/// with the feed.
/// </summary>
internal sealed class Feed() : ProfilePreferenceSetting(ChromiumBrowser.Edge)
{
    static readonly TextValue Compact = new("compact");
    static readonly TextValue Expanded = new("expanded");
    static readonly Preference Layout = new("ntp.layout_mode");
    const string Custom = "3";

    static readonly (string Stored, Value Value)[] Values = [("off", BoolValue.False), ("peek", Compact), ("always", Expanded)];

    public override string Key => "profile.newTabPage.feed";

    public override SettingType Type { get; } = SettingType.Choice("a way to show the feed", orFalse: true, "compact", "expanded");

    protected override Preference Preference { get; } = new("ntp.news_feed_display");

    protected override IReadOnlyList<Preference> Mirrors { get; } = [Layout];

    protected override Value Missing => Compact;

    public override bool Syncs => true;

    protected override bool HasSettingsSwitch => false;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    protected override Value? ReadStored(JsonElement owner, string file)
    {
        if (!Layout.TryGet(owner, file, out var layout))
            return null;
        return layout.GetRawText() switch
        {
            "0" => BoolValue.False,
            "1" => Compact,
            "2" => Expanded,
            Custom => base.ReadStored(owner, file) ?? throw Unknown("missing", file),
            var other => throw new SettingReadException($"{Layout} in {file} is {other}; expected 0, 1, 2, or 3."),
        };
    }

    protected override Value FromStored(JsonElement stored, string file) =>
        Values.FirstOrDefault(v => stored.ValueKind == JsonValueKind.String && stored.ValueEquals(v.Stored)).Value
        ?? throw Unknown(stored.GetRawText(), file);

    SettingReadException Unknown(string found, string file) => new($"{Preference} in {file} is {found}; expected \"off\", \"peek\", or \"always\".");

    protected override string ToStored(Value value) => $"\"{Values.First(v => v.Value == value).Stored}\"";

    protected override string ToMirror(Preference mirror, Value value) => Custom;

    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser.ReadBoolPolicy(context, "NewTabPageContentEnabled", onlyForcesOff: true);
}
