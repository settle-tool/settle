using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// The machine scope, through startupApps.windowsSecurityNotificationIcon, against an in-memory registry: elevation, its
/// own state file, and which scopes restore and forget act on.
/// </summary>
public class MachineTests
{
    const string Key = "windows-machine:startupApps.windowsSecurityNotificationIcon";

    internal static readonly RegistryValueName Run = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "SecurityHealth");
    internal static readonly RegistryValueName Approved = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "SecurityHealth");
    static readonly RegistryValueName HideIcon = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender Security Center\Systray", "HideSystray");
    static readonly RegistryValueName IgnoreRunList = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisableLocalMachineRun");

    const string Off = "01000000E6227FF3188DDD01";
    const string On = "000000000000000000000000";

    static BinaryData Binary(string hex) => new(Convert.FromHexString(hex));

    /// <summary>An elevated run on a PC with the icon's startup entry, and a file that asks for the given value.</summary>
    static FakeEnvironment With(string value, string? stored)
    {
        var env = new FakeEnvironment { Elevated = true };
        env.Registry.Set(Run, new OtherData("REG_EXPAND_SZ"));
        if (stored is not null)
            env.Registry.Set(Approved, Binary(stored));
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "startupApps": { "windowsSecurityNotificationIcon": {{value}} } }
            """;
        return env;
    }

    static FakeEnvironment Applied(string? stored)
    {
        var env = With("false", stored);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        env.Registry.Changes.Clear();
        env.Secured.Clear();
        env.ClearOutput();
        return env;
    }

    static byte[] Stored(FakeEnvironment env) => Assert.IsType<BinaryData>(env.Registry.Read(Approved)).Value;

    /// <summary>Bit 0 turns a startup entry off; the others have no effect, and Windows leaves them alone.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(On, true)]
    [InlineData(Off, false)]
    [InlineData("020000000000000000000000", true)]
    [InlineData("03000000E6227FF3188DDD01", false)]
    [InlineData("040000000000000000000000", true)]
    [InlineData("05000000626D02030220DA01", false)]
    [InlineData("060000000000000000000000", true)]
    [InlineData("07000000E6227FF3188DDD01", false)]
    public void Bit_0_decides(string? stored, bool on)
    {
        Assert.Equal(ExitCodes.Success, With(on ? "true" : "false", stored).Run("check", "m.json"));
        Assert.Equal(ExitCodes.Incomplete, With(on ? "false" : "true", stored).Run("check", "m.json"));
    }

    [Theory]
    [InlineData(null, 0x01)]
    [InlineData(On, 0x01)]
    [InlineData("020000000000000000000000", 0x03)]
    [InlineData("060000000000000000000000", 0x07)]
    public void Turning_it_off_sets_bit_0_and_the_time_as_Windows_does(string? stored, byte flags)
    {
        var env = With("false", stored);
        var before = DateTime.UtcNow;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        var written = Stored(env);
        Assert.Equal(12, written.Length);
        Assert.Equal([flags, 0, 0, 0], written[..4]);
        Assert.InRange(DateTime.FromFileTimeUtc(BitConverter.ToInt64(written, 4)), before, DateTime.UtcNow);
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [InlineData(Off, On)]
    [InlineData("05000000626D02030220DA01", "040000000000000000000000")]
    public void Turning_it_on_clears_bit_0_and_the_time(string stored, string written)
    {
        var env = With("true", stored);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(written, Convert.ToHexString(Stored(env)));
    }

    [Theory]
    [InlineData("01000000")]
    [InlineData("")]
    public void Data_of_another_length_is_an_error(string stored)
    {
        var env = With("false", stored);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Equal(
            $"{Key}: cannot tell the current value: {Approved} holds {Binary(stored)}; expected 12 bytes of REG_BINARY.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Without_the_startup_entry_only_off_is_satisfied()
    {
        var off = With("false", null);
        off.Registry.Delete(Run);
        Assert.Equal(ExitCodes.Success, off.Run("check", "m.json"));

        var on = With("true", null);
        on.Registry.Delete(Run);
        Assert.Equal(ExitCodes.Incomplete, on.Run("check", "m.json"));
        Assert.Contains("this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_policy_that_keeps_the_icon_away_satisfies_off_and_conflicts_with_on(bool hideIcon)
    {
        var policy = hideIcon ? HideIcon : IgnoreRunList;
        var off = With("false", On);
        off.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Success, off.Run("apply", "m.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("true", Off);
        on.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "m.json"));
        Assert.Equal($"{Key}: a policy keeps true from taking effect ({policy} is 1).", on.Stderr.ToString().Trim());
        Assert.Empty(on.Registry.Changes);

        on.Registry.Set(policy, new DwordData(0));
        Assert.Equal(ExitCodes.Success, on.Run("apply", "m.json"));
    }

    [Fact]
    public void State_goes_to_the_machine_folder_which_is_secured_first()
    {
        var env = With("false", On);
        env.OnFileWrite = path => Assert.Contains(Path.GetDirectoryName(path)!, env.Secured);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal([FakeEnvironment.MachineState, "m.json"], env.Files.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("\"windowsSecurityNotificationIcon\": true", env.Files[FakeEnvironment.MachineState], StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_is_written_when_another_account_could_have_changed_the_machine_folder()
    {
        var env = With("false", On);
        env.UntrustedFolders.Add(FakeEnvironment.MachineStateFolder);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains("could have been changed by another account", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
        Assert.Single(env.Files);
    }

    [Theory]
    [InlineData("restore")]
    [InlineData("forget", "--all")]
    public void State_that_another_account_could_have_changed_is_not_used(params string[] command)
    {
        var env = Applied(On);
        env.UntrustedFolders.Add(FakeEnvironment.MachineStateFolder);

        Assert.Equal(ExitCodes.Error, env.Run(command));
        Assert.Empty(env.Registry.Changes);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    [Fact]
    public void Restore_keeps_the_other_bits_of_the_original()
    {
        var env = With("true", "05000000626D02030220DA01");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([5, 0, 0, 0], Stored(env)[..4]);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    [Fact]
    public void Restore_deletes_a_value_that_was_absent()
    {
        var env = Applied(null);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([$"delete {Approved}"], env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    /// <summary>Both scopes' settings applied by an elevated admin who is also the signed-in account.</summary>
    static FakeEnvironment AppliedInBothScopes()
    {
        var env = Applied(On);
        env.Registry.AddKey(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\ShellHWDetection");
        env.Files["u.json"] = """{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": false }""";
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        return env;
    }

    /// <summary>restore covers what apply could change from the same terminal.</summary>
    [Theory]
    [InlineData(true, @"PC\alice", false, false)]
    [InlineData(true, @"PC\admin", true, false)]
    [InlineData(false, @"PC\alice", false, true)]
    public void Restore_covers_the_scopes_this_run_could_apply_to(bool elevated, string account, bool userLeft, bool machineLeft)
    {
        var env = AppliedInBothScopes();
        (env.Elevated, env.ProcessAccount) = (elevated, account);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(userLeft, env.Files.ContainsKey(FakeEnvironment.UserState));
        Assert.Equal(machineLeft, env.Files.ContainsKey(FakeEnvironment.MachineState));
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [InlineData(Key)]
    [InlineData("startupApps.windowsSecurityNotificationIcon")]
    public void A_machine_key_needs_elevation(string key)
    {
        var env = Applied(On);
        env.Elevated = false;

        Assert.Equal(ExitCodes.Error, env.Run("forget", key));
        Assert.StartsWith("Machine files configure this PC for every account", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    [Fact]
    public void Forget_drops_a_machine_key()
    {
        var env = Applied(On);

        Assert.Equal(ExitCodes.Success, env.Run("forget", Key));
        Assert.Empty(env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }
}
