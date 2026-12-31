using System.Diagnostics;
using System.Runtime.Versioning;
using Settle.Chromium;
using Settle.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Settle.Tests;

/// <summary>
/// Writes to a test's output what comes and goes on the screen while settle works in Explorer or a browser: windows, the one in
/// front, what is selected in Explorer, the commands in a classic menu, and Chrome's address bar and its suggestions. settle closes
/// its window before it reports that a step failed, so only a record made meanwhile can tell why. It also logs when nothing fails,
/// to compare with. It runs beside settle and only looks.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed class WindowLog : IDisposable
{
    readonly ITestOutputHelper output;
    readonly ManualResetEventSlim stop = new();
    readonly Thread thread;
    readonly Dictionary<nint, string> menus = [];

    public WindowLog(ITestOutputHelper output)
    {
        this.output = output;
        thread = new(Watch) { IsBackground = true };
        thread.Start();
    }

    /// <summary>Waits for the last look, because a test cannot write output once it has ended, but not forever for a hung Explorer.</summary>
    public void Dispose()
    {
        stop.Set();
        if (thread.Join(TimeSpan.FromSeconds(10)))
            stop.Dispose();
    }

    void Watch()
    {
        HashSet<string> before = [];
        do
        {
            var now = Look();
            foreach (var gone in before.Except(now))
                Write($"- {gone}");
            foreach (var came in now.Except(before))
                Write($"+ {came}");
            before = now;
        }
        while (!stop.Wait(TimeSpan.FromMilliseconds(250)));

        void Write(string change)
        {
            if (!stop.IsSet)
                output.WriteLine($"{DateTime.UtcNow:HH:mm:ss.fff} {change}");
        }
    }

    HashSet<string> Look()
    {
        HashSet<string> seen = [$"in front: {Describe(PInvoke.GetForegroundWindow())}"];
        for (var window = PInvoke.FindWindowEx(HWND.Null, HWND.Null, null, null); window != HWND.Null;
            window = PInvoke.FindWindowEx(HWND.Null, window, null, null))
        {
            if (PInvoke.IsWindowVisible(window))
                seen.Add($"window: {Describe(window)}{Commands(window)}{Address(window)}");
        }
        seen.UnionWith(Try(Selected, []));
        return seen;
    }

    static string Describe(HWND window)
    {
        if (window == HWND.Null)
            return "none";
        Span<char> name = stackalloc char[256], title = stackalloc char[256];
        name = name[..PInvoke.GetClassName(window, name)];
        title = title[..PInvoke.GetWindowText(window, title)];
        _ = PInvoke.GetWindowThreadProcessId(window, out var id);
        var process = Try(() => Process.GetProcessById((int)id).ProcessName, "exited");
        return $"{name} \"{title}\" of {process}, {(nint)window:x}";
    }

    /// <summary>The commands in a classic menu. Each menu is read until it answers, and then never again, to leave Explorer alone.</summary>
    string Commands(HWND window)
    {
        if (!Describe(window).StartsWith("#32768 ", StringComparison.Ordinal))
            return "";
        if (!menus.TryGetValue(window, out var commands))
        {
            var ui = new UiAutomation();
            commands = Try(() => string.Join(" | ", ui.FindAll(ui.Window(window), UIA_CONTROLTYPE_ID.UIA_MenuItemControlTypeId).Select(UiAutomation.Name)), "");
            if (commands != "")
                menus[window] = commands;
        }
        return $", with {(commands == "" ? "no commands yet" : commands)}";
    }

    /// <summary>What the address bar of a window of Chrome holds, and the names of the suggestions below it.</summary>
    static string Address(HWND window)
    {
        if (!Describe(window).Contains(" of chrome, ", StringComparison.Ordinal))
            return "";
        return Try(
            () =>
            {
                var ui = new UiAutomation();
                var browser = ui.Window(window);
                if (WindowsChromiumUi.AddressBar(ui, browser) is not { } bar)
                    return ", with no address bar";
                var address = UiAutomation.Value(bar);
                var suggestions = ui.FindAll(browser, UIA_CONTROLTYPE_ID.UIA_ListItemControlTypeId).Select(UiAutomation.Name);
                return $", with address bar \"{address}\", offering {string.Join(" | ", suggestions.DefaultIfEmpty("nothing"))}";
            },
            ", which does not answer");
    }

    /// <summary>What is selected in each Explorer window, through the shell's scripting objects.</summary>
    static List<string> Selected()
    {
        var selected = new List<string>();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!)!;
        foreach (var window in shell.Windows())
        {
            var names = new List<string>();
            foreach (var item in window.Document.SelectedItems())
                names.Add((string)item.Name);
            selected.Add($"selected in {(nint)window.HWND:x}: {(names.Count == 0 ? "nothing" : string.Join(", ", names))}");
        }
        return selected;
    }

    /// <summary>
    /// Windows, menus, and processes go away while they are asked, and a new Explorer window has no folder yet. This catches every
    /// error, because one that escapes on this thread would end the whole test run.
    /// </summary>
    static T Try<T>(Func<T> read, T otherwise)
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return otherwise;
        }
    }
}
