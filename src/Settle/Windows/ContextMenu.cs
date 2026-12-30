using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Settle.Windows;

/// <summary>The context menu of an item in the shell, such as an app, read in this process, which shows nothing.</summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed unsafe class ContextMenu : IDisposable
{
    /// <summary>The folder of all apps, whose items are named by their app user model IDs.</summary>
    public const string AppsFolder = "shell:AppsFolder";

    const int FileNotFound = unchecked((int)0x80070002);

    readonly HMENU handle = PInvoke.CreatePopupMenu();
    readonly Dictionary<string, string> verbs = new(StringComparer.OrdinalIgnoreCase);

    ContextMenu(IShellItem item)
    {
        try
        {
            item.BindToHandler(null, PInvoke.BHID_SFUIObject, out IContextMenu menu);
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
                verbs.TryAdd(new string(verb), WithoutAccessKey(new string(text)));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>The canonical verbs of the menu's commands, with the text of each in the display language.</summary>
    public IReadOnlyDictionary<string, string> Verbs => verbs;

    /// <summary>The menu of the item with a parsing name, or null if there is no such item.</summary>
    public static ContextMenu? Of(string parsingName) => Item(parsingName) is { } item ? new(item) : null;

    /// <summary>The shell's item for a parsing name, or null if there is none.</summary>
    public static IShellItem? Item(string parsingName)
    {
        var result = PInvoke.SHCreateItemFromParsingName(parsingName, null, out IShellItem item);
        if (result.Value == FileNotFound)
            return null;
        result.ThrowOnFailure();
        return item;
    }

    /// <summary>A menu item's text as UI Automation names it: without the "&amp;" that marks its access key.</summary>
    public static string WithoutAccessKey(string text) => text.Replace("&&", "\0", StringComparison.Ordinal)
        .Replace("&", "", StringComparison.Ordinal).Replace("\0", "&", StringComparison.Ordinal);

    public void Dispose() => PInvoke.DestroyMenu(handle);
}
