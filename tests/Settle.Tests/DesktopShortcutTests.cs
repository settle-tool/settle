using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-user desktopShortcuts, the browsers' shortcuts on the account's own desktop, against in-memory ones.</summary>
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

    /// <summary>OneDrive can back up the desktop, and then a shortcut deleted here goes from the user's other PCs too.</summary>
    [Theory]
    [InlineData(@"C:\Users\alice\OneDrive\Desktop", true)]
    [InlineData(@"c:\users\alice\onedrive\Desktop", true)]
    [InlineData(@"C:\Users\alice\OneDrive - Contoso\Desktop", false)]
    [InlineData(Desktop, false)]
    public void A_desktop_that_OneDrive_syncs_needs_a_flag(string desktop, bool syncs)
    {
        var env = With("\"microsoftEdge\": false");
        env.Shortcuts.Desktop = desktop;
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
