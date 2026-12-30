using Settle.Results;

namespace Settle.Tests;

/// <summary>taskbar.pins, which unpins apps directly and pins them through Explorer, against an in-memory taskbar.</summary>
public class TaskbarPinsTests
{
    internal const string Edge = "MSEdge";
    internal const string Store = "Microsoft.WindowsStore_8wekyb3d8bbwe!App";
    const string Outlook = "Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows";
    const string Copilot = "Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe!Microsoft.MicrosoftOfficeHub";
    const string OlderCopilot = "Microsoft.Copilot_8wekyb3d8bbwe!App";
    const string EdgeKey = "windows-user:taskbar.pins.microsoftEdge";
    const string UnpinEdgeSteps = "Taskbar > Microsoft Edge > Unpin from taskbar";
    const string PinEdgeSteps = "Start > All > Microsoft Edge > More > Pin to taskbar";

    const string PinEdgeListed =
        $"{EdgeKey}: settle can change this to true only through the UI. Add --allow-uia to allow that, or do it by hand: {PinEdgeSteps}.";

    /// <summary>All four apps installed and pinned, and a file with these pins.</summary>
    static FakeEnvironment With(string pins)
    {
        var env = new FakeEnvironment();
        foreach (var app in (string[])[Edge, Outlook, Store, Copilot])
            env.Taskbar.Apps[app] = true;
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "taskbar": { "pins": { {{pins}} } } }
            """;
        return env;
    }

    [Theory]
    [InlineData(true, "true", "false")]
    [InlineData(false, "false", "true")]
    public void Check_reads_whether_the_app_is_pinned(bool pinned, string value, string other)
    {
        var env = With($"\"microsoftEdge\": {value}");
        env.Taskbar.Apps[Edge] = pinned;
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        env = With($"\"microsoftEdge\": {other}");
        env.Taskbar.Apps[Edge] = pinned;
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal($"{EdgeKey}: is {value}; the file wants {other}.", env.Stderr.ToString().Trim());
        Assert.Empty(env.Taskbar.Changes);
    }

    [Fact]
    public void Apply_unpins_directly_without_a_flag()
    {
        var env = With("\"microsoftEdge\": false, \"outlook\": false, \"microsoftStore\": false, \"copilot\": false");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "u.json"));
        Assert.Equal([$"unpin {Edge}", $"unpin {Outlook}", $"unpin {Store}", $"unpin {Copilot}"], env.Taskbar.Changes);
        Assert.Empty(env.Stderr.ToString());
        Assert.Contains($"{EdgeKey}: true -> false", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));

        env.Taskbar.Changes.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Empty(env.Taskbar.Changes);
    }

    /// <summary>A pin on the taskbar says nothing about one in Start, and the other way round.</summary>
    [Fact]
    public void Start_and_the_taskbar_are_separate()
    {
        var env = With("\"microsoftEdge\": false");
        env.StartMenu.Apps[Edge] = Settle.Windows.PinOffer.Unpin;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.StartMenu.Changes);
    }

    [Fact]
    public void An_app_that_is_not_installed_satisfies_false_and_cannot_be_pinned()
    {
        var env = With("\"outlook\": false");
        env.Taskbar.Apps.Remove(Outlook);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));

        env = With("\"outlook\": true");
        env.Taskbar.Apps.Remove(Outlook);
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal(
            "windows-user:taskbar.pins.outlook: this PC does not have the feature, so true cannot take effect.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Taskbar.Changes);
    }

    [Fact]
    public void Pinning_goes_through_Explorer_and_needs_the_flag()
    {
        var env = With("\"microsoftEdge\": true");
        env.Taskbar.Apps[Edge] = false;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal(PinEdgeListed, env.Stderr.ToString().Trim());
        Assert.Empty(env.Taskbar.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal([$"explorer pin {Edge}"], env.Taskbar.Changes);
    }

    /// <summary>Copilot has been two apps, and a PC may have either or both.</summary>
    [Fact]
    public void Copilot_is_pinned_while_either_app_is_and_false_unpins_both()
    {
        var env = With("\"copilot\": false");
        env.Taskbar.Apps[Copilot] = false;
        env.Taskbar.Apps[OlderCopilot] = true;
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));

        env.Taskbar.Apps[Copilot] = true;
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$"unpin {Copilot}", $"unpin {OlderCopilot}"], env.Taskbar.Changes);
    }

    [Theory]
    [InlineData(true, Copilot)]
    [InlineData(false, OlderCopilot)]
    public void True_pins_the_first_Copilot_that_is_installed(bool current, string pinned)
    {
        var env = With("\"copilot\": true");
        env.Taskbar.Apps[OlderCopilot] = false;
        if (current)
            env.Taskbar.Apps[Copilot] = false;
        else
            env.Taskbar.Apps.Remove(Copilot);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal([$"explorer pin {pinned}"], env.Taskbar.Changes);
    }

    [Fact]
    public void When_the_taskbar_keeps_a_pin_apply_lists_the_steps()
    {
        var env = With("\"microsoftEdge\": false");
        env.Taskbar.KeepsPins = true;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal(
            $"{EdgeKey}: settle could not change this to false, because the taskbar did not unpin it. Do it by hand: {UnpinEdgeSteps}.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void When_Explorer_fails_apply_says_why_and_lists_the_steps()
    {
        var env = With("\"microsoftEdge\": true");
        env.Taskbar.Apps[Edge] = false;
        env.Taskbar.ExplorerFails = true;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal(
            $"{EdgeKey}: settle could not change this to true, because Explorer did not show the app. Do it by hand: {PinEdgeSteps}.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Restore_needs_the_flag_to_pin_an_app_again()
    {
        var env = With("\"microsoftEdge\": false");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        env.Taskbar.Changes.Clear();
        env.ClearOutput();

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Equal(PinEdgeListed, env.Stderr.ToString().Trim());
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-uia"));
        Assert.Equal([$"explorer pin {Edge}"], env.Taskbar.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Restore_unpins_directly()
    {
        var env = With("\"microsoftEdge\": true");
        env.Taskbar.Apps[Edge] = false;
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        env.Taskbar.Changes.Clear();

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([$"unpin {Edge}"], env.Taskbar.Changes);
    }
}
