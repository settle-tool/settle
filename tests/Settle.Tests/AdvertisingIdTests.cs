using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-user advertisingId, against an in-memory registry.</summary>
public class AdvertisingIdTests
{
    const string Enabled = "AdvertisingInfo Enabled";
    const string Id = @"AdvertisingInfo Id";
    const string Copy = @"CPSS\Store\AdvertisingInfo Value";
    const string Policy = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo DisabledByGroupPolicy";

    static FakeEnvironment With(string value, string state) => RegistrySettingTests.With("advertisingId", value, state);

    static RegistryData? Stored(FakeEnvironment env, string value) =>
        env.Registry.Read(RegistrySettingTests.Parse($"{value}=-").Single().Name);

    /// <summary>Windows uses the copy where the value is missing, and neither means off.</summary>
    [Theory]
    [InlineData($"{Enabled}=1", "true")]
    [InlineData($"{Enabled}=0", "false")]
    [InlineData($"{Enabled}=1, {Copy}=0", "true")]
    [InlineData($"{Enabled}=0, {Copy}=1", "false")]
    [InlineData($"{Copy}=1", "true")]
    [InlineData($"{Copy}=0", "false")]
    [InlineData("", "false")]
    public void The_value_counts_before_its_copy(string state, string value)
    {
        Assert.Equal(ExitCodes.Success, With(value, state).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, With(value == "true" ? "false" : "true", state).Run("check", "u.json"));
    }

    /// <summary>As Settings does, so that turning it on again gives apps another ID.</summary>
    [Fact]
    public void False_deletes_the_ID_and_leaves_the_copy_to_Windows()
    {
        var env = With("false", $"{Enabled}=1, {Id}=7, {Copy}=1");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new DwordData(0), Stored(env, Enabled));
        Assert.Null(Stored(env, Id));
        Assert.Equal(new DwordData(1), Stored(env, Copy));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(new DwordData(1), Stored(env, Enabled));
        Assert.Null(Stored(env, Id));
    }

    /// <summary>By then Windows may have copied the value settle wrote, so removing it would not bring back what applied.</summary>
    [Theory]
    [InlineData("", "true", 0)]
    [InlineData($"{Copy}=0", "true", 0)]
    [InlineData($"{Copy}=1", "false", 1)]
    public void Restore_writes_what_applied_where_the_value_was_missing(string state, string value, int restored)
    {
        var env = With(value, state);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        env.Registry.Set(RegistrySettingTests.Parse($"{Copy}=-").Single().Name, new DwordData(value == "true" ? 1u : 0u));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(new DwordData((uint)restored), Stored(env, Enabled));
    }

    [Theory]
    [InlineData($"{Enabled}=2")]
    [InlineData($"{Copy}=2")]
    public void Other_data_is_an_error(string state)
    {
        var env = With("false", state);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains("windows-user:advertisingId: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void A_policy_forces_false()
    {
        Assert.Equal(ExitCodes.Success, With("false", $"{Enabled}=1, {Policy}=1").Run("check", "u.json"));
        var on = With("true", $"{Enabled}=1, {Policy}=1");
        Assert.Equal(ExitCodes.Incomplete, on.Run("check", "u.json"));
        Assert.Contains("a policy keeps true from taking effect", on.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, With("true", $"{Enabled}=1, {Policy}=0").Run("check", "u.json"));
    }
}
