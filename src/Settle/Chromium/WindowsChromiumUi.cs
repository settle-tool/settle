using System.Diagnostics;
using System.Runtime.Versioning;
using Settle.Windows;
using Windows.Win32.UI.Accessibility;

namespace Settle.Chromium;

/// <summary>
/// Drives the browser's own pages. The controls have IDs, except in the confirmation dialog, which is the one titled with
/// the extension's name as the page shows it. Neither depends on the browser's language.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed class WindowsChromiumUi : IChromiumUi
{
    /// <summary>The class of the windows of every program built on Chromium.</summary>
    const string WindowClass = "Chrome_WidgetWin_1";

    const string AddressBar = "view_1012";
    const string FirstSuggestion = "match-0";
    const string ExtensionName = "name";
    const string DialogButtonClass = "MdTextButton";

    /// <summary>A page the browser may open from its command line. It tells settle's tab from tabs the browser restored.</summary>
    const string StartPage = "about:blank";

    /// <summary>Keeps back what the browser may ask before it shows a page. It asks the next time instead.</summary>
    const string NoQuestions = "--no-first-run --no-default-browser-check";

    /// <summary>How long the browser gets to respond before settle tries again.</summary>
    static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);

    static readonly TimeSpan Short = TimeSpan.FromSeconds(15);

    /// <summary>For starting the browser, and for saving its preferences, which takes it up to 10 seconds, and longer on a busy PC.</summary>
    static readonly TimeSpan Long = TimeSpan.FromSeconds(60);

    public void RemoveExtension(string program, string profile, string uri, string automationId, Func<bool> removed) => UiAutomation.Run(() =>
    {
        var ui = new UiAutomation();
        var openBefore = ui.WindowHandles(WindowClass);
        List<IUIAutomationElement> Opened() => [.. ui.Windows(WindowClass).Where(w => !openBefore.Contains(UiAutomation.Handle(w)) && IsOf(program, w))];

        ShellProcess.Start(program, $"--profile-directory=\"{profile}\" {NoQuestions} {StartPage}");
        try
        {
            // The browser cannot open its own pages from its command line, so this goes through the address bar.
            var (window, address) = UiAutomation.WaitFor(
                () => Opened()
                    .Select(w => (Window: w, Address: ui.Find(w, AddressBar)))
                    .Where(o => o.Address is not null && UiAutomation.HasValue(o.Address, StartPage))
                    .Select(o => Tuple.Create(o.Window, o.Address!))
                    .FirstOrDefault(),
                Long,
                "the browser did not open");
            // The start page can clear the address as it finishes loading.
            IUIAutomationElement? Suggestion() =>
                ui.Find(window, FirstSuggestion) is { } first && UiAutomation.Name(first).Contains(uri, StringComparison.Ordinal) ? first : null;
            UiAutomation.RepeatUntil(
                () => Suggestion() is not null,
                () => Do(() => UiAutomation.SetValue(address, uri)),
                Pause,
                Short,
                "the browser did not offer to open the extension's page");
            UiAutomation.RepeatUntil(
                () => ui.FindAll(window, UIA_CONTROLTYPE_ID.UIA_DocumentControlTypeId).Any(d => UiAutomation.HasValue(d, uri)),
                () => Suggestion() is { } suggestion && Do(() => UiAutomation.Invoke(suggestion)),
                Pause,
                Short,
                "the browser did not open the extension's page");

            var name = UiAutomation.WaitFor(
                () => ui.Find(window, ExtensionName) is { } label && UiAutomation.Name(label) is { Length: > 0 } text ? text : null,
                Short,
                "the browser did not show the extension's name");

            // The first button confirms and the second cancels, so a wrong guess here would change nothing.
            IUIAutomationElement? ConfirmButton() =>
                ui.Find(window, UIA_CONTROLTYPE_ID.UIA_WindowControlTypeId, w => UiAutomation.Name(w).Contains(name, StringComparison.Ordinal)) is { } dialog
                && ui.FindAll(dialog, UIA_CONTROLTYPE_ID.UIA_ButtonControlTypeId).Where(b => UiAutomation.ClassName(b) == DialogButtonClass).ToList()
                    is [var first, _]
                    ? first
                    : null;
            UiAutomation.RepeatUntil(
                () => ConfirmButton() is not null,
                () => ui.Find(window, automationId) is { } row && ui.FindInvokable(row) is { } remove && Do(() => UiAutomation.Invoke(remove)),
                Pause,
                Short,
                "the browser did not ask to confirm the removal as expected");
            UiAutomation.RepeatUntil(
                () => ConfirmButton() is null,
                () => ConfirmButton() is { } confirm && Do(() => UiAutomation.Invoke(confirm)),
                TimeSpan.FromSeconds(1), // the browser ignores a button for a moment after showing it, against accidental clicks
                Short,
                "the browser did not accept the confirmation");
            UiAutomation.WaitUntil(removed, Long, "the browser did not save the removal");
        }
        finally
        {
            Close(Opened);
        }
    });

    /// <summary>
    /// Closes the browser and waits until it has exited, so that another run of settle finds it closed. If it restored
    /// several windows from last time, they stay open: closed one by one, all but the last would be forgotten.
    /// </summary>
    static void Close(Func<List<IUIAutomationElement>> opened)
    {
        try
        {
            var windows = UiAutomation.WaitFor(() => opened() is { Count: > 0 } found ? found : null, Pause, "the browser has no window");
            if (windows is not [var window])
                return;
            using var browser = UiAutomation.ProcessOf(window);
            UiAutomation.RepeatUntil(
                () => browser.HasExited,
                () => Do(() => UiAutomation.TryClose(window, unless: new HashSet<nint>())),
                Pause,
                Long,
                "the browser did not close");
        }
        catch (Exception e) when (e is UiException or ArgumentException || UiAutomation.IsUiError(e))
        {
            // It is closed already, or stays open. Whether the change was made is known by now.
        }
    }

    static bool Do(Action action)
    {
        action();
        return true;
    }

    static bool IsOf(string program, IUIAutomationElement window)
    {
        try
        {
            using var process = UiAutomation.ProcessOf(window);
            return process.ProcessName.Equals(Path.GetFileNameWithoutExtension(program), StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false; // It has exited.
        }
    }
}
