using Settle.Settings;

namespace Settle.Features.WindowsUser;

/// <summary>The packaged apps whose startup settle turns off. Both packages come with Windows and turn their task on.</summary>
internal static class StartupTasks
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new StartupTask("copilot", "Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe", "WebViewHostStartupId"),
        new StartupTask("mobileDevices", "MicrosoftWindows.CrossDevice_cw5n1h2txyewy", "CrossDevice.Start"),
    ];
}
