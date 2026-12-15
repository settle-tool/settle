using Settle.Windows;

namespace Settle.Settings;

/// <summary>What settings read and write through.</summary>
internal sealed class SettingContext(AppEnvironment env)
{
    public IRegistry Registry { get; } = env.Registry;
    public IRegionalFormats RegionalFormats { get; } = env.RegionalFormats;
}
