using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Settle.Settings;
using Windows.Win32;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;

namespace Settle.Windows;

/// <summary>The desktop's background through IDesktopWallpaper, which Explorer serves.</summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed class WindowsDesktopBackground : IDesktopBackground
{
    static readonly RegistryValueName Stored = new(RegistryRoot.CurrentUser, @"Control Panel\Desktop", "WallPaper");
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>Explorer adds a picture to its history just after storing it, unless Windows spotlight is on at that moment.</summary>
    static readonly TimeSpan HistoryDelay = TimeSpan.FromMilliseconds(500);

    readonly WindowsRegistry registry = new();

    public string SpotlightPicture { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        @"SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\DesktopSpotlight\Assets\Images\image_0.jpg");

    public ShownBackground Shown()
    {
        try
        {
            Api().GetStatus(out var status);
            return status.HasFlag(DESKTOP_SLIDESHOW_STATE.DSS_SLIDESHOW) ? ShownBackground.Slideshow
                : status.HasFlag(DESKTOP_SLIDESHOW_STATE.DSS_ENABLED) ? ShownBackground.Picture
                : ShownBackground.Color;
        }
        catch (COMException e)
        {
            throw new SettingReadException($"Explorer does not say what the desktop shows ({e.Message}).");
        }
    }

    public void ShowPicture(string? file) => Change(
        api =>
        {
            if (file is null)
                api.Enable(true);
            else
                api.SetWallpaper(null, file);
        },
        () => Shown() == ShownBackground.Picture
            && (file is null || registry.Read(Stored) is StringData { Value: var now } && string.Equals(now, file, StringComparison.OrdinalIgnoreCase)),
        "a picture");

    public void ShowColor() => Change(api => api.Enable(false), () => Shown() == ShownBackground.Color, "only a color");

    /// <summary>Explorer answers before it is done, and a change made meanwhile would be lost, so this waits until it is.</summary>
    static void Change(Action<IDesktopWallpaper> change, Func<bool> done, string what)
    {
        try
        {
            change(Api());
        }
        catch (COMException e)
        {
            throw new IOException($"Explorer did not change the desktop to {what} ({e.Message})");
        }
        var waited = Stopwatch.StartNew();
        while (!done())
        {
            if (waited.Elapsed > Timeout)
                throw new IOException($"Explorer did not change the desktop to {what} within {Timeout.TotalSeconds:0} seconds");
            Thread.Sleep(50);
        }
        Thread.Sleep(HistoryDelay);
    }

    static IDesktopWallpaper Api()
    {
        PInvoke.CoCreateInstance(typeof(DesktopWallpaper).GUID, null, CLSCTX.CLSCTX_LOCAL_SERVER, out IDesktopWallpaper api).ThrowOnFailure();
        return api;
    }
}
