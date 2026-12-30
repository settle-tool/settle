namespace Settle.Windows;

/// <summary>
/// What the shell says about Start's pins, and the ways to change them. Start keeps its pins in a file that Windows encrypts,
/// so settle asks each app's context menu instead, which offers to pin the app or to unpin it.
/// </summary>
internal interface IStartMenu
{
    /// <summary>What an app's context menu offers to do with its pin, or null if the app is not installed.</summary>
    /// <param name="appUserModelId">The app's ID in <c>shell:AppsFolder</c>.</param>
    PinOffer? Offer(string appUserModelId);

    /// <summary>Whether Start answers now. While its host restarts, no app's menu offers to pin or unpin it.</summary>
    bool IsAnswering();

    /// <summary>
    /// Pins or unpins an app through its context menu in an Explorer window, as a user would, then waits until that took
    /// effect. Only Explorer may use the menu's commands.
    /// </summary>
    /// <param name="changed">Whether Start shows the change.</param>
    /// <exception cref="UiException">Explorer did not behave as expected.</exception>
    void ChangeInExplorer(string appUserModelId, bool pin, Func<bool> changed);

    /// <summary>Asks Start to pin a packaged app, which needs no UI, then waits until it has.</summary>
    /// <param name="changed">Whether Start shows the app pinned.</param>
    /// <exception cref="Settle.Settings.ByHandException">Start did not pin it.</exception>
    void RequestPin(string appUserModelId, Func<bool> changed);
}

/// <summary>What an app's context menu offers for Start.</summary>
internal enum PinOffer
{
    /// <summary>"Unpin from Start": the app is pinned.</summary>
    Unpin,

    /// <summary>"Pin to Start": the app is not pinned.</summary>
    Pin,

    /// <summary>Neither: Start will not pin the app from here, or is not answering.</summary>
    Neither,
}
