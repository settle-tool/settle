using Settle.Windows;

namespace Settle.Settings;

/// <summary>What settings read and write through.</summary>
internal sealed class SettingContext(IRegistry registry)
{
    public IRegistry Registry { get; } = registry;
}
