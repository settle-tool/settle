using Settle.Windows;

namespace Settle.Tests;

/// <summary>An in-memory environment: no test touches the real file system or machine.</summary>
internal sealed class FakeEnvironment
{
    public FakeEnvironment() => (RegionalFormats, Defender, Desktop) = (new(Registry), new(Registry), new(Registry));

    public Dictionary<string, string> Files { get; } = [];
    public StringWriter Stdout { get; } = new();
    public StringWriter Stderr { get; } = new();
    public int OsBuild { get; set; } = 26100;
    public FakeRegistry Registry { get; } = new();
    public FakeRegionalFormats RegionalFormats { get; }
    public FakeSettingsApp SettingsApp { get; } = new();
    public FakeStartMenu StartMenu { get; } = new();
    public FakeDesktopBackground Desktop { get; }
    public FakeTaskbar Taskbar { get; } = new();
    public FakeAppActions AppActions { get; } = new();
    /// <summary>The last run's menus, which the in-memory Start and taskbar do not use.</summary>
    public AppMenus? AppMenus { get; private set; }

    public FakeShortcuts Shortcuts { get; } = new();
    public FakeChromiumUi ChromiumUi { get; } = new();
    public FakeSearchEngines SearchEngines { get; } = new();
    public FakeHiddenBrowser HiddenBrowser { get; } = new();
    public FakeComponents Components { get; } = new();
    public FakeDefender Defender { get; }
    public FakeRunningPrograms Programs { get; } = new();

    /// <summary>The package families the account has.</summary>
    public HashSet<string> Packages { get; } = [];

    /// <summary>The package families that were uninstalled, in order.</summary>
    public List<string> RemovedPackages { get; } = [];

    /// <summary>What uninstalling a package family fails with.</summary>
    public Dictionary<string, Exception> PackageErrors { get; } = [];

    public string ProcessAccount { get; set; } = @"PC\alice";
    public string? SessionAccount { get; set; } = @"PC\alice";

    /// <summary>Whether settle runs with administrator rights, as machine files require.</summary>
    public bool Elevated { get; set; }

    /// <summary>Makes writing files fail as it does without permission.</summary>
    public bool FailFileWrites { get; set; }

    /// <summary>Folders that someone other than an administrator could have changed.</summary>
    public HashSet<string> UntrustedFolders { get; } = [];

    /// <summary>Folders settle made sure only administrators can change.</summary>
    public HashSet<string> Secured { get; } = [];

    /// <summary>Files another process holds, as a running browser holds its lockfile.</summary>
    public HashSet<string> HeldElsewhere { get; } = [];

    /// <summary>Files settle holds now.</summary>
    public HashSet<string> Held { get; } = [];

    /// <summary>Called before each file write, so tests can check what settle holds at that moment.</summary>
    public Action<string>? OnFileWrite { get; set; }

    public const string Sid = "S-1-5-21-1-2-3-1001";
    public const string DefaultProfile = @"C:\Users\Default";
    public const string LocalAppData = @"C:\Users\alice\AppData\Local";
    public const string UserStateFolder = @"C:\Users\alice\AppData\Local\settle";
    public const string UserState = UserStateFolder + @"\windows-user.state.json";
    public const string MachineStateFolder = @"C:\ProgramData\settle";
    public const string MachineState = MachineStateFolder + @"\windows-machine.state.json";

    public AppEnvironment ToAppEnvironment() => new(
        Files.ContainsKey,
        path => Files.TryGetValue(path, out var text) ? text : throw new FileNotFoundException(null, path),
        OsBuild,
        Registry,
        RegionalFormats,
        SettingsApp,
        StartMenu,
        Desktop,
        Taskbar,
        AppMenus = new AppMenus(_ => null, _ => false),
        AppActions,
        Shortcuts,
        ChromiumUi,
        SearchEngines,
        HiddenBrowser,
        Components,
        Defender,
        Programs,
        Packages.Contains,
        RemovePackage,
        () => new Accounts(ProcessAccount, SessionAccount, Elevated),
        () => Sid,
        Stdout,
        Stderr,
        UserStateFolder,
        MachineStateFolder,
        LocalAppData,
        () => DefaultProfile,
        Write,
        path => Files.Remove(path),
        Secure,
        path => HeldElsewhere.Contains(path) ? null : new Hold(Held, path));

    void RemovePackage(string family)
    {
        if (PackageErrors.TryGetValue(family, out var error))
            throw error;
        Assert.True(Packages.Remove(family), $"{family} is not installed.");
        RemovedPackages.Add(family);
    }

    void Secure(string folder)
    {
        if (UntrustedFolders.Contains(folder))
            throw new UnauthorizedAccessException($"{folder} could have been changed by another account.");
        Secured.Add(folder);
    }

    void Write(string path, string text)
    {
        OnFileWrite?.Invoke(path);
        Files[path] = FailFileWrites ? throw new UnauthorizedAccessException("Access is denied.") : text;
    }

    sealed class Hold : IDisposable
    {
        readonly HashSet<string> held;
        readonly string path;

        public Hold(HashSet<string> held, string path)
        {
            (this.held, this.path) = (held, path);
            Assert.True(held.Add(path));
        }

        public void Dispose() => Assert.True(held.Remove(path));
    }

    public int Run(params string[] args) => App.Run(args, ToAppEnvironment());

    /// <summary>Clears the output of earlier runs.</summary>
    public void ClearOutput()
    {
        Stdout.GetStringBuilder().Clear();
        Stderr.GetStringBuilder().Clear();
    }

    public const string UserSchema = """{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json" }""";
    public const string MachineSchema = """{ "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json" }""";
}
