using System.Runtime.Versioning;
using Windows.Win32.UI.Accessibility;

namespace Settle.Windows;

[SupportedOSPlatform("windows10.0.22000")]
internal sealed class WindowsSettingsApp : ISettingsApp
{
    /// <summary>The frame Windows gives its own apps. Other apps may have one too, so only the control identifies Settings.</summary>
    const string WindowClass = "ApplicationFrameWindow";

    public void Flip(string uri, string automationId, bool on, Func<bool> changed) => OnPage(uri, automationId, "Settings did not show the toggle", (_, _, toggle) =>
    {
        var pattern = UiAutomation.Pattern<IUIAutomationTogglePattern>(toggle, UIA_PATTERN_ID.UIA_TogglePatternId);

        // A page shows its controls before it has read their states.
        var before = on ? ToggleState.ToggleState_Off : ToggleState.ToggleState_On;
        UiAutomation.WaitUntil(
            () => toggle.get_CurrentIsEnabled() && pattern.get_CurrentToggleState() == before,
            TimeSpan.FromSeconds(5),
            "the toggle in Settings is greyed out or does not match the stored value");
        pattern.Toggle();
        UiAutomation.WaitUntil(changed, TimeSpan.FromSeconds(10), "the toggle moved, but the setting did not change");
    });

    public void Choose(string uri, string automationId, string command, Func<bool> changed) => OnPage(uri, automationId, "Settings did not show the item", (ui, window, item) =>
    {
        var options = UiAutomation.WaitFor(
            () => ui.Find(item, "OptionsFlyoutButton") is { } found && UiAutomation.IsEnabled(found) ? found : null,
            TimeSpan.FromSeconds(5),
            "Settings did not show the item's menu");
        UiAutomation.Invoke(options);
        var choice = UiAutomation.WaitFor(
            () => ui.Find(window, UIA_CONTROLTYPE_ID.UIA_MenuItemControlTypeId, c => UiAutomation.Name(c) == command && UiAutomation.IsEnabled(c)),
            TimeSpan.FromSeconds(5),
            $"the item's menu has no command named {command}, its English name");
        UiAutomation.Invoke(choice);
        UiAutomation.WaitUntil(changed, TimeSpan.FromSeconds(10), "Settings took the command, but the setting did not change");
    });

    /// <summary>Opens a page, waits for a control on it, and closes Settings when the steps are done.</summary>
    /// <param name="otherwise">What is wrong when the control does not appear, as a clause.</param>
    /// <param name="steps">What to do with the window and the control.</param>
    static void OnPage(string uri, string automationId, string otherwise, Action<UiAutomation, IUIAutomationElement, IUIAutomationElement> steps) => UiAutomation.Run(() =>
    {
        var ui = new UiAutomation();
        var openBefore = ui.WindowHandles(WindowClass);
        ShellProcess.Start("explorer.exe", uri);
        IUIAutomationElement? window = null;
        try
        {
            var control = UiAutomation.WaitFor(
                () =>
                {
                    foreach (var candidate in ui.Windows(WindowClass))
                    {
                        if (ui.Find(candidate, automationId) is { } found)
                        {
                            window = candidate;
                            return found;
                        }
                    }
                    return null;
                },
                TimeSpan.FromSeconds(30),
                otherwise);
            steps(ui, window!, control);
        }
        finally
        {
            // Settings has one window. If the user had it open, it stays open, on this page.
            if (window is not null)
                UiAutomation.TryClose(window, unless: openBefore);
        }
    });
}
