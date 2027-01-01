using System.Diagnostics;
using Settle.Chromium;
using Settle.Windows;

namespace Settle;

/// <param name="Process">The account settle runs as, for example PC\alice.</param>
/// <param name="Session">The account signed in to settle's session, or null if none is.</param>
/// <param name="Elevated">Whether settle runs with administrator rights.</param>
internal sealed record Accounts(string Process, string? Session, bool Elevated);

/// <summary>Everything settle reads from its surroundings, so tests can supply their own.</summary>
/// <param name="ReadAllText">Reads a text file. If another process is using it, tries again for a moment before failing.</param>
/// <param name="AppMenus">The apps' context menus, which StartMenu and Taskbar read. Each is kept until settle starts to write.</param>
/// <param name="PackageInstalled">Whether the signed-in account has a package of this package family.</param>
/// <param name="RemovePackage">Uninstalls a package family for the signed-in account only, or throws a ByHandException.</param>
/// <param name="GetUserSid">The security identifier of the account settle runs as, which names its keys under HKLM.</param>
/// <param name="UserStateFolder">The folder that holds the user scope's state files.</param>
/// <param name="MachineStateFolder">The folder that holds the machine scope's state files.</param>
/// <param name="SecureFolder">
/// Creates a folder that only administrators can change, or verifies that an existing one is. Throws if someone else could
/// have changed what is in it.
/// </param>
/// <param name="LocalAppDataFolder">The signed-in account's local application data folder, which holds the browsers' profiles.</param>
/// <param name="DefaultProfileFolder">The Default profile's folder, which new accounts' profiles are copied from.</param>
/// <param name="WriteAllTextAtomically">Replaces a file's contents in one step, creating its folder if needed.</param>
/// <param name="HoldFile">
/// Creates a file that no other process can open for writing until it is disposed, which deletes it. Null if another
/// process already holds it.
/// </param>
internal sealed record AppEnvironment(
    Func<string, bool> FileExists,
    Func<string, string> ReadAllText,
    int OsBuild,
    IRegistry Registry,
    IRegionalFormats RegionalFormats,
    ISettingsApp SettingsApp,
    IStartMenu StartMenu,
    IDesktopBackground Desktop,
    ITaskbar Taskbar,
    AppMenus AppMenus,
    IAppActions AppActions,
    IShortcuts Shortcuts,
    IChromiumUi ChromiumUi,
    ISearchEngines SearchEngines,
    IHiddenBrowser HiddenBrowser,
    IComponents Components,
    IDefender Defender,
    IRunningPrograms Programs,
    Func<string, bool> PackageInstalled,
    Action<string> RemovePackage,
    Func<Accounts> GetAccounts,
    Func<string> GetUserSid,
    TextWriter Stdout,
    TextWriter Stderr,
    string UserStateFolder,
    string MachineStateFolder,
    string LocalAppDataFolder,
    Func<string> DefaultProfileFolder,
    Action<string, string> WriteAllTextAtomically,
    Action<string> DeleteFile,
    Action<string> SecureFolder,
    Func<string, IDisposable?> HoldFile)
{
    public static AppEnvironment Real() => Real(new AppMenus(
        app => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? ContextMenu.VerbsOf(app) : throw new PlatformNotSupportedException(),
        app => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? WindowsStartMenu.IsInstalled(app) : throw new PlatformNotSupportedException()));

    static AppEnvironment Real(AppMenus menus) => new(
        File.Exists,
        ReadSharedText,
        OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0,
        OperatingSystem.IsWindows() ? new WindowsRegistry() : new NoRegistry(),
        OperatingSystem.IsWindows() ? new WindowsRegionalFormats() : new NoRegionalFormats(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsSettingsApp() : new NoSettingsApp(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsStartMenu(menus) : new NoStartMenu(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsDesktopBackground() : new NoDesktopBackground(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsTaskbar(menus) : new NoTaskbar(),
        menus,
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsAppActions() : new NoAppActions(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsShortcuts() : new NoShortcuts(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsChromiumUi() : new NoChromiumUi(),
        new WebDataSearchEngines(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsHiddenBrowser(new WindowsRegistry()) : new NoHiddenBrowser(),
        OperatingSystem.IsWindows() ? new WindowsComponents() : new NoComponents(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsDefender() : new NoDefender(),
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? new WindowsRunningPrograms() : new NoRunningPrograms(),
        family => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? Packages.IsInstalled(family) : throw new PlatformNotSupportedException(),
        family =>
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                throw new PlatformNotSupportedException();
            Packages.Remove(family);
        },
        () => OperatingSystem.IsWindows() ? Session.Accounts() : throw new PlatformNotSupportedException(),
        () => OperatingSystem.IsWindows() ? Session.UserSid() : throw new PlatformNotSupportedException(),
        Console.Out,
        Console.Error,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "settle"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "settle"),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        () => OperatingSystem.IsWindows() ? Profiles.DefaultFolder() : throw new PlatformNotSupportedException(),
        WriteAtomically,
        File.Delete,
        path => { if (OperatingSystem.IsWindows()) ProtectedFolder.Ensure(path); },
        Hold);

    const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>
    /// Reads a file that another process may be using, such as a browser saving its settings: while it is in use, tries again for
    /// up to two seconds. Sharing delete access lets the other process replace the file meanwhile, which leaves this read with the
    /// old contents, whole. Write access is not shared, because the file could then be read half-written.
    /// </summary>
    static string ReadSharedText(string path)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
                return reader.ReadToEnd();
            }
            catch (IOException e) when (e.HResult == SharingViolation && waited.Elapsed < TimeSpan.FromSeconds(2))
            {
                Thread.Sleep(50);
            }
        }
    }

    /// <summary>Writes a temporary file next to the target, then renames it over the target.</summary>
    static void WriteAtomically(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }

    static FileStream? Hold(string path)
    {
        try
        {
            return new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException e) when (e.HResult == SharingViolation)
        {
            return null;
        }
    }

    /// <summary>Stands in off Windows, where settle refuses to run before touching any setting.</summary>
    sealed class NoRegistry : IRegistry
    {
        public bool KeyExists(RegistryRoot root, string key) => throw new PlatformNotSupportedException();
        public IReadOnlyList<string> ValueNames(RegistryRoot root, string key) => throw new PlatformNotSupportedException();
        public IReadOnlyList<string> SubKeyNames(RegistryRoot root, string key) => throw new PlatformNotSupportedException();
        public RegistryData? Read(RegistryValueName value) => throw new PlatformNotSupportedException();
        public void Write(RegistryValueName value, RegistryData data) => throw new PlatformNotSupportedException();
        public void Delete(RegistryValueName value) => throw new PlatformNotSupportedException();
        public void DeleteKey(RegistryRoot root, string key) => throw new PlatformNotSupportedException();
        public IDisposable LoadHive(string file, string name) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoRegionalFormats : IRegionalFormats
    {
        public string LocaleDefault(RegionalFormatType type) => throw new PlatformNotSupportedException();
        public string LocaleDefault(RegionalFormatType type, string locale) => throw new PlatformNotSupportedException();
        public void Set(RegionalFormatType type, string format) => throw new PlatformNotSupportedException();
        public void NotifyChanged() => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoSettingsApp : ISettingsApp
    {
        public void Flip(string uri, string automationId, bool on, Func<bool> changed) => throw new PlatformNotSupportedException();
        public void Choose(string uri, string automationId, string command, Func<bool> changed) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoStartMenu : IStartMenu
    {
        public PinOffer? Offer(string appUserModelId) => throw new PlatformNotSupportedException();
        public bool IsAnswering() => throw new PlatformNotSupportedException();
        public void ChangeInExplorer(string appUserModelId, bool pin, Func<bool> changed) => throw new PlatformNotSupportedException();
        public void RequestPin(string appUserModelId, Func<bool> changed) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoDesktopBackground : IDesktopBackground
    {
        public string SpotlightPicture => throw new PlatformNotSupportedException();
        public ShownBackground Shown() => throw new PlatformNotSupportedException();
        public void ShowPicture(string? file) => throw new PlatformNotSupportedException();
        public void ShowColor() => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoTaskbar : ITaskbar
    {
        public bool? IsPinned(string appUserModelId) => throw new PlatformNotSupportedException();
        public void Unpin(string appUserModelId) => throw new PlatformNotSupportedException();
        public void PinInExplorer(string appUserModelId) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoAppActions : IAppActions
    {
        public bool IsOff(string family) => throw new PlatformNotSupportedException();
        public void Set(string family, bool off) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoShortcuts : IShortcuts
    {
        public string Desktop(DesktopOwner owner) => throw new PlatformNotSupportedException();
        public IReadOnlyList<Shortcut> OnDesktop(DesktopOwner owner) => throw new PlatformNotSupportedException();
        public IReadOnlyList<Shortcut> InStart(DesktopOwner owner) => throw new PlatformNotSupportedException();
        public void Delete(Shortcut shortcut) => throw new PlatformNotSupportedException();
        public void CopyToDesktop(Shortcut shortcut, DesktopOwner owner) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoChromiumUi : IChromiumUi
    {
        public void RemoveExtension(string program, string profile, string uri, string automationId, Func<bool> removed) =>
            throw new PlatformNotSupportedException();
        public void SetSynced(string program, string profile, IReadOnlyList<SyncedSwitch> switches) =>
            throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoHiddenBrowser : IHiddenBrowser
    {
        public IReadOnlySet<int>? BuiltInEngines(ChromiumBrowser browser, string program, long country) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoComponents : IComponents
    {
        public ComponentState? Feature(string name) => throw new PlatformNotSupportedException();
        public IReadOnlyDictionary<string, ComponentState> Capabilities() => throw new PlatformNotSupportedException();
        public bool Add(ComponentKind kind, string name) => throw new PlatformNotSupportedException();
        public bool Remove(ComponentKind kind, string name) => throw new PlatformNotSupportedException();
        public void Close() { }
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoDefender : IDefender
    {
        public void Set(string preference, byte? value) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoRunningPrograms : IRunningPrograms
    {
        public ProgramState State(string program) => throw new PlatformNotSupportedException();
        public void End(string program) => throw new PlatformNotSupportedException();
    }
}
