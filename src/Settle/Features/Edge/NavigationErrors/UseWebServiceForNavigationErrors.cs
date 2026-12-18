using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge asks a web service what went wrong when a page fails to load.</summary>
internal sealed class UseWebServiceForNavigationErrors() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.navigationErrors.useWebService";

    protected override Preference Preference { get; } = new("resolve_navigation_errors_use_web_service.enabled");

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "ResolveNavigationErrorsUseWebService");
}
