using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>apply, through autoPlay, against an in-memory registry. Nothing here touches the real machine.</summary>
public class ApplyTests
{
    internal static readonly RegistryValueName DisableAutoplay = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay");

    internal static FakeEnvironment WithAutoPlay(string value, RegistryData? stored, string file = "u.json")
    {
        var env = new FakeEnvironment();
        env.Registry.AddKey(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\ShellHWDetection");
        if (stored is not null)
            env.Registry.Set(DisableAutoplay, stored);
        env.Files[file] = $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": {{value}} }""";
        return env;
    }

    [Theory]
    [InlineData("false", 0u, 1u)]
    [InlineData("true", 1u, 0u)]
    public void Apply_writes_an_unsatisfied_setting_silently(string value, uint before, uint after)
    {
        var env = WithAutoPlay(value, new DwordData(before));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$@"set {DisableAutoplay} = {after}"], env.Registry.Changes);
        Assert.Empty(env.Stdout.ToString());
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void The_default_command_is_apply()
    {
        var env = WithAutoPlay("false", new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("u.json"));
        Assert.Single(env.Registry.Changes);
    }

    [Fact]
    public void Apply_creates_a_missing_value()
    {
        var env = WithAutoPlay("false", null);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$@"set {DisableAutoplay} = 1"], env.Registry.Changes);
    }

    [Fact]
    public void Applying_again_changes_nothing()
    {
        var env = WithAutoPlay("false", new DwordData(0));
        env.Run("apply", "u.json");
        env.Registry.Changes.Clear();

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Verbose_apply_lists_each_change_with_old_and_new_values()
    {
        var env = WithAutoPlay("false", new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "u.json"));
        Assert.Equal("windows-user:autoPlay: true -> false", env.Stdout.ToString().Trim());
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Verbose_check_lists_satisfied_settings()
    {
        var env = WithAutoPlay("false", new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("check", "-v", "u.json"));
        Assert.Equal("windows-user:autoPlay: is false, as the file wants.", env.Stdout.ToString().Trim());
    }

    [Fact]
    public void An_unreadable_setting_is_not_written()
    {
        var env = WithAutoPlay("false", new DwordData(7));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Nothing_is_written_where_the_feature_does_not_exist()
    {
        var env = new FakeEnvironment();
        env.Files["u.json"] = """{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": false }""";

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void A_failed_write_is_an_error()
    {
        var env = WithAutoPlay("false", new DwordData(0));
        env.Registry.FailWrites = true;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Equal("windows-user:autoPlay: could not write false: Access is denied.", env.Stderr.ToString().Trim());
    }

    [Fact]
    public void The_same_key_in_two_files_is_an_error_even_when_the_values_agree()
    {
        var env = WithAutoPlay("false", new DwordData(0), file: "base.json");
        env.Files["alice.json"] = env.Files["base.json"];

        Assert.Equal(ExitCodes.Error, env.Run("apply", "base.json", "alice.json"));
        Assert.Equal(
            "alice.json: 'autoPlay' is also set in base.json. A key may be set in only one file of a run.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Invalid_files_stop_the_run_before_any_write()
    {
        var env = WithAutoPlay("false", new DwordData(0));
        env.Files["bad.json"] = "{}";

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json", "bad.json"));
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Another_account_never_writes()
    {
        var env = WithAutoPlay("false", new DwordData(0));
        env.ProcessAccount = @"PC\admin";

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);
    }
}
