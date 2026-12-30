using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// What the desktop shows: Windows spotlight's pictures, the user's last picture, or a color. Like Settings, settle does not
/// choose the picture: it goes back to the one at the top of Windows' own list of earlier pictures.
/// </summary>
internal sealed class DesktopBackground : Setting
{
    static readonly TextValue Spotlight = new("spotlight");
    static readonly TextValue Picture = new("picture");
    static readonly TextValue SolidColor = new("solidColor");

    const string Current = @"Software\Microsoft\Windows\CurrentVersion\";
    const string Wallpapers = Current + @"Explorer\Wallpapers";
    const string CloudContent = @"Software\Policies\Microsoft\Windows\CloudContent";

    /// <summary>How many earlier pictures Windows keeps.</summary>
    const int HistoryLength = 5;

    static readonly RegistryValueName SpotlightEnabled = User(Current + @"DesktopSpotlight\Settings", "EnabledState");

    /// <summary>Settings' own record of the choice. It can be missing or old, so settle writes it but does not go by it.</summary>
    static readonly RegistryValueName BackgroundType = User(Wallpapers, "BackgroundType");

    static readonly RegistryValueName PolicyPicture = User(Current + @"Policies\System", "Wallpaper");

    static readonly IReadOnlyList<RegistryPolicy> NoSpotlight =
    [
        RegistryPolicy.When(User(CloudContent, "DisableSpotlightCollectionOnDesktop"), 1, Picture, otherwise: 0),
        RegistryPolicy.When(User(CloudContent, "DisableWindowsSpotlightFeatures"), 1, Picture, otherwise: 0),
    ];

    static readonly RegistryPolicy NoChanging =
        RegistryPolicy.When(User(Current + @"Policies\ActiveDesktop", "NoChangingWallPaper"), 1, Picture, otherwise: 0);

    static RegistryValueName User(string key, string name) => new(RegistryRoot.CurrentUser, key, name);

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "desktop.background";
    public override SettingType Type { get; } = SettingType.Choice("a background", orFalse: false, "spotlight", "picture", "solidColor");

    public override bool IsPresent(SettingContext context) => true;

    public override Reading Read(SettingContext context)
    {
        var value = context.Registry.Read(SpotlightEnabled) switch
        {
            DwordData { Value: 1 } => Spotlight,
            null or DwordData { Value: 0 } => context.Desktop.Shown() switch
            {
                ShownBackground.Picture => Picture,
                ShownBackground.Color => SolidColor,
                _ => throw new SettingReadException(
                    "the desktop shows a slideshow, which settle could not bring back. Choose another background in Settings first."),
            },
            var other => throw new SettingReadException($"{SpotlightEnabled} holds {other}; expected 0 or 1."),
        };
        return new Reading(value, value);
    }

    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        desired == Spotlight && !context.Env.FileExists(context.Desktop.SpotlightPicture)
            ? "this PC does not have Windows spotlight for the desktop, so \"spotlight\" cannot take effect."
            : null;

    /// <summary>The API ignores the policies that grey the choice out in Settings, so settle has to keep to them itself.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context)
    {
        var frozen = RegistryPolicy.Read(context, [NoChanging])?.Because ?? context.Registry.Read(PolicyPicture) switch
        {
            null or StringData { Value: "" } => null,
            StringData => $"{PolicyPicture} is set",
            var other => throw new SettingReadException($"{PolicyPicture} holds {other}; expected a file."),
        };
        if (frozen is not null)
            return new PolicyReading(Read(context).Effective, [], frozen);
        return RegistryPolicy.Read(context, NoSpotlight) is { } prevents ? new PolicyReading(null, [Spotlight], prevents.Because) : null;
    }

    /// <summary>
    /// Changes the state of Windows spotlight before the picture, because Windows adds a picture to its list of earlier ones only
    /// while Windows spotlight is off, and the user's last picture must stay at the top.
    /// </summary>
    public override void Write(SettingContext context, Value? stored)
    {
        if (stored != Spotlight && stored != Picture && stored != SolidColor)
            throw new ArgumentException($"{QualifiedKey} takes {Type.Description}, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        var last = LastPicture(context);
        context.Registry.Write(SpotlightEnabled, new DwordData(stored == Spotlight ? 1u : 0u));
        context.Registry.Write(BackgroundType, new DwordData(stored == Spotlight ? 3u : stored == SolidColor ? 1u : 0u));
        if (stored == SolidColor)
            context.Desktop.ShowColor();
        else
            context.Desktop.ShowPicture(stored == Spotlight ? context.Desktop.SpotlightPicture : last);
    }

    /// <summary>The user's most recent picture that still exists, or null if there is none.</summary>
    static string? LastPicture(SettingContext context) =>
        Enumerable.Range(0, HistoryLength)
            .Select(i => context.Registry.Read(User(Wallpapers, $"BackgroundHistoryPath{i}")))
            .OfType<StringData>()
            .Select(d => d.Value)
            .FirstOrDefault(context.Env.FileExists);
}
