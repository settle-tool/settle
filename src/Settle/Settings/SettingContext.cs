using Settle.Chromium;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>What settings read and write through.</summary>
internal sealed class SettingContext(AppEnvironment env)
{
    public AppEnvironment Env { get; } = env;
    public IRegistry Registry { get; } = env.Registry;
    public IRegionalFormats RegionalFormats { get; } = env.RegionalFormats;
    public ISettingsApp SettingsApp { get; } = env.SettingsApp;
    public IStartMenu StartMenu { get; } = env.StartMenu;
    public IDesktopBackground Desktop { get; } = env.Desktop;
    public ITaskbar Taskbar { get; } = env.Taskbar;
    public IShortcuts Shortcuts { get; } = env.Shortcuts;
    public IComponents Components { get; } = env.Components;
    public IDefender Defender { get; } = env.Defender;

    /// <summary>The settings whose writes this run need a restart of Windows to finish.</summary>
    public HashSet<Setting> RestartNeeded { get; } = [];

    /// <summary>The built-in search engines that the browsers asked in this run offer, by ID, or null for one that could not be asked.</summary>
    public Dictionary<ChromiumBrowser, IReadOnlySet<int>?> OfferedEngines { get; } = [];

    /// <summary>The settings this run turned on for a moment and could not turn off again, and why.</summary>
    public Dictionary<Setting, Exception> LeftOn { get; } = [];
}
