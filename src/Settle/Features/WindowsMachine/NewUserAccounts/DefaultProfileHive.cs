using Settle.Settings;

namespace Settle.Features.WindowsMachine;

/// <summary>The Default profile's hive, which Windows copies for each new account.</summary>
internal static class DefaultProfileHive
{
    /// <summary>The key under HKU that settle loads the hive as, only while it reads or writes it.</summary>
    public const string Mount = "settle.DefaultProfile";

    /// <summary>Loads the hive until the result is disposed.</summary>
    public static IDisposable Load(SettingContext context) =>
        context.Registry.LoadHive(Path.Combine(context.Env.DefaultProfileFolder(), "NTUSER.DAT"), Mount);
}
