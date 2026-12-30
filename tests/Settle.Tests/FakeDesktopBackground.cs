using Settle.Settings;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>An in-memory desktop. Like Explorer, it keeps the picture and the history of pictures in the registry.</summary>
internal sealed class FakeDesktopBackground(FakeRegistry registry) : IDesktopBackground
{
    public const string Spotlight = @"C:\Windows\SystemApps\Spotlight\image_0.jpg";

    public string SpotlightPicture => Spotlight;

    public ShownBackground Now { get; set; }

    /// <summary>Makes Explorer not answer.</summary>
    public bool Silent { get; set; }

    /// <summary>Every change, in order.</summary>
    public List<string> Changes { get; } = [];

    public ShownBackground Shown() => Silent ? throw new SettingReadException("Explorer does not say what the desktop shows.") : Now;

    /// <summary>Explorer remembers the picture, unless it comes from Windows spotlight.</summary>
    public void ShowPicture(string? file)
    {
        Changes.Add(file is null ? "last picture" : $"picture {file}");
        Now = ShownBackground.Picture;
        registry.Set(DesktopTests.WallPaper, new StringData(file ?? "TranscodedWallpaper"));
        if (file is not null && registry.Read(DesktopTests.Enabled) is not DwordData { Value: 1 })
            registry.Set(DesktopTests.History(0), new StringData(file));
    }

    public void ShowColor()
    {
        Changes.Add("color");
        Now = ShownBackground.Color;
        registry.Set(DesktopTests.WallPaper, new StringData(""));
        registry.Set(DesktopTests.Enabled, new DwordData(0));
    }
}
