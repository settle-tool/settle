using Settle.Windows;

namespace Settle.Chromium;

/// <summary>A browser built on Chromium, changed as a user would, for what it protects with integrity hashes.</summary>
internal interface IChromiumUi
{
    /// <summary>Opens the closed browser at an extension's page, removes the extension, waits until that took effect, and closes the browser.</summary>
    /// <param name="program">The path of the browser's program.</param>
    /// <param name="profile">The folder name of the profile to open.</param>
    /// <param name="uri">The extension's page.</param>
    /// <param name="automationId">The UI Automation ID of the control that removes it.</param>
    /// <param name="removed">Whether the browser has saved that the extension is gone.</param>
    /// <exception cref="UiException">The browser did not behave as expected.</exception>
    void RemoveExtension(string program, string profile, string uri, string automationId, Func<bool> removed);
}
