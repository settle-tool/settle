using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windowsSecurity.cloudDeliveredProtection and automaticSampleSubmission, against an in-memory Defender.</summary>
public class WindowsSecurityTests
{
    const string Cloud = "cloudDeliveredProtection";
    const string Samples = "automaticSampleSubmission";
    const string GroupPolicy = @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet";
    const string DevicePolicy = @"SOFTWARE\Policies\Microsoft\Windows Defender\Policy Manager";
    const string Steps = "Do it by hand: Settings > Privacy & security > Windows Security > Virus & threat protection > Manage settings > ";

    static RegistryValueName Location(string key) => key == Cloud ? FakeDefender.MapsReporting : FakeDefender.SubmitSamplesConsent;

    static RegistryValueName Policy(string key, string name) => new(RegistryRoot.LocalMachine, key, name);

    /// <summary>An elevated run on a PC with Defender, and a file that asks for the given value.</summary>
    static FakeEnvironment With(string key, bool value, int? stored)
    {
        var env = new FakeEnvironment { Elevated = true };
        env.Registry.AddKey(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\WinDefend");
        if (stored is { } s)
            env.Registry.Set(Location(key), new DwordData((uint)s));
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "windowsSecurity": { "{{key}}": {{(value ? "true" : "false")}} } }
            """;
        return env;
    }

    [Theory]
    [InlineData(Cloud, 2, true)]
    [InlineData(Cloud, 1, true)]
    [InlineData(Cloud, 0, false)]
    [InlineData(Cloud, null, true)]
    [InlineData(Samples, 1, true)]
    [InlineData(Samples, 0, false)]
    [InlineData(Samples, null, false)]
    public void Check_reads_what_Defender_stores(string key, int? stored, bool value)
    {
        Assert.Equal(ExitCodes.Success, With(key, value, stored).Run("check", "m.json"));
        Assert.Equal(ExitCodes.Incomplete, With(key, !value, stored).Run("check", "m.json"));
    }

    [Theory]
    [InlineData(Cloud, 3)]
    [InlineData(Samples, 2)]
    [InlineData(Samples, 3)]
    public void A_value_Windows_Security_does_not_offer_is_an_error(string key, int stored)
    {
        var env = With(key, false, stored);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains($"holds {stored}, which settle does not recognize", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Defender.Changes);
    }

    [Theory]
    [InlineData(Cloud, false, 2, "MAPSReporting=0", "MAPSReporting=2")]
    [InlineData(Cloud, true, 0, "MAPSReporting=2", "MAPSReporting=0")]
    [InlineData(Cloud, false, null, "MAPSReporting=0", "MAPSReporting=removed")]
    [InlineData(Samples, false, 1, "SubmitSamplesConsent=0", "SubmitSamplesConsent=1")]
    [InlineData(Samples, true, 0, "SubmitSamplesConsent=1", "SubmitSamplesConsent=0")]
    [InlineData(Samples, true, null, "SubmitSamplesConsent=1", "SubmitSamplesConsent=removed")]
    public void Apply_and_restore_go_through_Defender(string key, bool value, int? stored, string applied, string restored)
    {
        var env = With(key, value, stored);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal([applied], env.Defender.Changes);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Single(env.Defender.Changes);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([applied, restored], env.Defender.Changes);
        Assert.Equal(stored is { } s ? new DwordData((uint)s) : null, env.Registry.Read(Location(key)));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>Defender reports success while it is stopped, and for a change that Tamper Protection blocks.</summary>
    [Fact]
    public void A_change_Defender_does_not_make_lists_the_steps()
    {
        var env = With(Cloud, false, 2);
        env.Defender.KeepsValues = true;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Contains(
            "windows-machine:windowsSecurity.cloudDeliveredProtection: settle could not change this to false, because Microsoft Defender "
            + $"Antivirus did not make the change, as when it is not running or Tamper Protection blocks it. {Steps}Cloud-delivered protection",
            env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_call_lists_the_steps_and_the_error()
    {
        var env = With(Samples, false, 1);
        env.Defender.Fails = true;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Contains("because Microsoft Defender Antivirus did not make the change (WMI error 0x80041001), as when", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains($"{Steps}Automatic sample submission", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>No steps in Windows Security remove a value, so there are none to list.</summary>
    [Fact]
    public void Failing_to_remove_a_value_keeps_the_original()
    {
        var env = With(Cloud, false, null);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        env.Defender.KeepsValues = true;

        Assert.Equal(ExitCodes.Error, env.Run("restore"));
        Assert.Contains("could not restore absent: Microsoft Defender Antivirus did not make the change", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    /// <summary>Windows Server can remove Defender.</summary>
    [Fact]
    public void Without_Defender_only_false_is_satisfied()
    {
        foreach (var value in (bool[])[false, true])
        {
            var env = With(Cloud, value, null);
            env.Registry.DeleteKey(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\WinDefend");
            Assert.Equal(value ? ExitCodes.Incomplete : ExitCodes.Success, env.Run("apply", "m.json"));
            Assert.Empty(env.Defender.Changes);
        }
    }

    [Theory]
    [InlineData(Cloud, GroupPolicy, "SpynetReporting", 0, false)]
    [InlineData(Cloud, GroupPolicy, "SpynetReporting", 1, true)]
    [InlineData(Cloud, GroupPolicy, "SpynetReporting", 2, true)]
    [InlineData(Cloud, DevicePolicy, "AllowCloudProtection", 0, false)]
    [InlineData(Cloud, DevicePolicy, "AllowCloudProtection", 1, true)]
    [InlineData(Samples, GroupPolicy, "SubmitSamplesConsent", 0, false)]
    [InlineData(Samples, GroupPolicy, "SubmitSamplesConsent", 1, true)]
    [InlineData(Samples, GroupPolicy, "SubmitSamplesConsent", 2, false)]
    [InlineData(Samples, GroupPolicy, "SubmitSamplesConsent", 3, true)]
    [InlineData(Samples, DevicePolicy, "SubmitSamplesConsent", 2, false)]
    public void A_policy_forces_its_value(string key, string policyKey, string policy, int data, bool forced)
    {
        foreach (var value in (bool[])[true, false])
        {
            var env = With(key, value, value ? 0 : 1);
            env.Registry.Set(Policy(policyKey, policy), new DwordData((uint)data));
            Assert.Equal(value == forced ? ExitCodes.Success : ExitCodes.Incomplete, env.Run("apply", "m.json"));
            Assert.Empty(env.Defender.Changes);
            if (value != forced)
                Assert.Contains($"a policy keeps {(value ? "true" : "false")} from taking effect", env.Stderr.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Group_Policy_wins_over_device_management()
    {
        var env = With(Cloud, true, 0);
        env.Registry.Set(Policy(DevicePolicy, "AllowCloudProtection"), new DwordData(0));
        env.Registry.Set(Policy(GroupPolicy, "SpynetReporting"), new DwordData(2));

        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
    }

    [Fact]
    public void A_policy_can_let_the_PCs_own_value_win()
    {
        var env = With(Cloud, false, 2);
        env.Registry.Set(Policy(GroupPolicy, "SpynetReporting"), new DwordData(2));
        env.Registry.Set(Policy(GroupPolicy, "LocalSettingOverrideSpynetReporting"), new DwordData(1));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(["MAPSReporting=0"], env.Defender.Changes);

        // Without a value of its own, the PC still gets the policy's.
        env.Registry.Delete(FakeDefender.MapsReporting);
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        Assert.Contains("a policy keeps false from taking effect", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_policy_value_is_an_error()
    {
        var env = With(Cloud, false, 2);
        env.Registry.Set(Policy(GroupPolicy, "SpynetReporting"), new DwordData(3));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains("SpynetReporting holds 3; expected 0 or 1 or 2", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Defender.Changes);
    }
}
