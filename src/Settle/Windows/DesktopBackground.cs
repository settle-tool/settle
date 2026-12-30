namespace Settle.Windows;

/// <summary>The desktop's background as Explorer shows it, so tests can supply an in-memory one. Windows spotlight counts as a picture here.</summary>
internal interface IDesktopBackground
{
    /// <summary>A picture that comes with Windows spotlight, which exists only where Windows has Windows spotlight for the desktop.</summary>
    string SpotlightPicture { get; }

    /// <summary>What Explorer shows now.</summary>
    /// <exception cref="Settle.Settings.SettingReadException">Explorer does not say.</exception>
    ShownBackground Shown();

    /// <summary>Shows a picture, then waits until Windows has stored it.</summary>
    /// <param name="file">The picture, or null for the one Windows showed last, of which it keeps a copy.</param>
    /// <exception cref="IOException">Explorer did not show it.</exception>
    void ShowPicture(string? file);

    /// <summary>Shows only the background color, then waits until Explorer does. This also turns Windows spotlight off.</summary>
    /// <exception cref="IOException">Explorer did not.</exception>
    void ShowColor();
}

internal enum ShownBackground
{
    Picture,
    Color,
    Slideshow,
}
