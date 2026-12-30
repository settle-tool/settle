using System.Runtime.Versioning;
using Settle.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Settle.Windows;

/// <summary>
/// The taskbar's pins through the shell. An app's context menu offers to unpin it while it is pinned, and any program may use
/// that command. Only Explorer's own menu offers to pin an app.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
/// <param name="menus">The apps' menus, shared with Start, which reads the same ones.</param>
internal sealed unsafe class WindowsTaskbar(AppMenus menus) : ITaskbar
{
    const string PinVerb = "taskbarpin";
    const string UnpinVerb = "taskbarunpin";

    /// <summary>The text of Explorer's command to pin an app, "Pin to tas&amp;kbar" in English.</summary>
    const string PinText = "@shell32.dll,-5386";

    public bool? IsPinned(string appUserModelId)
    {
        try
        {
            return menus.Verbs(appUserModelId)?.ContainsKey(UnpinVerb);
        }
        catch (Exception e) when (UiAutomation.IsUiError(e))
        {
            throw new SettingReadException($"the shell does not show the context menu of {appUserModelId} ({e.Message}).");
        }
    }

    public void Unpin(string appUserModelId)
    {
        try
        {
            using var menu = ContextMenu.Of(Item(appUserModelId));
            if (menu is null || !menu.Verbs.ContainsKey(UnpinVerb))
                return; // uninstalled or unpinned meanwhile
            menu.Invoke(UnpinVerb);
        }
        catch (Exception e) when (UiAutomation.IsUiError(e))
        {
            throw new ByHandException($"the taskbar did not unpin it ({e.Message})");
        }
        UiAutomation.WaitUntil(() => IsPinned(appUserModelId) is not true, TimeSpan.FromSeconds(10), "the taskbar did not unpin it");
    }

    public void PinInExplorer(string appUserModelId) => UiAutomation.Run(() => ExplorerMenu.Invoke(
        ContextMenu.AppsFolder,
        Item(appUserModelId),
        PinVerb,
        ContextMenu.WithoutAccessKey(ShellText(PinText)),
        "the app's context menu did not offer \"Pin to taskbar\"",
        () => IsPinned(appUserModelId) is true,
        "the menu item was invoked, but the taskbar did not change"));

    static string Item(string appUserModelId) => $@"{ContextMenu.AppsFolder}\{appUserModelId}";

    /// <summary>A text of Windows' own, in the display language.</summary>
    static string ShellText(string source)
    {
        var text = stackalloc char[260];
        fixed (char* name = source)
            PInvoke.SHLoadIndirectString(name, new PWSTR(text), 260, null).ThrowOnFailure();
        return new string(text);
    }
}
