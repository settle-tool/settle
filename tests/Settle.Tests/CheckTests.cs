using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>check, through autoPlay, against an in-memory registry.</summary>
public class CheckTests
{
    static readonly RegistryValueName DisableAutoplay = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay");

    static FakeEnvironment WithAutoPlay(string value, RegistryData? stored)
    {
        var env = new FakeEnvironment();
        env.Registry.AddKey(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\ShellHWDetection");
        if (stored is not null)
            env.Registry.Set(DisableAutoplay, stored);
        env.Files["u.json"] = $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": {{value}} }""";
        return env;
    }

    [Theory]
    [InlineData("false", 1u)]
    [InlineData("true", 0u)]
    public void A_satisfied_setting_is_silent(string value, uint stored)
    {
        var env = WithAutoPlay(value, new DwordData(stored));

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Empty(env.Stderr.ToString());
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData("false", 0u, "true")]
    [InlineData("true", 1u, "false")]
    public void Drift_names_the_key_and_both_values(string value, uint stored, string current)
    {
        var env = WithAutoPlay(value, new DwordData(stored));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal($"windows-user:autoPlay: is {current}; the file wants {value}.", env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void A_missing_value_means_AutoPlay_is_on()
    {
        Assert.Equal(ExitCodes.Success, WithAutoPlay("true", null).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, WithAutoPlay("false", null).Run("check", "u.json"));
    }

    [Theory]
    [InlineData(5u, "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoplayHandlers\\DisableAutoplay holds 5; expected 0 or 1.")]
    public void An_unexpected_value_is_an_error(uint stored, string reason)
    {
        var env = WithAutoPlay("false", new DwordData(stored));

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json"));
        Assert.Equal($"windows-user:autoPlay: cannot tell the current value: {reason}", env.Stderr.ToString().Trim());
    }

    [Fact]
    public void An_unexpected_value_type_is_an_error()
    {
        var env = WithAutoPlay("false", new OtherData("REG_SZ"));

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json"));
        Assert.Equal(
            "windows-user:autoPlay: cannot tell the current value: HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoplayHandlers\\DisableAutoplay holds a REG_SZ value; expected 0 or 1.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Off_is_satisfied_where_AutoPlay_does_not_exist()
    {
        var env = new FakeEnvironment();
        env.Files["u.json"] = """{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": false }""";

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void On_cannot_be_satisfied_where_AutoPlay_does_not_exist()
    {
        var env = new FakeEnvironment();
        env.Files["u.json"] = """{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": true }""";

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal(
            "windows-user:autoPlay: this PC does not have the feature, so true cannot take effect.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Every_file_in_a_run_is_checked()
    {
        var env = WithAutoPlay("false", new DwordData(0));
        env.Files["v.json"] = """{ "$schema": "https://settle-tool.github.io/schemas/edge/v1.json" }""";

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "v.json", "u.json"));
        Assert.Contains("windows-user:autoPlay: is true", env.Stderr.ToString(), StringComparison.Ordinal);
    }
}
