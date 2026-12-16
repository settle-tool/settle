using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Settings that settle changes through the UI, and only with --allow-uia, through taskbar.widgets, against an in-memory
/// registry and Settings app.
/// </summary>
public class UiaTests
{
    internal const string Key = "windows-user:taskbar.widgets";
    internal const string Package = "MicrosoftWindows.Client.WebExperience_cw5n1h2txyewy";
    const string Toggle = "ms-settings:taskbar SystemSettings_DesktopTaskbar_Da_ToggleSwitch";
    const string Steps = "Settings > Personalization > Taskbar > Taskbar items > Widgets (ms-settings:taskbar)";

    internal static readonly RegistryValueName TaskbarDa = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa");
    static readonly RegistryValueName Policy = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");

    /// <summary>A PC with Widgets, stored on, off, or not at all, and a file that asks for a value.</summary>
    static FakeEnvironment With(string value, bool? stored)
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(0));
        env.Packages.Add(Package);
        if (stored is { } on)
            env.Registry.Set(TaskbarDa, new DwordData(on ? 1u : 0u));
        env.SettingsApp.OnFlip = to => env.Registry.Set(TaskbarDa, new DwordData(to ? 1u : 0u));
        env.Files["w.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "taskbar": { "widgets": {{value}} } }
            """;
        return env;
    }

    static string Listed(string value) =>
        $"{Key}: settle can change this to {value} only through the UI. Add --allow-uia to allow that, or do it by hand: {Steps}.";

    /// <summary>Widgets turned off by settle over what was stored before.</summary>
    static FakeEnvironment Applied(bool? original)
    {
        var env = With("false", original);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "w.json"));
        env.SettingsApp.Flips.Clear();
        env.Registry.Changes.Clear();
        env.ClearOutput();
        return env;
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(null, true)]
    [InlineData(false, false)]
    public void Check_reads_the_value_without_the_UI(bool? stored, bool on)
    {
        var (same, other) = on ? ("true", "false") : ("false", "true");
        Assert.Equal(ExitCodes.Success, With(same, stored).Run("check", "w.json"));

        var env = With(other, stored);
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "w.json"));
        Assert.Equal($"{Key}: is {same}; the file wants {other}.", env.Stderr.ToString().Trim());
        Assert.Empty(env.SettingsApp.Flips);
    }

    [Theory]
    [InlineData("false", true)]
    [InlineData("false", null)]
    [InlineData("true", false)]
    public void Without_the_flag_apply_changes_nothing_and_lists_the_steps(string value, bool? stored)
    {
        var env = With(value, stored);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "w.json"));
        Assert.Equal(Listed(value), env.Stderr.ToString().Trim());
        Assert.Empty(env.SettingsApp.Flips);
        Assert.Empty(env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Without_the_flag_the_other_settings_are_still_applied()
    {
        var env = With("false", true);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "w.json", "u.json"));
        Assert.Equal([$"set {ApplyTests.DisableAutoplay} = 1"], env.Registry.Changes);
        Assert.Equal(Listed("false"), env.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData("false", true, "off")]
    [InlineData("true", false, "on")]
    public void With_the_flag_apply_flips_the_toggle(string value, bool stored, string to)
    {
        var env = With(value, stored);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "--allow-uia", "w.json"));
        Assert.Equal([$"{Toggle} {to}"], env.SettingsApp.Flips);
        Assert.Empty(env.Registry.Changes); // Windows denies writing the value
        Assert.Empty(env.Stderr.ToString());
        Assert.Contains($"{Key}: {(stored ? "true" : "false")} -> {value}", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Nothing_opens_when_the_value_is_already_right()
    {
        var env = With("false", false);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "w.json"));
        Assert.Empty(env.SettingsApp.Flips);
    }

    [Fact]
    public void When_the_UI_fails_apply_says_why_and_lists_the_steps()
    {
        var env = With("false", true);
        env.SettingsApp.OnFlip = null;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "w.json", "u.json"));
        Assert.Equal(
            $"{Key}: settle could not change this to false, because Settings did not show the toggle. Do it by hand: {Steps}.",
            env.Stderr.ToString().Trim());
        Assert.Equal([$"set {ApplyTests.DisableAutoplay} = 1"], env.Registry.Changes);
    }

    [Fact]
    public void A_toggle_without_effect_is_not_a_success()
    {
        var env = With("false", true);
        env.SettingsApp.OnFlip = _ => { };

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "w.json"));
        Assert.Contains("the setting did not change", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Restore_needs_the_flag_to_turn_it_back_on()
    {
        var env = Applied(true);

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Equal(Listed("true"), env.Stderr.ToString().Trim());
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-uia"));
        Assert.Equal([$"{Toggle} on"], env.SettingsApp.Flips);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void When_the_UI_fails_restore_keeps_the_entry_and_lists_the_steps()
    {
        var env = Applied(true);
        env.SettingsApp.OnFlip = null;

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore", "--allow-uia"));
        Assert.Contains($"Do it by hand: {Steps}.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    /// <summary>Windows denies writing the value but not deleting it, so this needs no UI.</summary>
    [Fact]
    public void Restore_deletes_a_value_that_was_absent()
    {
        var env = Applied(null);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([$"delete {TaskbarDa}"], env.Registry.Changes);
        Assert.Empty(env.SettingsApp.Flips);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void A_policy_that_turns_Widgets_off_conflicts_with_true_and_satisfies_false()
    {
        var env = With("true", true);
        env.Registry.Set(Policy, new DwordData(0));
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "w.json"));
        Assert.Equal($"{Key}: a policy keeps true from taking effect ({Policy} is 0).", env.Stderr.ToString().Trim());

        env = With("false", true);
        env.Registry.Set(Policy, new DwordData(0));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "w.json"));
        Assert.Empty(env.SettingsApp.Flips);
    }

    [Fact]
    public void A_policy_that_allows_Widgets_has_no_effect()
    {
        var env = With("false", true);
        env.Registry.Set(Policy, new DwordData(1));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "w.json"));
        Assert.Single(env.SettingsApp.Flips);

        env.Registry.Set(Policy, new DwordData(7));
        Assert.Equal(ExitCodes.Error, env.Run("check", "w.json"));
        Assert.Contains($"{Policy} holds 7; expected 0 or 1", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_Widgets_only_false_is_satisfied()
    {
        foreach (var (value, exitCode) in new[] { ("false", ExitCodes.Success), ("true", ExitCodes.Incomplete) })
        {
            var env = With(value, null);
            env.Packages.Clear();
            Assert.Equal(exitCode, env.Run("apply", "--allow-uia", "w.json"));
            Assert.Empty(env.SettingsApp.Flips);
        }
    }
}
