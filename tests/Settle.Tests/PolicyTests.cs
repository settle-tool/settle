using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>autoPlay under the AutoPlay policies, against an in-memory registry.</summary>
public class PolicyTests
{
    const string PolicyKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    static readonly RegistryValueName UserDriveTypes = new(RegistryRoot.CurrentUser, PolicyKey, "NoDriveTypeAutoRun");
    static readonly RegistryValueName MachineDriveTypes = new(RegistryRoot.LocalMachine, PolicyKey, "NoDriveTypeAutoRun");
    static readonly RegistryValueName UserNonVolume = new(RegistryRoot.CurrentUser, PolicyKey, "NoAutoplayfornonVolume");
    static readonly RegistryValueName MachineNonVolume = new(RegistryRoot.LocalMachine, PolicyKey, "NoAutoplayfornonVolume");

    /// <summary>AutoPlay with its own toggle set to <paramref name="on"/>, and the given policy values.</summary>
    static FakeEnvironment With(string value, bool on, params (RegistryValueName Name, RegistryData Data)[] policies)
    {
        var env = ApplyTests.WithAutoPlay(value, new DwordData(on ? 0u : 1u));
        foreach (var (name, data) in policies)
            env.Registry.Set(name, data);
        return env;
    }

    [Theory]
    [InlineData("check")]
    [InlineData("apply")]
    public void The_stock_policy_does_not_stop_AutoPlay(string command)
    {
        var env = With("true", on: true, (UserDriveTypes, new DwordData(0x91)), (MachineNonVolume, new DwordData(0)));

        Assert.Equal(ExitCodes.Success, env.Run(command, "u.json"));
        Assert.Empty(env.Stderr.ToString());
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData("check")]
    [InlineData("apply")]
    public void A_policy_that_stops_AutoPlay_on_some_drives_conflicts_with_true(string command)
    {
        var env = With("true", on: true, (UserDriveTypes, new DwordData(0xB1)));

        Assert.Equal(ExitCodes.Incomplete, env.Run(command, "u.json"));
        Assert.Equal(
            $"windows-user:autoPlay: a policy keeps true from taking effect ({UserDriveTypes} is 0xB1).",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData(0x04u)] // removable drives
    [InlineData(0x08u)] // fixed drives
    [InlineData(0x20u)] // CD and DVD drives
    [InlineData(0x40u)] // RAM disks
    public void Each_drive_type_beyond_the_stock_policy_conflicts_with_true(uint bit)
    {
        var env = With("true", on: true, (MachineDriveTypes, new DwordData(0x91 | bit)));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains($"{MachineDriveTypes} is 0x{0x91 | bit:X2}", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_non_volume_device_policy_conflicts_with_true()
    {
        var env = With("true", on: true, (UserNonVolume, new DwordData(1)));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal(
            $"windows-user:autoPlay: a policy keeps true from taking effect ({UserNonVolume} is 1).",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void A_conflict_names_every_policy_value_that_stops_AutoPlay()
    {
        var env = With("true", on: false,
            (MachineDriveTypes, new DwordData(0xFF)), (UserDriveTypes, new DwordData(0x91)), (MachineNonVolume, new DwordData(1)));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal(
            $"windows-user:autoPlay: a policy keeps true from taking effect ({MachineDriveTypes} is 0xFF; {MachineNonVolume} is 1).",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Skip_policy_controlled_skips_a_conflict_and_lists_it_with_verbose()
    {
        var env = With("true", on: true, (UserDriveTypes, new DwordData(0xFF)));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--skip-policy-controlled", "-v", "u.json"));
        Assert.Empty(env.Stderr.ToString());
        Assert.Equal(
            $"windows-user:autoPlay: skipped: a policy keeps true from taking effect ({UserDriveTypes} is 0xFF).",
            env.Stdout.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Skip_policy_controlled_is_silent_without_verbose()
    {
        var env = With("true", on: true, (UserDriveTypes, new DwordData(0xFF)));

        Assert.Equal(ExitCodes.Success, env.Run("check", "--skip-policy-controlled", "u.json"));
        Assert.Empty(env.Stderr.ToString());
        Assert.Empty(env.Stdout.ToString());
    }

    [Fact]
    public void A_policy_that_stops_AutoPlay_everywhere_satisfies_false()
    {
        var env = With("false", on: true, (MachineDriveTypes, new DwordData(0xFF)), (UserNonVolume, new DwordData(1)));

        Assert.Equal(ExitCodes.Success, env.Run("check", "-v", "u.json"));
        Assert.Equal("windows-user:autoPlay: is false, as the file wants.", env.Stdout.ToString().Trim());
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Stderr.ToString());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void A_policy_that_stops_AutoPlay_on_some_drives_does_not_satisfy_false()
    {
        var env = With("false", on: true, (MachineDriveTypes, new DwordData(0xFF)));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$"set {ApplyTests.DisableAutoplay} = 1"], env.Registry.Changes);
    }

    // Which of the two NoDriveTypeAutoRun values wins when both exist is unverified, so false counts as satisfied by
    // policy only when every value that exists stops AutoPlay everywhere.
    [Fact]
    public void False_is_satisfied_by_policy_only_when_every_policy_value_stops_AutoPlay_everywhere()
    {
        var env = With("false", on: true,
            (MachineDriveTypes, new DwordData(0xFF)), (UserDriveTypes, new DwordData(0x91)), (MachineNonVolume, new DwordData(1)));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$"set {ApplyTests.DisableAutoplay} = 1"], env.Registry.Changes);
    }

    [Fact]
    public void An_unexpected_policy_value_type_is_an_error()
    {
        var env = With("true", on: true, (UserDriveTypes, new OtherData("REG_SZ")));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Equal(
            $"windows-user:autoPlay: cannot tell the current value: {UserDriveTypes} holds a REG_SZ value; expected a DWORD.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void An_unexpected_non_volume_policy_value_is_an_error()
    {
        var env = With("false", on: true, (MachineNonVolume, new DwordData(2)));

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json"));
        Assert.Equal(
            $"windows-user:autoPlay: cannot tell the current value: {MachineNonVolume} holds 2; expected 0 or 1.",
            env.Stderr.ToString().Trim());
    }
}
