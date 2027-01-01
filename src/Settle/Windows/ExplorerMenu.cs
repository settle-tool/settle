using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.Shell;

namespace Settle.Windows;

/// <summary>
/// Uses commands that only Explorer may: opens an Explorer window, selects an item there, and invokes a command in the item's
/// context menu through UI Automation.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal static unsafe class ExplorerMenu
{
    const string ExplorerClass = "CabinetWClass";

    /// <summary>The classic context menu, which opens as a top-level window of its own.</summary>
    const string MenuClass = "#32768";

    /// <summary>Invokes a command, then waits until it took effect.</summary>
    /// <param name="folder">The folder to open.</param>
    /// <param name="path">The parsing name of the item in it.</param>
    /// <param name="verb">The command's canonical verb.</param>
    /// <param name="text">The command's text in the display language.</param>
    /// <param name="missing">What went wrong if the menu does not show the command.</param>
    /// <param name="changed">Whether the command took effect.</param>
    /// <param name="unchanged">What went wrong if it did not.</param>
    /// <exception cref="UiException">Explorer did not behave as expected.</exception>
    public static void Invoke(string folder, string path, string verb, string text, string missing, Func<bool> changed, string unchanged)
    {
        const int Attempts = 3;
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            if (TryInvoke(folder, path, verb, text, missing, changed, unchanged))
                return;
        }
        throw new UiException(missing);
    }

    /// <summary>
    /// Invokes a command in a new window, which it closes again. Explorer can select another app beside the one settle selected.
    /// Its menu is then for both, lacks some commands, and would carry out the others on both, so settle uses only a menu for
    /// the one app. Closing the window is what closes a wrong menu, so another try needs a new window.
    /// </summary>
    /// <returns>False if the menu was not for the app alone. Nothing was invoked then.</returns>
    /// <inheritdoc cref="Invoke"/>
    static bool TryInvoke(string folder, string path, string verb, string text, string missing, Func<bool> changed, string unchanged)
    {
        var ui = new UiAutomation();
        var before = ui.WindowHandles(ExplorerClass);
        IUIAutomationElement? window = null;
        try
        {
            var opened = Open(folder, before);
            window = UiAutomation.WaitFor(() => ui.Window(opened.Handle), TimeSpan.FromSeconds(30), "Explorer's window did not answer");
            UiAutomation.WaitFor(SelectedItem, TimeSpan.FromSeconds(30), "Explorer did not show the app");
            var menusBefore = ui.WindowHandles(MenuClass);

            // In shell:AppsFolder, the classic menu opens, whose items have only names. In a folder of shortcuts, Windows 11's
            // menu opens inside Explorer's window, and its items' IDs are the commands' verbs.
            // Explorer sometimes ignores the request, so it is repeated.
            IUIAutomationElement? command = null;
            var requested = false;
            UiAutomation.RepeatUntil(
                () => (command = ui.Find(window, UIA_CONTROLTYPE_ID.UIA_MenuItemControlTypeId, verb)
                    ?? ui.Windows(MenuClass).Where(m => !menusBefore.Contains(UiAutomation.Handle(m)))
                        .Select(m => ui.Find(m, UIA_CONTROLTYPE_ID.UIA_MenuItemControlTypeId, e => UiAutomation.Name(e) == text))
                        .FirstOrDefault(found => found is not null)) is not null
                    || requested && !IsOnlySelection(opened.View, path),
                () =>
                {
                    if (SelectedItem() is not { } item)
                        return false;
                    requested = true;
                    ((IUIAutomationElement3)item).ShowContextMenu();
                    return true;
                },
                TimeSpan.FromSeconds(4),
                TimeSpan.FromSeconds(30),
                missing);
            if (command is null || !IsOnlySelection(opened.View, path))
                return false;
            try
            {
                UiAutomation.Invoke(command);
            }
            catch (Exception e) when (UiAutomation.IsUiError(e))
            {
                // A slow Explorer can carry out the command and answer too late, so only whether it took effect counts.
            }
            UiAutomation.WaitUntil(changed, TimeSpan.FromSeconds(15), unchanged);
            return true;

            // The app's item, once it alone is selected. An index can change while Explorer is still filling the folder, and then
            // names another app's item, so each attempt reads it again, and only an item that is selected counts.
            IUIAutomationElement? SelectedItem() =>
                Select(opened.View, path) is { } id
                && ui.Find(window, UIA_CONTROLTYPE_ID.UIA_ListItemControlTypeId, id) is { } item
                && UiAutomation.IsSelected(item)
                && IsOnlySelection(opened.View, path) ? item : null;
        }
        finally
        {
            if (window is not null)
                UiAutomation.TryClose(window, unless: before);
        }
    }

    /// <summary>
    /// Opens a folder in a new Explorer window. Explorer can ignore the request, so it is repeated, but only after longer
    /// than a slow Explorer takes, because one that answers both requests leaves a second window open.
    /// </summary>
    static Opened Open(string folder, HashSet<nint> before)
    {
        const int Attempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            ShellProcess.Start("explorer.exe", $"\"{folder}\"");
            try
            {
                return UiAutomation.WaitFor(() => NewWindow(before), TimeSpan.FromSeconds(15), "Explorer did not open a window");
            }
            catch (UiException) when (attempt < Attempts)
            {
            }
        }
    }

    /// <summary>The Explorer window that opened since, with its view of the folder, or null if none has opened yet.</summary>
    internal static Opened? NewWindow(HashSet<nint> before)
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
        const uint SelectOnly = 0x1 | 0x4 | 0x8 | 0x10; // select, deselect the others, make it visible, focus it
        Select(view, path, SelectOnly);
        view.GetFocusedItem(out var index);
        return index >= 0 ? index.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    /// <param name="how">The shell's SVSI flags.</param>
    internal static void Select(IFolderView view, string path, uint how)
    {
        var item = ContextMenu.Item(path) ?? throw new UiException("the app is no longer installed");
        PInvoke.SHGetIDListFromObject(item, out var full).ThrowOnFailure();
        try
        {
            var child = PInvoke.ILFindLastID(full);
            view.SelectAndPositionItems(1, &child, null, how);
        }
        finally
        {
            PInvoke.CoTaskMemFree(full);
        }
    }

    /// <summary>Whether the item is selected in the window, and nothing else is.</summary>
    internal static bool IsOnlySelection(IFolderView view, string path)
    {
        view.ItemCount(_SVGIO.SVGIO_SELECTION, out var count);
        if (count != 1)
            return false;
        var id = typeof(IShellItemArray).GUID;
        view.Items(_SVGIO.SVGIO_SELECTION, &id, out var items);
        IShellItem selected;
        try
        {
            ComInterfaceMarshaller<IShellItemArray>.ConvertToManaged(items)!.GetItemAt(0, out selected);
        }
        finally
        {
            ComInterfaceMarshaller<IShellItemArray>.Free(items);
        }
        var item = ContextMenu.Item(path) ?? throw new UiException("the app is no longer installed");
        selected.Compare(item, (uint)_SICHINTF.SICHINT_CANONICAL, out var order);
        return order == 0;
    }

    internal sealed record Opened(nint Handle, IFolderView View);
}
