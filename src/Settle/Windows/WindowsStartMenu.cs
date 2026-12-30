using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Settle.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Settle.Windows;

/// <summary>
/// Start's pins through the shell. Reading asks an app's context menu in this process, which changes nothing. Only Explorer may
/// use the menu's commands, so a change opens an Explorer window, selects the app's item there, and invokes the command in the
/// item's context menu through UI Automation.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed unsafe class WindowsStartMenu : IStartMenu
{
    const string AppsFolder = "shell:AppsFolder";
    const string PinVerb = "PinToStartScreen";
    const string UnpinVerb = "UnpinFromStartScreen";
    const string ExplorerClass = "CabinetWClass";

    /// <summary>The classic context menu, which opens as a top-level window of its own.</summary>
    const string MenuClass = "#32768";

    const int FileNotFound = unchecked((int)0x80070002);

    public PinOffer? Offer(string appUserModelId)
    {
        try
        {
            if (Item($@"{AppsFolder}\{appUserModelId}") is not { } item)
                return null;
            var verbs = Verbs(item);
            return verbs.ContainsKey(UnpinVerb) ? PinOffer.Unpin : verbs.ContainsKey(PinVerb) ? PinOffer.Pin : PinOffer.Neither;
        }
        catch (Exception e) when (UiAutomation.IsUiError(e))
        {
            throw new SettingReadException($"the shell does not show the context menu of {appUserModelId} ({e.Message}).");
        }
    }

    public void RequestPin(string appUserModelId, Func<bool> changed)
    {
        bool pinned;
        try
        {
            pinned = StartScreen.RequestAdd(appUserModelId);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException or ArgumentException)
        {
            throw new ByHandException($"Start did not pin it ({e.Message})");
        }
        if (!pinned)
            throw new ByHandException("Start did not pin it");
        UiAutomation.WaitUntil(changed, TimeSpan.FromSeconds(10), "Start said it pinned the app, but does not show it pinned");
    }

    public void ChangeInExplorer(string appUserModelId, bool pin, Func<bool> changed) => UiAutomation.Run(() =>
    {
        var verb = pin ? PinVerb : UnpinVerb;
        var (path, folder, text) = Place(appUserModelId, verb)
            ?? throw new UiException($"neither the app nor a shortcut to it offers \"{(pin ? "Pin to Start" : "Unpin from Start")}\"");
        var ui = new UiAutomation();
        var before = ui.WindowHandles(ExplorerClass);
        ShellProcess.Start("explorer.exe", $"\"{folder}\"");
        IUIAutomationElement? window = null;
        try
        {
            var opened = UiAutomation.WaitFor(() => NewWindow(before), TimeSpan.FromSeconds(30), "Explorer did not open a window");
            window = ui.Window(opened.Handle);
            var id = UiAutomation.WaitFor(() => Select(opened.View, path), TimeSpan.FromSeconds(10), "Explorer did not show the app");
            var item = UiAutomation.WaitFor(
                () => ui.Find(window, UIA_CONTROLTYPE_ID.UIA_ListItemControlTypeId, id),
                TimeSpan.FromSeconds(10),
                "Explorer did not show the app");
            var menusBefore = ui.WindowHandles(MenuClass);

            // In shell:AppsFolder, the classic menu opens, whose items have only names. In a folder of shortcuts, Windows 11's
            // menu opens inside Explorer's window, and its items' IDs are the commands' verbs.
            // Explorer sometimes ignores the request, so it is repeated.
            IUIAutomationElement? command = null;
            UiAutomation.RepeatUntil(
                () => (command = ui.Find(window, UIA_CONTROLTYPE_ID.UIA_MenuItemControlTypeId, verb)
                    ?? ui.Windows(MenuClass).Where(m => !menusBefore.Contains(UiAutomation.Handle(m)))
                        .Select(m => ui.Find(m, UIA_CONTROLTYPE_ID.UIA_MenuItemControlTypeId, e => UiAutomation.Name(e) == text))
                        .FirstOrDefault(found => found is not null)) is not null,
                () =>
                {
                    ((IUIAutomationElement3)item).ShowContextMenu();
                    return true;
                },
                TimeSpan.FromSeconds(4),
                TimeSpan.FromSeconds(15),
                "the app's context menu did not open");
            UiAutomation.Invoke(command!);
            UiAutomation.WaitUntil(changed, TimeSpan.FromSeconds(15), "the menu item was invoked, but Start did not change");
        }
        finally
        {
            if (window is not null)
                UiAutomation.TryClose(window, unless: before);
        }
    });

    /// <summary>
    /// Where the app's context menu offers a command: its item in shell:AppsFolder, or else its shortcut in Start's Programs
    /// folders, which offers to pin Edge when the item does not. Also the command's text in the display language.
    /// </summary>
    static (string Path, string Folder, string Text)? Place(string appUserModelId, string verb)
    {
        var app = $@"{AppsFolder}\{appUserModelId}";
        if (Item(app) is { } item && Verbs(item).TryGetValue(verb, out var text))
            return (app, AppsFolder, text);
        foreach (var shortcut in Shortcuts(appUserModelId))
        {
            if (Item(shortcut) is { } link && Verbs(link).TryGetValue(verb, out text))
                return (shortcut, Path.GetDirectoryName(shortcut)!, text);
        }
        return null;
    }

    /// <summary>The shortcuts in Start's Programs folders whose app user model ID is the app's.</summary>
    static IEnumerable<string> Shortcuts(string appUserModelId)
    {
        foreach (var folder in (Environment.SpecialFolder[])[Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs])
        {
            var programs = Environment.GetFolderPath(folder);
            if (!Directory.Exists(programs))
                continue;
            foreach (var shortcut in Directory.EnumerateFiles(programs, "*.lnk", SearchOption.AllDirectories))
            {
                if (string.Equals(AppUserModelId(shortcut), appUserModelId, StringComparison.OrdinalIgnoreCase))
                    yield return shortcut;
            }
        }
    }

    static string? AppUserModelId(string shortcut)
    {
        try
        {
            if (Item(shortcut) is not IShellItem2 item)
                return null;
            item.GetString(PInvoke.PKEY_AppUserModel_ID, out var id);
            try
            {
                return id.ToString();
            }
            finally
            {
                PInvoke.CoTaskMemFree(id.Value);
            }
        }
        catch (Exception e) when (UiAutomation.IsUiError(e) || e is ArgumentException)
        {
            return null; // most shortcuts have no ID of their own
        }
    }

    /// <summary>The shell's item for a parsing name, or null if there is none.</summary>
    static IShellItem? Item(string parsingName)
    {
        var result = PInvoke.SHCreateItemFromParsingName(parsingName, null, out IShellItem item);
        if (result.Value == FileNotFound)
            return null;
        result.ThrowOnFailure();
        return item;
    }

    /// <summary>The canonical verbs of an item's context menu, with the text of each, without the access key's "&amp;".</summary>
    static Dictionary<string, string> Verbs(IShellItem item)
    {
        var verbs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        item.BindToHandler(null, PInvoke.BHID_SFUIObject, out IContextMenu menu);
        var handle = PInvoke.CreatePopupMenu();
        try
        {
            menu.QueryContextMenu(handle, 0, 1, 0x7fff, 0);
            var count = PInvoke.GetMenuItemCount(handle);
            var verb = stackalloc char[260];
            var text = stackalloc char[260];
            for (var i = 0; i < count; i++)
            {
                var id = PInvoke.GetMenuItemID(handle, i);
                if (id is 0 or uint.MaxValue) // a separator or a submenu
                    continue;
                try
                {
                    verb[0] = '\0';
                    menu.GetCommandString(id - 1, 4 /* GCS_VERBW */, new PSTR((byte*)verb), 260);
                }
                catch (Exception e) when (e is ArgumentException or COMException or NotImplementedException)
                {
                    continue; // a command without a verb
                }
                text[0] = '\0';
                _ = PInvoke.GetMenuString(handle, id, new PWSTR(text), 260, MENU_ITEM_FLAGS.MF_BYCOMMAND);
                verbs.TryAdd(new string(verb), new string(text).Replace("&&", "\0", StringComparison.Ordinal)
                    .Replace("&", "", StringComparison.Ordinal).Replace("\0", "&", StringComparison.Ordinal));
            }
        }
        finally
        {
            PInvoke.DestroyMenu(handle);
        }
        return verbs;
    }

    /// <summary>The Explorer window that opened since, with its view of the folder, or null if none has opened yet.</summary>
    static Opened? NewWindow(HashSet<nint> before)
    {
        PInvoke.CoCreateInstance(typeof(ShellWindows).GUID, null, CLSCTX.CLSCTX_LOCAL_SERVER, out IShellWindows windows).ThrowOnFailure();
        for (var i = 0; i < windows.get_Count(); i++)
        {
            // IOleWindow.GetWindow would be simpler, but cannot be called from this thread.
            if (windows.Item(ComVariant.Create(i)) is not IWebBrowserApp app || (nint)app.get_HWND().Value is var handle && before.Contains(handle))
                continue;
            if (app is not global::Windows.Win32.System.Com.IServiceProvider services)
                continue;
            services.QueryService(typeof(IFolderView).GUID, out IFolderView view); // the service's ID is the interface's
            return new(handle, view);
        }
        return null;
    }

    /// <summary>
    /// Selects the item in the window. Display names are not unique, so it selects the item by its ID in the folder, then reads
    /// the index that UI Automation names the item by.
    /// </summary>
    /// <returns>The item's UI Automation ID, or null if Explorer does not show it yet.</returns>
    static string? Select(IFolderView view, string path)
    {
        var item = Item(path) ?? throw new UiException("the app is no longer installed");
        PInvoke.SHGetIDListFromObject(item, out var full).ThrowOnFailure();
        try
        {
            var child = PInvoke.ILFindLastID(full);
            const uint SelectOnly = 0x1 | 0x4 | 0x8 | 0x10; // select, deselect the others, make it visible, focus it
            view.SelectAndPositionItems(1, &child, null, SelectOnly);
            view.GetFocusedItem(out var index);
            return index >= 0 ? index.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        }
        finally
        {
            PInvoke.CoTaskMemFree(full);
        }
    }

    sealed record Opened(nint Handle, IFolderView View);
}
