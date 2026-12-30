using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>What Start shows. Its host notices a change at once, except to its placeholders and the view of all apps.</summary>
internal static class Start
{
    internal const string ExplorerPolicy = @"Software\Policies\Microsoft\Windows\Explorer";

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new RegistryToggle(
            FileType.WindowsUser,
            "start.recentlyAddedApps",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", "ShowRecentList"),
            whenMissing: true,
            RegistryPolicy.When(new(RegistryRoot.LocalMachine, ExplorerPolicy, "HideRecentlyAddedApps"), 1, BoolValue.False, otherwise: 0),
            RegistryPolicy.When(new(RegistryRoot.CurrentUser, ExplorerPolicy, "HideRecentlyAddedApps"), 1, BoolValue.False, otherwise: 0)),
        new RegistryToggle(
            FileType.WindowsUser,
            "ads.start",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations"),
            whenMissing: true),
        new RegistryToggle(
            FileType.WindowsUser,
            "start.recent",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", "ShowRecentSection"),
            whenMissing: true)
        {
            Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Start_LayoutOptions_Recent",
        },
        new RegistryToggle(
            FileType.WindowsUser,
            "start.accountNotifications",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_AccountNotifications"),
            whenMissing: true,
            RegistryPolicy.When(
                new(RegistryRoot.CurrentUser, @"Software\Policies\Microsoft\Windows\CurrentVersion\AccountNotifications", "DisableAccountNotifications"),
                1,
                BoolValue.False,
                otherwise: 0))
        {
            Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Start_AccountNotifications",
        },
        new AllAppsView(),
        new StartPlaceholders(),
    ];
}

/// <summary>
/// How Start lists all apps. Start stores the view's position in its menu and reads it only when its host starts, so settle ends
/// the host, which Explorer starts again.
/// </summary>
internal sealed class AllAppsView : RegistrySetting
{
    /// <summary>Windows registers this switch with the Start menu that has the choice; earlier ones have only a list.</summary>
    const string Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Start_LayoutOptions_All";

    static readonly TextValue Category = new("category");
    static readonly TextValue Grid = new("grid");
    static readonly TextValue List = new("list");

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "start.allAppsView";
    public override SettingType Type { get; } = SettingType.Choice("a way to list all apps", orFalse: false, "category", "grid", "list");

    public override bool IsPresent(SettingContext context) => context.Registry.KeyExists(RegistryRoot.LocalMachine, Registration);

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
        [new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", "AllAppsViewMode")];

    protected override IReadOnlyList<Form> Forms { get; } =
        [new(Category, new DwordData(0)), new(Grid, new DwordData(1)), new(List, new DwordData(2))];

    protected override Value WhenMissing => Category;

    /// <summary>
    /// Hiding the category view moves the others up in the menu, so the stored number means another view. Fail safe: settle neither
    /// reads nor writes the choice then.
    /// </summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        RegistryPolicy.Read(context, HideCategoryView) is { } policy ? policy with { Forces = null, Prevents = [Category, Grid, List] } : null;

    /// <summary>The policies, when on. The value they force stands for the whole choice; see <see cref="ReadPolicy"/>.</summary>
    static readonly IReadOnlyList<RegistryPolicy> HideCategoryView =
    [
        .. ((RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser]).Select(root =>
            RegistryPolicy.When(new(root, Start.ExplorerPolicy, "HideCategoryView"), 1, Grid, otherwise: 0)),
    ];

    public override void Write(SettingContext context, Value? stored)
    {
        base.Write(context, stored);
        context.Env.Programs.End(StartPlaceholders.Host);
    }
}

/// <summary>
/// Whether Start shows the pins Windows adds during setup for promoted apps that are not installed. The pins stay in Start's
/// layout, and a collection that Windows downloads into CloudStore decides which of them Start shows; Start's host reads it when
/// it starts. Deleting the collection hides them all, and Windows leaves an empty one in its place. Only Windows can fill it again.
/// </summary>
internal sealed class StartPlaceholders : Setting
{
    const string Cache = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\Cache\DefaultAccount";

    /// <summary>The collection's key name, after a prefix that differs between PCs.</summary>
    const string Collection = "$$windows.data.placeholdertilecollection";

    const string HostPackage = "Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy";

    /// <summary>Start's host, which Explorer starts again when it ends, up to five times a session, and opening Start starts after that.</summary>
    internal static readonly string Host = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SystemApps", HostPackage, "StartMenuExperienceHost.exe");

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "ads.startPins";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => context.Env.PackageInstalled(HostPackage);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>True while any collection names an app. An empty collection, or none, is false.</summary>
    public override Reading Read(SettingContext context)
    {
        var value = Collections(context).Any(c => NamesApps(context, c)) ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        desired == BoolValue.True
            ? "is false, and only Windows can bring back Start's pins for apps that are not installed, when it downloads them again, "
                + "so true cannot take effect."
            : null;

    /// <summary>Deletes every collection, then ends Start's host, which reads them again when it starts.</summary>
    public override void Write(SettingContext context, Value? stored)
    {
        if (stored != BoolValue.False)
            throw new ArgumentException($"settle can only change {QualifiedKey} to false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        foreach (var collection in Collections(context))
            context.Registry.DeleteKey(RegistryRoot.CurrentUser, collection.Key);
        context.Env.Programs.End(Host);
    }

    static List<RegistryValueName> Collections(SettingContext context) =>
        [.. context.Registry.SubKeyNames(RegistryRoot.CurrentUser, Cache)
            .Where(name => name.EndsWith(Collection, StringComparison.OrdinalIgnoreCase))
            .Select(name => new RegistryValueName(RegistryRoot.CurrentUser, $@"{Cache}\{name}\Current", "Data"))];

    static bool NamesApps(SettingContext context, RegistryValueName collection) => context.Registry.Read(collection) switch
    {
        null => false,
        BinaryData { Value: var data } => (Count(data)
            ?? throw new SettingReadException($"{collection} holds {data.Length} bytes that settle does not recognize as Start's placeholders.")) > 0,
        var other => throw new SettingReadException($"{collection} holds {other}; expected binary data."),
    };

    /// <summary>
    /// How many apps a collection names, or null if it is not as Windows writes it: a 20-byte header ending in "CB" and version 1,
    /// for Bond's compact binary format, then a struct that is either empty or starts with field 0, a map from each pin's ID, as
    /// text, to a struct, with the map's length.
    /// </summary>
    static ulong? Count(byte[] data)
    {
        if (data.Length < 21 || !data.AsSpan(16, 4).SequenceEqual(CompactBinary))
            return null;
        var payload = data.AsSpan(20);
        if (payload is [Stop])
            return 0;
        if (payload is not [MapField, WString, Struct, .. var length])
            return null;
        ulong count = 0;
        for (var i = 0; i < Math.Min(length.Length, 10); i++)
        {
            count |= (ulong)(length[i] & 0x7F) << (7 * i);
            if ((length[i] & 0x80) == 0)
                return count;
        }
        return null;
    }

    static ReadOnlySpan<byte> CompactBinary => "CB\u0001\0"u8;

    const byte Stop = 0, Struct = 10, WString = 18;

    /// <summary>Field 0, a map.</summary>
    const byte MapField = 13;
}
