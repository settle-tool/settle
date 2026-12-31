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

/// <summary>windowsSecurity.informationalNotifications, which the main switch stores in four values, against an in-memory registry.</summary>
public class InformationalNotificationsTests
{
    const string Key = "windows-machine:windowsSecurity.informationalNotifications";
    const string Center = @"SOFTWARE\Microsoft\Windows Defender Security Center\";

    internal static readonly IReadOnlyList<RegistryValueName> Values =
    [
        new(RegistryRoot.LocalMachine, Center + "Notifications", "DisableEnhancedNotifications"),
        new(RegistryRoot.LocalMachine, Center + "Virus and threat protection", "SummaryNotificationDisabled"),
        new(RegistryRoot.LocalMachine, Center + "Virus and threat protection", "NoActionNotificationDisabled"),
        new(RegistryRoot.LocalMachine, Center + "Virus and threat protection", "FilesBlockedNotificationDisabled"),
    ];

    /// <summary>An elevated run, and a file that asks for the value. Each stored value is a digit, or "-" for absent.</summary>
    static FakeEnvironment With(string value, string stored)
    {
        var env = new FakeEnvironment { Elevated = true };
        foreach (var (name, digit) in Values.Zip(stored))
        {
            if (digit != '-')
                env.Registry.Set(name, new DwordData((uint)(digit - '0')));
        }
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "windowsSecurity": { "informationalNotifications": {{value}} } }
            """;
        return env;
    }

    static string Stored(FakeEnvironment env) => string.Concat(Values.Select(v => env.Registry.Read(v)?.ToString() ?? "-"));

    [Theory]
    [InlineData("false", "0000", "1111", "0000")]
    [InlineData("false", "----", "1111", "----")]
    [InlineData("false", "0---", "1111", "0000")]
    [InlineData("true", "1111", "0000", "1111")]
    public void Apply_writes_all_four_and_restore_puts_them_back(string value, string before, string applied, string restored)
    {
        var env = With(value, before);
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        env.Stderr.GetStringBuilder().Clear();

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(applied, Stored(env));
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(restored, Stored(env));
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>The boxes under the switch can be chosen one by one, which a boolean could not restore.</summary>
    [Theory]
    [InlineData("0100")]
    [InlineData("1000")]
    [InlineData("1---")]
    [InlineData("0002")]
    public void Boxes_chosen_one_by_one_are_an_error_and_stay(string stored)
    {
        var env = With("false", stored);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains($"{Key}: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData("DisableNotifications")]
    [InlineData("DisableEnhancedNotifications")]
    public void Either_policy_forces_false(string name)
    {
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender Security Center\Notifications", name);
        var off = With("false", "0000");
        off.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Success, off.Run("apply", "m.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("true", "0000");
        on.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "m.json"));
        Assert.Contains($"{Key}: a policy keeps true from taking effect", on.Stderr.ToString(), StringComparison.Ordinal);

        on.Registry.Set(policy, new DwordData(0));
        Assert.Equal(ExitCodes.Success, on.Run("apply", "m.json"));
    }
}

/// <summary>windows-machine windowsSecurity.smartScreen.appsAndFiles, which Windows stores as text, against an in-memory registry.</summary>
public class CheckAppsAndFilesTests
{
    const string Key = "windows-machine:windowsSecurity.smartScreen.appsAndFiles";

    internal static readonly RegistryValueName Stored =
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled");

    static readonly RegistryValueName Group = new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen");

    static readonly RegistryValueName Device =
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\PolicyManager\current\device\SmartScreen", "EnableSmartScreenInShell");

    static readonly RegistryValueName DeviceSet = Device with { Name = "EnableSmartScreenInShell_ProviderSet" };

    /// <summary>An elevated run, and a file that asks for the value.</summary>
    static FakeEnvironment With(bool value, string? stored)
    {
        var env = new FakeEnvironment { Elevated = true };
        if (stored is not null)
            env.Registry.Set(Stored, new StringData(stored));
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "windowsSecurity": { "smartScreen": { "appsAndFiles": {{(value ? "true" : "false")}} } } }
            """;
        return env;
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Warn", true)]
    [InlineData("Off", false)]
    public void Check_reads_what_the_switch_stores(string? stored, bool value)
    {
        Assert.Equal(ExitCodes.Success, With(value, stored).Run("check", "m.json"));
        Assert.Equal(ExitCodes.Incomplete, With(!value, stored).Run("check", "m.json"));
    }

    [Theory]
    [InlineData(false, null, "Off")]
    [InlineData(false, "Warn", "Off")]
    [InlineData(true, "Off", "Warn")]
    public void Apply_writes_what_the_switch_stores_and_restore_puts_it_back(bool value, string? stored, string applied)
    {
        var env = With(value, stored);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(new StringData(applied), env.Registry.Read(Stored));
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(stored is null ? null : new StringData(stored), env.Registry.Read(Stored));
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>Windows takes all of these as on, but Block also removes "Run anyway", which a boolean could not restore.</summary>
    [Theory]
    [InlineData("Block")]
    [InlineData("off")]
    [InlineData("RequireAdmin")]
    [InlineData("")]
    public void Text_the_switch_does_not_store_is_an_error_and_stays(string stored)
    {
        foreach (var value in (bool[])[true, false])
        {
            var env = With(value, stored);

            Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
            Assert.Contains($"holds REG_SZ \"{stored}\", which settle does not recognize", env.Stderr.ToString(), StringComparison.Ordinal);
            Assert.Empty(env.Registry.Changes);
        }
    }

    [Theory]
    [InlineData(false, 0u, false)]
    [InlineData(false, 1u, true)]
    [InlineData(true, 0u, false)]
    [InlineData(true, 1u, true)]
    public void A_policy_forces_its_value(bool device, uint data, bool forced)
    {
        foreach (var value in (bool[])[true, false])
        {
            var env = With(value, value ? "Off" : "Warn");
            env.Registry.Set(device ? Device : Group, new DwordData(data));
            if (device)
                env.Registry.Set(DeviceSet, new DwordData(1));

            Assert.Equal(value == forced ? ExitCodes.Success : ExitCodes.Incomplete, env.Run("apply", "m.json"));
            Assert.Empty(env.Registry.Changes);
            if (value != forced)
                Assert.Contains($"{Key}: a policy keeps {(value ? "true" : "false")} from taking effect", env.Stderr.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>Windows ignores a 2 in Group Policy's value, and device management's value without its companion.</summary>
    [Fact]
    public void Policy_values_that_Windows_ignores_have_no_effect()
    {
        foreach (var (name, data) in ((RegistryValueName, uint)[])[(Group, 2), (Device, 0), (DeviceSet, 1), (Group with { Name = "ShellSmartScreenLevel" }, 1)])
        {
            var env = With(false, "Warn");
            env.Registry.Set(name, new DwordData(data));

            Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
            Assert.Equal(new StringData("Off"), env.Registry.Read(Stored));
        }
    }

    [Fact]
    public void Policy_values_settle_does_not_know_are_errors()
    {
        foreach (var (policy, companion) in ((uint, uint)[])[(2, 1), (0, 2)])
        {
            var env = With(false, "Warn");
            env.Registry.Set(Device, new DwordData(policy));
            env.Registry.Set(DeviceSet, new DwordData(companion));

            Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
            Assert.Contains(" holds 2; expected ", env.Stderr.ToString(), StringComparison.Ordinal);
            Assert.Empty(env.Registry.Changes);
        }
    }
}
