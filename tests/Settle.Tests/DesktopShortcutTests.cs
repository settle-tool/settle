using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>desktopShortcuts: windows-user, on the account's own desktop, and windows-machine, on the shared one, against in-memory ones.</summary>
public class DesktopShortcutTests
{
    const string EdgeKey = "windows-user:desktopShortcuts.microsoftEdge";
    const string EdgeProgram = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
    const string ChromeProgram = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
    const string StartFolder = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs";
    const string Desktop = @"C:\Users\alice\Desktop";

    static readonly Shortcut Edge = new($@"{Desktop}\Microsoft Edge.lnk", "MSEdge", EdgeProgram, "--source-shortcut-location=desktop");
    static readonly Shortcut Chrome = new($@"{Desktop}\Google Chrome.lnk", "Chrome", ChromeProgram, "");

    /// <summary>A PC with both browsers and their shortcuts, and a file with these settings.</summary>
    static FakeEnvironment With(string shortcuts)
    {
        var env = new FakeEnvironment();
        foreach (var browser in (ChromiumTests.Browser[])[ChromiumTests.Edge, ChromiumTests.Chrome])
            env.Registry.Set(new(RegistryRoot.LocalMachine, $@"SOFTWARE\WOW6432Node\{browser.ClientKey}", "pv"), new StringData("159.0.0.0"));
        env.Shortcuts.Files.AddRange([Edge, Chrome]);
        env.Shortcuts.Start.AddRange([Edge with { Path = $@"{StartFolder}\Microsoft Edge.lnk" }, Chrome with { Path = $@"{StartFolder}\Google Chrome.lnk" }]);
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "desktopShortcuts": { {{shortcuts}} } }
            """;
        return env;
    }

    [Theory]
    [InlineData("microsoftEdge", "Microsoft Edge")]
    [InlineData("googleChrome", "Google Chrome")]
    public void False_deletes_the_browser_s_shortcut_and_restore_copies_Start_s(string key, string name)
    {
        var env = With($"\"{key}\": false");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$@"delete {Desktop}\{name}.lnk"], env.Shortcuts.Changes);
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Single(env.Shortcuts.Changes);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal($@"copy {StartFolder}\{name}.lnk", env.Shortcuts.Changes[1]);
        Assert.Equal(2, env.Shortcuts.Files.Count);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    /// <summary>File names can be localized or changed, so the shortcut's ID decides.</summary>
    [Fact]
    public void A_renamed_shortcut_is_still_the_browser_s()
    {
        var env = With("\"microsoftEdge\": false");
        env.Shortcuts.Files[0] = Edge with { Path = $@"{Desktop}\Internet.lnk" };

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$@"delete {Desktop}\Internet.lnk"], env.Shortcuts.Changes);
    }

    /// <summary>These were made for something else: a web app, one profile, another channel, or by the user.</summary>
    [Theory]
    [InlineData("Chrome._crx_abc", ChromeProgram, "--app-id=abc")]
    [InlineData("Chrome", ChromeProgram, "--profile-directory=\"Profile 1\"")]
    [InlineData("ChromeBeta", @"C:\Program Files\Google\Chrome Beta\Application\chrome.exe", "")]
    [InlineData("Chrome", @"C:\Tools\launcher.exe", "")]
    [InlineData(null, ChromeProgram, "")]
    public void Other_shortcuts_are_left_alone(string? id, string target, string arguments)
    {
        var env = With("\"googleChrome\": false");
        env.Shortcuts.Files[1] = new($@"{Desktop}\Google Chrome.lnk", id, target, arguments);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Shortcuts.Changes);
    }

    [Fact]
    public void True_never_replaces_a_file_that_is_there()
    {
        var env = With("\"googleChrome\": true");
        env.Shortcuts.Files[1] = Chrome with { AppUserModelId = null };

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains("the desktop already has another shortcut named Google Chrome.lnk. Do it by hand: ", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Shortcuts.Changes);
    }

    [Fact]
    public void Without_a_shortcut_in_Start_true_lists_the_steps()
    {
        var env = With("\"microsoftEdge\": true");
        env.Shortcuts.Files.Clear();
        env.Shortcuts.Start.Clear();

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains($"{EdgeKey}: settle could not change this to true, because Start has no shortcut to copy. Do it by hand: ", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_the_browser_only_false_is_satisfied()
    {
        var off = With("\"googleChrome\": false");
        off.Registry.Delete(new(RegistryRoot.LocalMachine, $@"SOFTWARE\WOW6432Node\{ChromiumTests.Chrome.ClientKey}", "pv"));
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));

        var on = With("\"googleChrome\": true");
        on.Registry.Delete(new(RegistryRoot.LocalMachine, $@"SOFTWARE\WOW6432Node\{ChromiumTests.Chrome.ClientKey}", "pv"));
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains("this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>An elevated run with the browsers' shortcuts on the shared desktop too, and a windows-machine file with these settings.</summary>
    static FakeEnvironment WithShared(string shortcuts)
    {
        var env = With("\"microsoftEdge\": false");
        env.Elevated = true;
        env.Shortcuts.Shared.AddRange([Edge with { Path = $@"{FakeShortcuts.SharedDesktop}\Microsoft Edge.lnk" }, Chrome with { Path = $@"{FakeShortcuts.SharedDesktop}\Google Chrome.lnk" }]);
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "desktopShortcuts": { {{shortcuts}} } }
            """;
        return env;
    }

    [Theory]
    [InlineData("microsoftEdge", "Microsoft Edge")]
    [InlineData("googleChrome", "Google Chrome")]
    public void The_machine_file_changes_only_the_shared_desktop(string key, string name)
    {
        var env = WithShared($"\"{key}\": false");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal([$@"delete {FakeShortcuts.SharedDesktop}\{name}.lnk"], env.Shortcuts.Changes);
        Assert.Equal(2, env.Shortcuts.Files.Count);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal($@"copy {StartFolder}\{name}.lnk", env.Shortcuts.Changes[1]);
        Assert.Contains(env.Shortcuts.Shared, s => s.Path == $@"{FakeShortcuts.SharedDesktop}\{name}.lnk");
        Assert.Equal(2, env.Shortcuts.Files.Count);
    }

    [Fact]
    public void The_user_file_leaves_the_shared_desktop_alone()
    {
        var env = WithShared("");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$@"delete {Desktop}\Microsoft Edge.lnk"], env.Shortcuts.Changes);
        Assert.Equal(2, env.Shortcuts.Shared.Count);
    }

    /// <summary>OneDrive never holds the shared desktop, so no flag is needed.</summary>
    [Fact]
    public void The_shared_desktop_does_not_sync()
    {
        var env = WithShared("\"microsoftEdge\": false");
        env.Registry.Set(new(RegistryRoot.CurrentUser, @"Software\Microsoft\OneDrive\Accounts\Personal", "UserFolder"), new StringData(@"C:\Users\Public"));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Single(env.Shortcuts.Changes);
    }

    /// <summary>One account's own shortcut in Start may open a program that others cannot use.</summary>
    [Fact]
    public void The_shared_desktop_gets_only_a_shortcut_that_Start_has_for_everyone()
    {
        var env = WithShared("\"googleChrome\": true");
        env.Shortcuts.Shared.Clear();
        env.Shortcuts.OwnStart.AddRange(env.Shortcuts.Start);
        env.Shortcuts.Start.Clear();

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Contains("windows-machine:desktopShortcuts.googleChrome: settle could not change this to true, because Start has no shortcut to copy", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Shortcuts.Changes);
    }

    [Fact]
    public void A_browser_installed_for_one_account_does_not_belong_on_the_shared_desktop()
    {
        var version = new RegistryValueName(RegistryRoot.LocalMachine, $@"SOFTWARE\WOW6432Node\{ChromiumTests.Chrome.ClientKey}", "pv");
        var env = WithShared("\"googleChrome\": true");
        env.Registry.Delete(version);
        env.Registry.Set(new(RegistryRoot.CurrentUser, $@"Software\{ChromiumTests.Chrome.ClientKey}", "pv"), new StringData("159.0.0.0"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Contains("this PC does not have the feature", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>OneDrive can back up the desktop, and then a shortcut deleted here goes from the user's other PCs too.</summary>
    [Theory]
    [InlineData(@"C:\Users\alice\OneDrive\Desktop", true)]
    [InlineData(@"c:\users\alice\onedrive\Desktop", true)]
    [InlineData(@"C:\Users\alice\OneDrive - Contoso\Desktop", false)]
    [InlineData(Desktop, false)]
    public void A_desktop_that_OneDrive_syncs_needs_a_flag(string desktop, bool syncs)
    {
        var env = With("\"microsoftEdge\": false");
        env.Shortcuts.OwnDesktop = desktop;
        env.Registry.Set(new(RegistryRoot.CurrentUser, @"Software\Microsoft\OneDrive\Accounts\Personal", "UserFolder"), new StringData(@"C:\Users\alice\OneDrive"));
        env.Registry.Set(new(RegistryRoot.CurrentUser, @"Software\Microsoft\OneDrive\Accounts\Business1", "DisplayName"), new StringData("x"));

        Assert.Equal(syncs ? ExitCodes.Incomplete : ExitCodes.Success, env.Run("apply", "u.json"));
        if (!syncs)
            return;
        Assert.Contains("Add --allow-sync", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Shortcuts.Changes);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-sync", "u.json"));
        Assert.Single(env.Shortcuts.Changes);
    }
}
