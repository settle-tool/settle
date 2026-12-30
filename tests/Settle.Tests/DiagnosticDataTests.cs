using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-machine diagnosticData.optional and windows-user diagnosticData.inkingAndTyping, against an in-memory registry.</summary>
public class DiagnosticDataTests
{
    const string Collection = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection ";
    const string Level = $"{Collection}AllowTelemetry";
    const string Maximum = $"{Collection}MaxTelemetryAllowed";
    const string LevelCopy = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\CPSS\Store\AllowTelemetry Value";
    const string Policy = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection AllowTelemetry";
    const string ManagedPolicy = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection AllowTelemetry_PolicyManager";
    const string Typing = @"HKCU\Software\Microsoft\Input\TIPC Enabled";
    const string TypingCopy = @"CPSS\Store\ImproveInkingAndTyping Value";
    const string TypingPolicy = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput AllowLinguisticDataCollection";

    /// <summary>Every policy that can keep these settings from taking effect.</summary>
    internal static IEnumerable<RegistryValueName> Policies =>
        new[] { Policy, ManagedPolicy, TypingPolicy }.SelectMany(p => RegistrySettingTests.Parse($"{p}=0")).Select(p => p.Name);

    static FakeEnvironment Optional(string value, string state)
    {
        var env = new FakeEnvironment { Elevated = true };
        foreach (var (name, data) in RegistrySettingTests.Parse(state))
            env.Registry.Set(name, data!);
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "diagnosticData": { "optional": {{value}} } }
            """;
        return env;
    }

    static FakeEnvironment InkingAndTyping(string value, string state) => RegistrySettingTests.With("diagnosticData.inkingAndTyping", value, state);

    static uint? Stored(FakeEnvironment env, string value) =>
        (env.Registry.Read(RegistrySettingTests.Parse($"{value}=-").Single().Name) as DwordData)?.Value;

    /// <summary>Only the highest level includes optional data. Windows uses the copy where the level is missing, and neither means off.</summary>
    [Theory]
    [InlineData($"{Level}=0", "false")]
    [InlineData($"{Level}=1", "false")]
    [InlineData($"{Level}=2", "false")]
    [InlineData($"{Level}=3", "true")]
    [InlineData($"{Level}=1, {Maximum}=3, {LevelCopy}=3", "false")]
    [InlineData($"{Level}=3, {Maximum}=1, {LevelCopy}=1", "true")]
    [InlineData($"{LevelCopy}=1", "false")]
    [InlineData($"{LevelCopy}=3", "true")]
    [InlineData($"{Maximum}=3", "false")]
    [InlineData("", "false")]
    public void The_level_decides_about_optional_data(string state, string value)
    {
        Assert.Equal(ExitCodes.Success, Optional(value, state).Run("check", "m.json"));
        Assert.Equal(ExitCodes.Incomplete, Optional(value == "true" ? "false" : "true", state).Run("check", "m.json"));
    }

    [Theory]
    [InlineData("false", $"{Level}=3, {LevelCopy}=3", 1u, 3u)]
    [InlineData("true", $"{Level}=1, {LevelCopy}=1", 3u, 1u)]
    [InlineData("true", $"{LevelCopy}=1", 3u, 1u)]
    [InlineData("true", "", 3u, 1u)]
    public void Apply_stores_what_Settings_stores_and_restore_what_applied(string value, string state, uint applied, uint restored)
    {
        var env = Optional(value, state);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal((applied, applied), (Stored(env, Level), Stored(env, Maximum)));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal((restored, restored), (Stored(env, Level), Stored(env, Maximum)));
    }

    [Theory]
    [InlineData($"{Level}=4")]
    [InlineData($"{LevelCopy}=4")]
    public void An_unknown_level_is_an_error(string state)
    {
        var env = Optional("false", state);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains("windows-machine:diagnosticData.optional: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    /// <summary>A policy caps the level, so one that allows the highest changes nothing.</summary>
    [Theory]
    [InlineData(Policy)]
    [InlineData(ManagedPolicy)]
    public void A_policy_below_the_highest_level_forces_optional_data_off(string policy)
    {
        foreach (var level in (int[])[0, 1, 2])
        {
            Assert.Equal(ExitCodes.Success, Optional("false", $"{Level}=3, {policy}={level}").Run("check", "m.json"));
            var on = Optional("true", $"{Level}=3, {policy}={level}");
            Assert.Equal(ExitCodes.Incomplete, on.Run("check", "m.json"));
            Assert.Contains("a policy keeps true from taking effect", on.Stderr.ToString(), StringComparison.Ordinal);
        }
        Assert.Equal(ExitCodes.Success, Optional("true", $"{Level}=3, {policy}=3").Run("check", "m.json"));
        Assert.Equal(ExitCodes.Success, Optional("false", $"{Level}=1, {policy}=3").Run("check", "m.json"));
    }

    /// <summary>While optional data is off, the switch is greyed out, but its own value is what counts once that is on again.</summary>
    [Theory]
    [InlineData($"{Typing}=1", "true")]
    [InlineData($"{Typing}=0", "false")]
    [InlineData($"{Typing}=2", "false")]
    [InlineData($"{Typing}=0, {TypingCopy}=1", "false")]
    [InlineData($"{Typing}=1, {Level}=1", "true")]
    [InlineData($"{TypingCopy}=1", "true")]
    [InlineData($"{TypingCopy}=2", "false")]
    [InlineData("", "false")]
    public void Inking_and_typing_has_a_value_of_its_own(string state, string value)
    {
        Assert.Equal(ExitCodes.Success, InkingAndTyping(value, state).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, InkingAndTyping(value == "true" ? "false" : "true", state).Run("check", "u.json"));
    }

    [Theory]
    [InlineData("false", $"{Typing}=1", 0u, 1u)]
    [InlineData("true", $"{Typing}=0", 1u, 0u)]
    [InlineData("false", $"{TypingCopy}=1", 0u, 1u)]
    [InlineData("true", "", 1u, 0u)]
    public void Inking_and_typing_restores_what_applied(string value, string state, uint applied, uint restored)
    {
        var env = InkingAndTyping(value, state);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(applied, Stored(env, Typing));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(restored, Stored(env, Typing));
    }

    /// <summary>It is optional data too, so a policy against that covers it.</summary>
    [Theory]
    [InlineData($"{TypingPolicy}=0", true)]
    [InlineData($"{TypingPolicy}=1", false)]
    [InlineData($"{Policy}=1", true)]
    [InlineData($"{ManagedPolicy}=0", true)]
    [InlineData($"{Policy}=3", false)]
    public void Policies_can_force_inking_and_typing_off(string policy, bool forced)
    {
        Assert.Equal(forced ? ExitCodes.Incomplete : ExitCodes.Success, InkingAndTyping("true", $"{Typing}=1, {policy}").Run("check", "u.json"));
        Assert.Equal(forced ? ExitCodes.Success : ExitCodes.Incomplete, InkingAndTyping("false", $"{Typing}=1, {policy}").Run("check", "u.json"));
    }
}
