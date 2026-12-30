namespace Settle.Windows;

/// <summary>What the shell says about the taskbar's pins, and the ways to change them.</summary>
internal interface ITaskbar
{
    /// <summary>Whether an app is pinned to the taskbar, or null if the app is not installed.</summary>
    /// <param name="appUserModelId">The app's ID in <c>shell:AppsFolder</c>.</param>
    bool? IsPinned(string appUserModelId);

    /// <summary>Unpins an app, which needs no UI, then waits until the taskbar has.</summary>
    /// <exception cref="Settle.Settings.ByHandException">The taskbar did not unpin it.</exception>
    void Unpin(string appUserModelId);

    /// <summary>
    /// Pins an app through its context menu in an Explorer window, as a user would, then waits until that took effect. Windows
    /// offers the command nowhere else.
    /// </summary>
    /// <exception cref="UiException">Explorer did not behave as expected.</exception>
    void PinInExplorer(string appUserModelId);
}
