using Settle.Chromium;
using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Which browsers have their shortcut on the account's own desktop. One on the shared desktop is every account's.</summary>
internal static class DesktopShortcuts
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new DesktopShortcut("microsoftEdge", ChromiumBrowser.Edge, "MSEdge"),
        new DesktopShortcut("googleChrome", ChromiumBrowser.Chrome, "Chrome"),
    ];
}

/// <summary>
/// Whether a browser's own shortcut is on the desktop. Installers give it the browser's app user model ID, which no language or
/// renaming changes. A new one is a copy of the browser's shortcut in Start, which has the same ID, program, and icon.
/// </summary>
/// <param name="app">The app user model ID of the browser itself; its web apps and other channels have others.</param>
internal sealed class DesktopShortcut(string id, ChromiumBrowser browser, string app) : Setting
{
    const string OneDriveAccounts = @"Software\Microsoft\OneDrive\Accounts";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => $"desktopShortcuts.{id}";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => browser.IsInstalled(context);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>OneDrive can hold the desktop, and then deletes and adds the user's shortcuts on other PCs too.</summary>
    public override bool Syncs => true;

    public override bool WouldSync(SettingContext context) => context.Registry.SubKeyNames(RegistryRoot.CurrentUser, OneDriveAccounts)
        .Select(account => context.Registry.Read(new(RegistryRoot.CurrentUser, $@"{OneDriveAccounts}\{account}", "UserFolder")))
        .Any(folder => folder is StringData { Value: { Length: > 0 } path }
            && context.Shortcuts.Desktop.StartsWith(path.TrimEnd('\\') + @"\", StringComparison.OrdinalIgnoreCase));

    public override Reading Read(SettingContext context)
    {
        var value = context.Shortcuts.OnDesktop().Any(IsBrowser) ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public override void Write(SettingContext context, Value? stored)
    {
        var shortcuts = context.Shortcuts;
        if (stored == BoolValue.False)
        {
            foreach (var shortcut in shortcuts.OnDesktop().Where(IsBrowser))
                shortcuts.Delete(shortcut);
        }
        else if (stored == BoolValue.True)
        {
            var source = shortcuts.InStart().FirstOrDefault(IsBrowser) ?? throw new ByHandException("Start has no shortcut to copy");
            var name = Path.GetFileName(source.Path);
            if (shortcuts.OnDesktop().Any(s => Path.GetFileName(s.Path).Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw new ByHandException($"the desktop already has another shortcut named {name}");
            shortcuts.CopyToDesktop(source);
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
