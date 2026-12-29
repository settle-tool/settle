using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// What the two lock screen settings share. Windows' own Settings code runs in the user's process and copies two of the
/// values to a key of the sign-in screen, which the account may write. Nothing copies them after a direct write, so settle does.
/// </summary>
internal static class LockScreen
{
    internal const string Personalization = @"SOFTWARE\Policies\Microsoft\Windows\Personalization";

    internal static RegistryValueName ContentDelivery(string name) =>
        new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", name);

    /// <summary>Writes a value of the content delivery manager's key and its copy. The copy comes first, because it is the one that may be denied.</summary>
    internal static void WriteWithCopy(SettingContext context, string name, uint data)
    {
        var key = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI\Creative\{context.Env.GetUserSid()}";
        context.Registry.Write(new(RegistryRoot.LocalMachine, key, name), new DwordData(data));
        context.Registry.Write(ContentDelivery(name), new DwordData(data));
    }

    /// <summary>Policies of the account that turn off Windows spotlight on the lock screen, by forcing <paramref name="value"/>.</summary>
    internal static IReadOnlyList<RegistryPolicy> NoSpotlight(Value value) =>
    [
        RegistryPolicy.When(CloudContent("DisableWindowsSpotlightFeatures"), 1, value, otherwise: 0),
        RegistryPolicy.When(CloudContent("ConfigureWindowsSpotlight"), 2, value, otherwise: 1),
    ];

    internal static RegistryPolicy Machine(string name, Value value) =>
        RegistryPolicy.When(new(RegistryRoot.LocalMachine, Personalization, name), 1, value, otherwise: 0);

    /// <summary>The policy that shows its own picture, if one is set.</summary>
    internal static string? PolicyPicture(SettingContext context)
    {
        var name = new RegistryValueName(RegistryRoot.LocalMachine, Personalization, "LockScreenImage");
        return context.Registry.Read(name) switch
        {
            null or StringData { Value: "" } => null,
            StringData => $"{name} is set",
            var other => throw new SettingReadException($"{name} holds {other}; expected a file."),
        };
    }

    static RegistryValueName CloudContent(string name) => new(RegistryRoot.CurrentUser, @"Software\Policies\Microsoft\Windows\CloudContent", name);
}

/// <summary>What the lock screen shows behind the time: Windows spotlight's pictures, the user's picture, or a slideshow of the user's folders.</summary>
internal sealed class LockScreenBackground : Setting
{
    internal static readonly TextValue Spotlight = new("spotlight");
    static readonly TextValue Picture = new("picture");
    static readonly TextValue Slideshow = new("slideshow");

    const string Rotating = "RotatingLockScreenEnabled";
    const string LockScreenKey = @"Software\Microsoft\Windows\CurrentVersion\Lock Screen";

    static readonly RegistryValueName SlideshowEnabled = new(RegistryRoot.CurrentUser, LockScreenKey, "SlideshowEnabled");
    static readonly RegistryValueName FoldersChosen = new(RegistryRoot.CurrentUser, LockScreenKey, "SlideshowSourceDirectoriesSet");
    static readonly RegistryValueName LockWhenIdle = new(RegistryRoot.CurrentUser, @"Control Panel\Desktop", "LockScreenAutoLockActive");
    static readonly RegistryValueName LockDelay = new(RegistryRoot.CurrentUser, @"Control Panel\Desktop", "DelayLockInterval");

    /// <summary>Policies under which Settings greys the choice out, so the user's current one stays.</summary>
    static readonly IReadOnlyList<RegistryPolicy> Freezing =
        [LockScreen.Machine("NoChangingLockScreen", Picture), LockScreen.Machine("NoLockScreen", Picture)];

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "lockScreen.background";
    public override SettingType Type { get; } = SettingType.Choice("a background", orFalse: false, "spotlight", "picture", "slideshow");

    public override bool IsPresent(SettingContext context) => true;

    /// <summary>A slideshow wins over Windows spotlight. Where neither is on, the picture shows.</summary>
    public override Reading Read(SettingContext context)
    {
        var rotating = LockScreen.ContentDelivery(Rotating);
        var value = (context.Registry.Read(rotating), context.Registry.Read(SlideshowEnabled)) switch
        {
            (DwordData { Value: 0 or 1 }, DwordData { Value: 1 }) => Slideshow,
            (DwordData { Value: 1 }, null or DwordData { Value: 0 }) => Spotlight,
            (DwordData { Value: 0 }, null or DwordData { Value: 0 }) => Picture,
            var (r, s) => throw new SettingReadException(
                $"{rotating} holds {r?.ToString() ?? "nothing"}, and {SlideshowEnabled} holds {s?.ToString() ?? "nothing"}, which settle does not recognize."),
        };
        return new Reading(value, value);
    }

    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        desired == Slideshow && context.Registry.Read(FoldersChosen) is not DwordData { Value: 1 }
            ? "has no folders for a slideshow yet, and settle does not choose them; choose Slideshow in Settings once."
            : null;

    public override PolicyReading? ReadPolicy(SettingContext context)
    {
        if (RegistryPolicy.Read(context, Freezing) is { } frozen)
            return new PolicyReading(Read(context).Effective, [], frozen.Because);
        var prevents = new List<Value>();
        var because = new List<string>();
        Prevent(RegistryPolicy.Read(context, LockScreen.NoSpotlight(Picture))?.Because, Spotlight);
        Prevent(RegistryPolicy.Read(context, [LockScreen.Machine("NoLockScreenSlideshow", Picture)])?.Because, Slideshow);
        Prevent(LockScreen.PolicyPicture(context), Spotlight, Slideshow);
        return prevents.Count == 0 ? null : new PolicyReading(null, [.. prevents.Distinct()], string.Join("; ", because));

        void Prevent(string? reason, params Value[] values)
        {
            if (reason is null)
                return;
            prevents.AddRange(values);
            because.Add(reason);
        }
    }

    /// <summary>Writes what Settings writes. Choosing a slideshow also makes an idle PC lock, and leaving it undoes that.</summary>
    public override void Write(SettingContext context, Value? stored)
    {
        if (stored != Spotlight && stored != Picture && stored != Slideshow)
            throw new ArgumentException($"{QualifiedKey} takes {Type.Description}, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        var wasSlideshow = context.Registry.Read(SlideshowEnabled) is DwordData { Value: 1 };
        LockScreen.WriteWithCopy(context, Rotating, stored == Spotlight ? 1u : 0u);
        context.Registry.Write(SlideshowEnabled, new DwordData(stored == Slideshow ? 1u : 0u));
        if (stored == Slideshow)
        {
            context.Registry.Write(LockWhenIdle, new StringData("1"));
            context.Registry.Write(LockDelay, new DwordData(0));
        }
        else if (wasSlideshow)
        {
            context.Registry.Write(LockWhenIdle, new StringData("0"));
            context.Registry.Delete(LockDelay);
        }
    }
}

/// <summary>Whether the lock screen shows facts, tips, and promotions over the user's picture or slideshow.</summary>
internal sealed class LockScreenAds : RegistrySetting
{
    const string Overlay = "RotatingLockScreenOverlayEnabled";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "ads.lockScreen";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => true;

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
        [LockScreen.ContentDelivery(Overlay), LockScreen.ContentDelivery("SubscribedContent-338387Enabled")];

    /// <summary>A new account stores only the first value.</summary>
    protected override IReadOnlyList<Form> Forms { get; } =
    [
        new(BoolValue.True, new DwordData(1), new DwordData(1)),
        new(BoolValue.False, new DwordData(0), new DwordData(0)),
        new(BoolValue.True, new DwordData(1), null),
    ];

    /// <summary>Unused: Windows gives every account the first value, so settle does not guess without it.</summary>
    protected override Value WhenMissing => BoolValue.True;

    public override Reading Read(SettingContext context) => base.Read(context) is { Stored: not null } reading
        ? reading
        : throw new SettingReadException($"{Locations[0]} is absent, and settle does not know what applies then.");

    protected override IReadOnlyList<RegistryPolicy> Policies { get; } =
    [
        .. LockScreen.NoSpotlight(BoolValue.False),
        LockScreen.Machine("LockScreenOverlaysDisabled", BoolValue.False),
        LockScreen.Machine("NoLockScreen", BoolValue.False),
    ];

    public override PolicyReading? ReadPolicy(SettingContext context) =>
        base.ReadPolicy(context) ?? (LockScreen.PolicyPicture(context) is { } because ? new PolicyReading(BoolValue.False, [], because) : null);

    public override string? Invalid(SettingEntry entry, IReadOnlyList<SettingEntry> file) =>
        entry.Desired == BoolValue.False && file.Any(e => e.Setting is LockScreenBackground && e.Desired == LockScreenBackground.Spotlight)
            ? $"'{Key}' is false, but 'lockScreen.background' is \"spotlight\", and Windows spotlight always shows them. Choose another background, or leave '{Key}' out."
            : null;

    public override void Write(SettingContext context, Value? stored)
    {
        LockScreen.WriteWithCopy(context, Overlay, stored == BoolValue.True ? 1u : 0u);
        base.Write(context, stored);
    }
}
