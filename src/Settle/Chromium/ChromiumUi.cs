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

    /// <summary>
    /// Opens the closed browser once and, on each switch's settings page, waits for sync to put its value back and turns the switch to
    /// the wanted one, which sync then takes over; then closes the browser. Each stored value must be the wanted one already; that is
    /// how it can tell when sync has started. A switch that fails gets its error, and the others are still set.
    /// </summary>
    /// <param name="program">The path of the browser's program.</param>
    /// <param name="profile">The folder name of the profile to open.</param>
    /// <exception cref="UiException">The browser did not open as expected, so no switch was set.</exception>
    void SetSynced(string program, string profile, IReadOnlyList<SyncedSwitch> switches);
}

/// <summary>A switch on the browser's settings pages, set while the profile syncs.</summary>
/// <param name="uri">The settings page.</param>
/// <param name="label">The switch's label in English.</param>
/// <param name="on">The wanted value.</param>
/// <param name="saved">Whether the browser has saved the wanted value.</param>
/// <param name="greyedOutBy">
/// The switch on the same page that greys out this one while it is off, if it is off now, or null. If the browser greys out this one,
/// that one is turned on for a moment and then off again, also when this one fails.
/// </param>
internal sealed class SyncedSwitch(string uri, string label, bool on, Func<bool> saved, SyncedSwitch? greyedOutBy = null)
{
    public string Uri { get; } = uri;
    public string Label { get; } = label;
    public bool On { get; } = on;
    public Func<bool> Saved { get; } = saved;
    public SyncedSwitch? GreyedOutBy { get; } = greyedOutBy;

    /// <summary>Why setting it failed, or null if it was set.</summary>
    public UiException? Error { get; set; }
}
