using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Settle.Settings;
using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace Settle.Windows;

/// <summary>
/// Start's pins through the shell. Reading asks an app's context menu in this process, which changes nothing. Only Explorer may
/// use the menu's commands, so a change opens an Explorer window, selects the app's item there, and invokes the command in the
/// item's context menu through UI Automation.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
/// <param name="menus">The apps' menus, shared with the taskbar, which reads the same ones.</param>
internal sealed unsafe class WindowsStartMenu(AppMenus menus) : IStartMenu
{
    const string PinVerb = AppMenus.PinToStart;
    const string UnpinVerb = AppMenus.UnpinFromStart;

    public PinOffer? Offer(string appUserModelId)
    {
        try
        {
            if (menus.Verbs(appUserModelId) is not { } verbs)
                return null;
            return verbs.ContainsKey(UnpinVerb) ? PinOffer.Unpin : verbs.ContainsKey(PinVerb) ? PinOffer.Pin : PinOffer.Neither;
        }
        catch (Exception e) when (UiAutomation.IsUiError(e))
        {
            throw new SettingReadException($"the shell does not show the context menu of {appUserModelId} ({e.Message}).");
        }
    }

    public bool IsAnswering()
    {
        try
        {
            return menus.StartAnswers();
        }
        catch (Exception e) when (UiAutomation.IsUiError(e))
        {
            throw new SettingReadException($"the shell does not show the context menu of Settings ({e.Message}).");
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
        ExplorerMenu.Invoke(
            folder, path, verb, text, "the app's context menu did not open", changed, "the menu item was invoked, but Start did not change");
    });

    /// <summary>
    /// Where the app's context menu offers a command: its item in shell:AppsFolder, or else its shortcut in Start's Programs
    /// folders, which offers to pin Edge when the item does not. Also the command's text in the display language.
    /// </summary>
    static (string Path, string Folder, string Text)? Place(string appUserModelId, string verb)
    {
        var app = $@"{ContextMenu.AppsFolder}\{appUserModelId}";
        if (Text(app) is { } text)
            return (app, ContextMenu.AppsFolder, text);
        foreach (var shortcut in Shortcuts(appUserModelId))
        {
            if (Text(shortcut) is { } linkText)
                return (shortcut, Path.GetDirectoryName(shortcut)!, linkText);
        }
        return null;

        string? Text(string parsingName)
        {
            using var menu = ContextMenu.Of(parsingName);
            return menu?.Verbs.GetValueOrDefault(verb);
        }
    }

    /// <summary>
    /// Whether an app is installed, told without the shell's list of apps, which can lack one for a moment: a packaged app by its
    /// package, and a desktop app by its shortcut in Start, without which the shell need not list it.
    /// </summary>
    public static bool IsInstalled(string appUserModelId) => appUserModelId.Split('!') is [var family, _]
        ? Packages.IsInstalled(family)
        : Shortcuts(appUserModelId).Any();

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
            if (ContextMenu.Item(shortcut) is not IShellItem2 item)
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
}
