using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// One date or time format that new accounts start with, the other half of Control Panel's Copy settings. Windows creates
/// an account's hive as a copy of the Default profile's, so settle loads that hive and writes it as it writes the system
/// accounts' hives. Accounts that exist already keep their own formats.
/// </summary>
internal sealed class NewUserRegionalFormat(RegionalFormatStorage storage) : Setting
{
    /// <summary>The key under HKU that settle loads the Default profile's hive as, only while it reads or writes it.</summary>
    public const string Mount = "settle.DefaultProfile";

    public static IReadOnlyList<Setting> Settings { get; } = [.. RegionalFormatStorage.All.Select(s => new NewUserRegionalFormat(s))];

    public override FileType FileType => FileType.WindowsMachine;
    public override string Key => $"newUserAccounts.regionalFormat.{storage.Key}";
    public override SettingType Type => storage.Type;

    /// <summary>Every PC has a Default profile.</summary>
    public override bool IsPresent(SettingContext context) => true;

    /// <summary>A clean install's Default profile has no formats of its own, so new accounts use their locale's.</summary>
    public override Reading Read(SettingContext context)
    {
        using var hive = Load(context);
        return storage.ReadFrom(context, Mount);
    }

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is not (null or TextValue))
            throw new ArgumentException($"{QualifiedKey} takes text, not {stored}.", nameof(stored));
        using var hive = Load(context);
        storage.WriteTo(context, Mount, stored);
    }

    static IDisposable Load(SettingContext context) =>
        context.Registry.LoadHive(Path.Combine(context.Env.DefaultProfileFolder(), "NTUSER.DAT"), Mount);
}
