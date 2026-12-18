using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// --allow-browser-close: settle ends a browser that runs only in the background, through Startup boost or background apps,
/// and takes its lockfile at once. A browser with a window may hold unsaved work, so settle never ends that one.
/// </summary>
public class BrowserCloseTests
{
    public static TheoryData<string> Browsers => ChromiumTests.Browsers;

    static string Program(ChromiumTests.Browser b) => b.Type == "edge"
        ? @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
        : @"C:\Program Files\Google\Chrome\Application\chrome.exe";

    /// <summary>A browser that runs and holds its lockfile until settle ends it, and a file that would change doNotTrack.</summary>
    static FakeEnvironment Running(ChromiumTests.Browser b, bool window, string value = "true")
    {
        var env = ChromiumTests.With(b, value, "{}");
        var program = Program(b);
        env.Registry.Set(
            new(RegistryRoot.LocalMachine, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{Path.GetFileName(program)}", ""),
            new StringData(program));
        env.HeldElsewhere.Add(b.Lockfile);
        env.Programs.Running[program] = window;
        env.Programs.OnEnd = _ => env.HeldElsewhere.Remove(b.Lockfile);
        return env;
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void In_the_background_settle_names_the_flag(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = Running(b, window: false);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            $"{b.Name} is running in the background, so settle changed nothing. Add --allow-browser-close to let settle end it, or end it in Task Manager.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Programs.Ended);
        Assert.Equal("{}", env.Files[b.Preferences()]);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void With_the_flag_settle_ends_a_browser_in_the_background_and_holds_its_lockfile(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = Running(b, window: false);
        var held = new List<bool>();
        env.OnFileWrite = _ => held.Add(env.Held.Contains(b.Lockfile));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-browser-close", "b.json"));
        Assert.Equal([Program(b)], env.Programs.Ended);
        Assert.Equal([true, true], held); // the state file, then the preferences
        Assert.Equal("""{"enable_do_not_track":true}""", env.Files[b.Preferences()]);
        Assert.Empty(env.Held);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_browser_with_a_window_is_never_ended(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = Running(b, window: true);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-browser-close", "b.json"));
        Assert.Equal($"{b.Name} is running, so settle changed nothing. Close it, then run settle again.", env.Stderr.ToString().Trim());
        Assert.Empty(env.Programs.Ended);
        Assert.Equal("{}", env.Files[b.Preferences()]);
    }

    /// <summary>A browser settle cannot find among the programs in its session counts as one with a window.</summary>
    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_held_lockfile_without_a_program_settle_can_see_is_never_ended(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = Running(b, window: false);
        env.Programs.Running.Clear();

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-browser-close", "b.json"));
        Assert.Equal($"{b.Name} is running, so settle changed nothing. Close it, then run settle again.", env.Stderr.ToString().Trim());
        Assert.Empty(env.Programs.Ended);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_browser_that_starts_again_at_once_stops_the_run(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = Running(b, window: false);
        env.Programs.OnEnd = null; // something holds the lockfile again before settle can take it

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-browser-close", "b.json"));
        Assert.StartsWith($"{b.Name} kept running after settle ended it, so settle changed nothing.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal([Program(b)], env.Programs.Ended);
        Assert.Equal("{}", env.Files[b.Preferences()]);
        Assert.False(env.Files.ContainsKey(b.State()));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Restore_ends_a_browser_in_the_background_too(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = Running(b, window: false);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-browser-close", "b.json"));
        env.HeldElsewhere.Add(b.Lockfile);
        env.Programs.Running[Program(b)] = false;

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Contains("--allow-browser-close", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-browser-close"));
        Assert.Equal("{}", env.Files[b.Preferences()]);
        Assert.Equal([Program(b), Program(b)], env.Programs.Ended);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Nothing_is_ended_when_nothing_would_change(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = Running(b, window: false, value: "false");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-browser-close", "b.json"));
        Assert.Empty(env.Programs.Ended);
    }
}
