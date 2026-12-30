using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>The capabilities, or features on demand, that Settings lists as optional features.</summary>
internal static class OptionalFeatures
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        Capability("extendedThemeContent", "Microsoft.Wallpapers.Extended~~~~"),
        Capability("facialRecognition", "Hello.Face."),
        Capability("internetExplorerMode", "Browser.InternetExplorer~~~~"),
        Capability("mathRecognizer", "MathRecognizer~~~~"),
        Capability("printManagement", "Print.Management.Console~~~~"),
        Capability("stepsRecorder", "App.StepsRecorder~~~~"),
        Capability("vbscript", "VBSCRIPT~~~~"),
        Capability("windowsMediaPlayerLegacy", "Media.WindowsMediaPlayer~~~~"),
        Capability("windowsPowerShellIse", "Microsoft.Windows.PowerShell.ISE~~~~"),
    ];

    static ComponentSetting Capability(string key, string name) => new($"optionalFeatures.{key}", ComponentKind.Capability, name);
}
