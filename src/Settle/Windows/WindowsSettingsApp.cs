using System.Runtime.Versioning;
using Windows.Win32.UI.Accessibility;

namespace Settle.Windows;

[SupportedOSPlatform("windows10.0.22000")]
internal sealed class WindowsSettingsApp : ISettingsApp
{
    /// <summary>The frame Windows gives its own apps. Other apps may have one too, so only the toggle identifies Settings.</summary>
    const string WindowClass = "ApplicationFrameWindow";

    public void Flip(string uri, string automationId, bool on, Func<bool> changed) => UiAutomation.Run(() =>
    {
        var ui = new UiAutomation();
        var openBefore = ui.WindowHandles(WindowClass);
        ShellProcess.Start("explorer.exe", uri);
        IUIAutomationElement? window = null;
        try
        {
            var toggle = UiAutomation.WaitFor(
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
                "Settings did not show the toggle");
            var pattern = UiAutomation.Pattern<IUIAutomationTogglePattern>(toggle, UIA_PATTERN_ID.UIA_TogglePatternId);

            // A page shows its controls before it has read their states.
            var before = on ? ToggleState.ToggleState_Off : ToggleState.ToggleState_On;
            UiAutomation.WaitUntil(
                () => toggle.get_CurrentIsEnabled() && pattern.get_CurrentToggleState() == before,
                TimeSpan.FromSeconds(5),
                "the toggle in Settings is greyed out or does not match the stored value");
            pattern.Toggle();
            UiAutomation.WaitUntil(changed, TimeSpan.FromSeconds(10), "the toggle moved, but the setting did not change");
        }
        finally
        {
            // Settings has one window. If the user had it open, it stays open, on this page.
            if (window is not null)
                UiAutomation.TryClose(window, unless: openBefore);
        }
    });
}
