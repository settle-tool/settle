namespace Settle.Windows;

/// <summary>The Windows Settings app, changed as a user would, for settings that nothing else may write.</summary>
internal interface ISettingsApp
{
    /// <summary>Opens a page and flips a toggle on it, then waits until that took effect.</summary>
    /// <param name="uri">The page's ms-settings URI.</param>
    /// <param name="automationId">The toggle's UI Automation ID.</param>
    /// <param name="on">The state to flip it to. It must be in the other one.</param>
    /// <param name="changed">Whether the setting's storage has the new value.</param>
    /// <exception cref="UiException">The page did not behave as expected.</exception>
    void Flip(string uri, string automationId, bool on, Func<bool> changed);

    /// <summary>Opens a page and chooses a command from the "More options" menu of an item on it, then waits until that took effect.</summary>
    /// <param name="uri">The page's ms-settings URI.</param>
    /// <param name="automationId">The item's UI Automation ID.</param>
    /// <param name="command">The command's English name. Settings gives these commands no ID, so in other languages this fails.</param>
    /// <param name="changed">Whether the setting's storage has the new value.</param>
    /// <exception cref="UiException">The page did not behave as expected.</exception>
    void Choose(string uri, string automationId, string command, Func<bool> changed);
}

/// <summary>A change could not be made through the UI. The message says why, as a clause, for example "Settings did not open".</summary>
internal sealed class UiException(string message) : Settle.Settings.ByHandException(message);
