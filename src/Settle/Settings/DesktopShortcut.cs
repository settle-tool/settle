using Settle.Chromium;
using Settle.Files;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// Whether a browser's own shortcut is on the account's own desktop or the shared one. Installers give it the browser's app user model ID, which no language or
/// renaming changes. A new one is a copy of the browser's shortcut in Start, which has the same ID, program, and icon.
/// </summary>
/// <param name="app">The app user model ID of the browser itself; its web apps and other channels have others.</param>
internal sealed class DesktopShortcut(string id, ChromiumBrowser browser, string app, DesktopOwner owner) : Setting
{
    public static DesktopShortcut Edge(DesktopOwner owner) => new("microsoftEdge", ChromiumBrowser.Edge, "MSEdge", owner);
    public static DesktopShortcut Chrome(DesktopOwner owner) => new("googleChrome", ChromiumBrowser.Chrome, "Chrome", owner);

    const string OneDriveAccounts = @"Software\Microsoft\OneDrive\Accounts";

    public override FileType FileType => owner == DesktopOwner.EveryAccount ? FileType.WindowsMachine : FileType.WindowsUser;
    public override string Key => $"desktopShortcuts.{id}";
    public override SettingType Type => SettingType.Boolean;

    /// <summary>A browser that one account installed for itself has no place on every account's desktop.</summary>
    public override bool IsPresent(SettingContext context) =>
        owner == DesktopOwner.EveryAccount ? browser.IsInstalledForEveryone(context) : browser.IsInstalled(context);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>OneDrive can hold an account's own desktop, and then deletes and adds the user's shortcuts on other PCs too.</summary>
    public override bool Syncs => owner == DesktopOwner.ThisAccount;

    public override bool WouldSync(SettingContext context) => Syncs && context.Registry.SubKeyNames(RegistryRoot.CurrentUser, OneDriveAccounts)
        .Select(account => context.Registry.Read(new(RegistryRoot.CurrentUser, $@"{OneDriveAccounts}\{account}", "UserFolder")))
        .Any(folder => folder is StringData { Value: { Length: > 0 } path }
            && context.Shortcuts.Desktop(owner).StartsWith(path.TrimEnd('\\') + @"\", StringComparison.OrdinalIgnoreCase));

    public override Reading Read(SettingContext context)
    {
        var value = context.Shortcuts.OnDesktop(owner).Any(IsBrowser) ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public override void Write(SettingContext context, Value? stored)
    {
        var shortcuts = context.Shortcuts;
        if (stored == BoolValue.False)
        {
            foreach (var shortcut in shortcuts.OnDesktop(owner).Where(IsBrowser))
                shortcuts.Delete(shortcut);
        }
        else if (stored == BoolValue.True)
        {
            var source = shortcuts.InStart(owner).FirstOrDefault(IsBrowser) ?? throw new ByHandException("Start has no shortcut to copy");
            var name = Path.GetFileName(source.Path);
            if (shortcuts.OnDesktop(owner).Any(s => Path.GetFileName(s.Path).Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw new ByHandException($"the desktop already has another shortcut named {name}");
            shortcuts.CopyToDesktop(source, owner);
        }
        else
        {
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        }
    }

    /// <summary>Chrome gives a shortcut it makes for one profile the same ID, but restore could not make that one again.</summary>
    bool IsBrowser(Shortcut shortcut) => string.Equals(shortcut.AppUserModelId, app, StringComparison.OrdinalIgnoreCase)
        && Path.GetFileName(shortcut.Target).Equals(browser.ProgramName, StringComparison.OrdinalIgnoreCase)
        && !shortcut.Arguments.Contains("--profile-directory", StringComparison.OrdinalIgnoreCase);
}
