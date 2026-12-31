using System.Diagnostics;
using System.Runtime.Versioning;
using Settle.Windows;
using Windows.Win32.UI.Accessibility;

namespace Settle.Chromium;

/// <summary>
/// Drives the browser's own pages, whatever its language. The browser is opened in English, because settle chooses among the address
/// bar's suggestions by name. What is not on a page is found by class. On Chrome's pages the controls have IDs. On Edge's they have
/// none, so its switches are found by their English labels.
/// </summary>
/// <param name="moreFlags">Further flags for the browser's command line, for tests of what the browser shows only to some.</param>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed class WindowsChromiumUi(string moreFlags = "") : IChromiumUi
{
    /// <summary>The class of the windows of every program built on Chromium.</summary>
    const string WindowClass = "Chrome_WidgetWin_1";

    const string AddressBarClass = "OmniboxViewViews";

    /// <summary>The toolbar that Chrome 159 gives some profiles, chosen at random. It is a web page, with its address bar in it.</summary>
    const string WebToolbarClass = "WebUIToolbarWebView";
    const string WebToolbarAddressBar = "input";

    const string ExtensionName = "name";
    const string DialogButtonClass = "MdTextButton";

    /// <summary>A page the browser may open from its command line. It tells settle's tab from tabs the browser restored.</summary>
    const string StartPage = "about:blank";

    /// <summary>Keeps back what the browser may ask before it shows a page. It asks the next time instead.</summary>
    const string NoQuestions = "--no-first-run --no-default-browser-check";

    /// <summary>Shows the browser in English this time. It does not change the user's choice of language.</summary>
    const string InEnglish = "--lang=en-US";

    /// <summary>How long the browser gets to respond before settle tries again.</summary>
    static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);

    /// <summary>The browser ignores a dialog's button for a moment after showing it, against accidental clicks.</summary>
    static readonly TimeSpan BeforeConfirming = TimeSpan.FromSeconds(1);

    static readonly TimeSpan Short = TimeSpan.FromSeconds(15);

    /// <summary>For starting the browser, and for saving its preferences, which takes it up to 10 seconds, and longer on a busy PC.</summary>
    static readonly TimeSpan Long = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long sync gets to put its value back. If it does not, it had the wanted value already, or none, and then it takes
    /// over the one in the file.
    /// </summary>
    static readonly TimeSpan SyncStart = TimeSpan.FromSeconds(60);

    public void RemoveExtension(string program, string profile, string uri, string automationId, Func<bool> removed) =>
        InBrowser(program, profile, InEnglish, (ui, window, open, _) =>
        {
            open(uri);
            var name = UiAutomation.WaitFor(
                () => ui.Find(window, ExtensionName) is { } label && UiAutomation.Name(label) is { Length: > 0 } text ? text : null,
                Short,
                "the browser did not show the extension's name");
            IUIAutomationElement? ConfirmButton() => FindConfirmButton(ui, window, title => title.Contains(name, StringComparison.Ordinal));
            UiAutomation.RepeatUntil(
                () => ConfirmButton() is not null,
                () => ui.Find(window, automationId) is { } row && ui.FindInvokable(row) is { } remove && Do(() => UiAutomation.Invoke(remove)),
                Pause,
                Short,
                "the browser did not ask to confirm the removal as expected");
            UiAutomation.RepeatUntil(
                () => ConfirmButton() is null,
                () => ConfirmButton() is { } confirm && Do(() => UiAutomation.Invoke(confirm)),
                BeforeConfirming,
                Short,
                "the browser did not accept the confirmation");
            UiAutomation.WaitUntil(removed, Long, "the browser did not save the removal");
        });

    public void SetSynced(string program, string profile, IReadOnlyList<SyncedSwitch> switches)
    {
        // Sync starts once per launch, so it puts back each switch's value within the same time of the launch. A value it put back
        // while settle was on another page shows at once.
        InBrowser(program, profile, InEnglish, (ui, window, open, launched) =>
        {
            foreach (var s in switches)
            {
                try
                {
                    open(s.Uri);
                    SetSynced(ui, window, s, Max(SyncStart - launched.Elapsed, 2 * Pause));
                }
                catch (UiException e)
                {
                    s.Error = e;
                }
            }
        });
        // Read once the browser has closed, because until then the file can still hold the value from before sync started.
        foreach (var s in switches.Concat(switches.Select(s => s.GreyedOutBy).OfType<SyncedSwitch>()).Where(s => s.Error is null))
        {
            try
            {
                UiAutomation.WaitUntil(s.Saved, Short, "the browser did not keep the value");
            }
            catch (UiException e)
            {
                s.Error = e;
            }
        }
    }

    static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    /// <summary>
    /// Waits on an open page for sync to put its value back, then turns the switch to the wanted value. If the browser greys it out,
    /// the switch that does so is on meanwhile.
    /// </summary>
    /// <param name="syncStart">How long sync still gets to put its value back.</param>
    static void SetSynced(UiAutomation ui, IUIAutomationElement window, SyncedSwitch wanted, TimeSpan syncStart)
    {
        var (label, state) = (wanted.Label, State(wanted.On));
        IUIAutomationTogglePattern? Switch() => FindSwitch(ui, window, label);
        UiAutomation.WaitUntil(() => Switch() is not null, Short, $"the browser did not show \"{label}\"");
        // The file has the wanted value, so another one comes from sync. A change made before that would be lost. The page can
        // show a switch before it has read its value, so the other one must last.
        Stopwatch? other = null;
        bool PutBack()
        {
            if (Switch() is not { } s || s.get_CurrentToggleState() == state)
                other = null;
            else
                other ??= Stopwatch.StartNew();
            return other?.Elapsed > Pause;
        }
        if (!Happens(PutBack, syncStart))
            return;
        // Turning a greyed out switch does nothing.
        bool IsAvailable() => FindButton(ui, window, label) is { } found && UiAutomation.IsEnabled(found);
        var unavailable = $"the browser greys out \"{label}\"";
        if (wanted.GreyedOutBy is not { } by || Happens(IsAvailable, Pause))
        {
            UiAutomation.WaitUntil(IsAvailable, Short, unavailable);
            Turn(ui, window, label, wanted.On);
            return;
        }
        try
        {
            Turn(ui, window, by.Label, true);
            UiAutomation.WaitUntil(IsAvailable, Short, unavailable);
            Turn(ui, window, label, wanted.On);
        }
        finally
        {
            try
            {
                Turn(ui, window, by.Label, false);
            }
            catch (Exception e) when (e is UiException || UiAutomation.IsUiError(e))
            {
                by.Error = e as UiException ?? new UiException($"UI Automation failed ({e.Message})");
            }
        }
    }

    static ToggleState State(bool on) => on ? ToggleState.ToggleState_On : ToggleState.ToggleState_Off;

    static IUIAutomationElement? FindButton(UiAutomation ui, IUIAutomationElement window, string label) =>
        ui.Find(window, UIA_CONTROLTYPE_ID.UIA_ButtonControlTypeId, b => UiAutomation.Name(b) == label);

    static IUIAutomationTogglePattern? FindSwitch(UiAutomation ui, IUIAutomationElement window, string label) =>
        FindButton(ui, window, label) is { } found
            ? UiAutomation.Pattern<IUIAutomationTogglePattern>(found, UIA_PATTERN_ID.UIA_TogglePatternId)
            : null;

    /// <summary>Turns an available switch on the open page.</summary>
    static void Turn(UiAutomation ui, IUIAutomationElement window, string label, bool on)
    {
        bool IsTurned() => FindSwitch(ui, window, label) is { } s && s.get_CurrentToggleState() == State(on);
        UiAutomation.RepeatUntil(
            IsTurned,
            () => FindSwitch(ui, window, label) is { } s && Do(s.Toggle),
            Pause,
            Short,
            $"\"{label}\" did not change");
        // Turning a switch on can ask for confirmation, in a dialog titled with a part of the label.
        IUIAutomationElement? ConfirmButton() =>
            FindConfirmButton(ui, window, title => title.Length > 0 && label.Contains(title, StringComparison.Ordinal));
        if (Happens(() => ConfirmButton() is not null, Pause))
        {
            UiAutomation.RepeatUntil(
                () => ConfirmButton() is null,
                () => ConfirmButton() is { } confirm && Do(() => UiAutomation.Invoke(confirm)),
                BeforeConfirming,
                Short,
                "the browser did not accept the confirmation");
        }
        UiAutomation.WaitUntil(IsTurned, Short, $"\"{label}\" did not stay changed");
    }

    /// <summary>Whether a condition comes to hold within a time.</summary>
    static bool Happens(Func<bool> condition, TimeSpan within)
    {
        try
        {
            UiAutomation.WaitUntil(condition, within, "");
            return true;
        }
        catch (UiException)
        {
            return false;
        }
    }

    /// <summary>
    /// The button that confirms in the dialog with a title. Its first button confirms and its second cancels, so a wrong guess here
    /// would change nothing.
    /// </summary>
    static IUIAutomationElement? FindConfirmButton(UiAutomation ui, IUIAutomationElement window, Func<string, bool> title) =>
        ui.Find(window, UIA_CONTROLTYPE_ID.UIA_WindowControlTypeId, w => title(UiAutomation.Name(w))) is { } dialog
        && ui.FindAll(dialog, UIA_CONTROLTYPE_ID.UIA_ButtonControlTypeId).Where(b => UiAutomation.ClassName(b) == DialogButtonClass).ToList()
            is [var first, _]
            ? first
            : null;

    /// <summary>
    /// Opens the closed browser, takes steps in its window, which can open pages there, and closes the browser. If its address bar
    /// does not work, it does so once more.
    /// </summary>
    /// <param name="flags">Additional flags for the browser's command line.</param>
    /// <param name="steps">Gets the window, what opens a page in it, and the time since the launch.</param>
    void InBrowser(
        string program, string profile, string flags, Action<UiAutomation, IUIAutomationElement, Action<string>, Stopwatch> steps) => UiAutomation.Run(() =>
    {
        var ui = new UiAutomation();
        var openBefore = ui.WindowHandles(WindowClass);
        List<IUIAutomationElement> Opened() => [.. ui.Windows(WindowClass).Where(w => !openBefore.Contains(UiAutomation.Handle(w)) && IsOf(program, w))];

        LaunchUpToTwice(Use, () => Close(Opened));

        void Use()
        {
            ShellProcess.Start(program, $"--profile-directory=\"{profile}\" {NoQuestions} {flags} {moreFlags} {StartPage}");
            var launched = Stopwatch.StartNew();
            // The browser cannot open its own pages from its command line, so this goes through the address bar.
            var (window, address) = OrBadLaunch(() => UiAutomation.WaitFor(
                () => Opened()
                    .Select(w => (Window: w, Address: AddressBar(ui, w)))
                    .Where(o => o.Address is not null && UiAutomation.HasValue(o.Address, StartPage))
                    .Select(o => Tuple.Create(o.Window, o.Address!))
                    .FirstOrDefault(),
                Long,
                "the browser did not open"));
            // The start page can clear the address as it finishes loading.
            // Among the suggestions for an address, one searches the web for it, and a page in history whose address starts with
            // it can come first. Only the one named for the address opens it.
            // A page counts as open when it shows the address settle asked for, so that must be the page's own address. The browser
            // opens some older addresses at a new one, such as Edge 159's edge://settings/content/protectedContent, and then the
            // page never shows the old one.
            void Open(string uri)
            {
                IUIAutomationElement? Suggestion() =>
                    ui.Find(window, UIA_CONTROLTYPE_ID.UIA_ListItemControlTypeId, i => OpensAddress(UiAutomation.Name(i), uri));
                OpenPage(
                    type: () => UiAutomation.SetValue(address, uri),
                    isOffered: () => Suggestion() is not null,
                    choose: () => Suggestion() is { } suggestion && Do(() => UiAutomation.Invoke(suggestion)),
                    isOpen: () => ui.FindAll(window, UIA_CONTROLTYPE_ID.UIA_DocumentControlTypeId).Any(d => UiAutomation.HasValue(d, uri)),
                    Pause,
                    Short);
            }

            steps(ui, window, Open, launched);
        }
    });

    /// <summary>
    /// Launches the browser and uses it, and closes it whatever happens. If its address bar does not work, settle has changed
    /// nothing yet, so it launches the browser once more. In rare launches on CI, Chrome's web toolbar took an address but never
    /// offered a suggestion. Typing again, finding the bar again, and focusing it did not help, and the next launch worked.
    /// </summary>
    /// <param name="close">Returns whether the browser has exited. One that is still open would ignore the second launch's flags.</param>
    internal static void LaunchUpToTwice(Action use, Func<bool> close)
    {
        for (var launch = 1; ; launch++)
        {
            var closed = false;
            try
            {
                try
                {
                    use();
                }
                finally
                {
                    closed = close();
                }
                return;
            }
            catch (BrowserLaunchException)
            {
                // Not a filter on the catch, because that would run before the browser is closed.
                if (launch == 2 || !closed)
                    throw;
            }
        }
    }

    /// <summary>
    /// Types an address and chooses its suggestion. The suggestions can close without opening the page, and then only typing the
    /// address again brings them back, so this tries twice. It waits in full before that, because a page can be slow to load.
    /// </summary>
    /// <param name="choose">Returns whether the suggestion was still there to choose.</param>
    internal static void OpenPage(Action type, Func<bool> isOffered, Func<bool> choose, Func<bool> isOpen, TimeSpan between, TimeSpan timeout)
    {
        try
        {
            TryOnce();
        }
        catch (UiException)
        {
            TryOnce();
        }

        void TryOnce()
        {
            OrBadLaunch(() => Do(() => UiAutomation.RepeatUntil(
                isOffered, () => Do(type), between, timeout, "the browser did not offer to open the page")));
            UiAutomation.RepeatUntil(isOpen, choose, between, timeout, "the browser did not open the page");
        }
    }

    /// <summary>The address bar of a browser's window, in either toolbar, or null.</summary>
    internal static IUIAutomationElement? AddressBar(UiAutomation ui, IUIAutomationElement window) =>
        ui.FindByClass(window, AddressBarClass)
        ?? (ui.FindByClass(window, WebToolbarClass) is { } toolbar
            ? ui.Find(toolbar, UIA_CONTROLTYPE_ID.UIA_EditControlTypeId, WebToolbarAddressBar)
            : null);

    /// <summary>
    /// Whether the address bar's suggestion with a name opens an address, rather than searching the web for it or opening a page from
    /// history whose address starts with it. In English, the browser names it by the address alone, or, when the page is in
    /// history, followed by how to remove the suggestion. Chrome adds the suggestion's position.
    /// </summary>
    internal static bool OpensAddress(string name, string uri) =>
        name.StartsWith(uri, StringComparison.Ordinal) && WithoutPosition(name[uri.Length..]) is "" or RemoveSuggestion;

    const string RemoveSuggestion = ", press Tab then Enter to Remove Suggestion.";

    /// <summary>A suggestion's name without the position that Chrome ends it with, such as ", 1 of 2".</summary>
    static string WithoutPosition(string name)
    {
        var comma = name.LastIndexOf(", ", StringComparison.Ordinal);
        return comma >= 0 && name[(comma + 2)..].Split(" of ") is [var position, var count] && IsNumber(position) && IsNumber(count)
            ? name[..comma]
            : name;
    }

    static bool IsNumber(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);

    /// <summary>
    /// Closes the browser and waits until it has exited, so that another run of settle finds it closed. If it restored
    /// several windows from last time, they stay open: closed one by one, all but the last would be forgotten.
    /// </summary>
    /// <returns>Whether it has exited.</returns>
    static bool Close(Func<List<IUIAutomationElement>> opened)
    {
        try
        {
            var windows = UiAutomation.WaitFor(() => opened() is { Count: > 0 } found ? found : null, Pause, "the browser has no window");
            if (windows is not [var window])
                return false;
            using var browser = UiAutomation.ProcessOf(window);
            UiAutomation.RepeatUntil(
                () => browser.HasExited,
                () => Do(() => UiAutomation.TryClose(window, unless: new HashSet<nint>())),
                Pause,
                Long,
                "the browser did not close");
            return true;
        }
        catch (Exception e) when (e is UiException or ArgumentException || UiAutomation.IsUiError(e))
        {
            // It is closed already, or stays open. Whether the change was made is known by now.
            return false;
        }
    }

    /// <summary>Makes a step's failure one that another launch may not have.</summary>
    static T OrBadLaunch<T>(Func<T> step)
    {
        try
        {
            return step();
        }
        catch (UiException e)
        {
            throw new BrowserLaunchException(e.Message);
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

/// <summary>This launch of the browser has no working address bar, which another launch may have.</summary>
internal sealed class BrowserLaunchException(string message) : UiException(message);
