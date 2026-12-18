using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// windows-user startupApps.microsoftEdge, against an in-memory registry. Edge names its startup entry with a fixed
/// prefix and a hash, so settle finds the entry by its prefix.
/// </summary>
public class EdgeStartupTests
{
    const string Key = "windows-user:startupApps.microsoftEdge";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string Entry = "MicrosoftEdgeAutoLaunch_0123456789ABCDEF0123456789ABCDEF";

    static readonly RegistryValueName Run = new(RegistryRoot.CurrentUser, RunKey, Entry);
    internal static readonly RegistryValueName Approved = new(RegistryRoot.CurrentUser, ApprovedKey, Entry);

    const string Off = "01000000E6227FF3188DDD01";
    const string On = "000000000000000000000000";

    static BinaryData Binary(string hex) => new(Convert.FromHexString(hex));

    /// <summary>A run on a PC with Edge's startup entry, and a file that asks for the given value.</summary>
    static FakeEnvironment With(string value, string? stored)
    {
        var env = new FakeEnvironment();
        env.Registry.Set(Run, new StringData(@"""C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"" --no-startup-window --win-session-start"));
        if (stored is not null)
            env.Registry.Set(Approved, Binary(stored));
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "startupApps": { "microsoftEdge": {{value}} } }
            """;
        return env;
    }

    static byte[] Stored(FakeEnvironment env) => Assert.IsType<BinaryData>(env.Registry.Read(Approved)).Value;

    [Theory]
    [InlineData(null, true)]
    [InlineData(On, true)]
    [InlineData(Off, false)]
    [InlineData("020000000000000000000000", true)]
    [InlineData("03000000E6227FF3188DDD01", false)]
    [InlineData("060000000000000000000000", true)]
    public void Bit_0_decides(string? stored, bool on)
    {
        Assert.Equal(ExitCodes.Success, With(on ? "true" : "false", stored).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, With(on ? "false" : "true", stored).Run("check", "u.json"));
    }

    [Fact]
    public void Turning_it_off_sets_bit_0_and_the_time_for_the_entry_found_by_its_prefix()
    {
        var env = With("false", null);
        var before = DateTime.UtcNow;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        var written = Stored(env);
        Assert.Equal([1, 0, 0, 0], written[..4]);
        Assert.InRange(DateTime.FromFileTimeUtc(BitConverter.ToInt64(written, 4)), before, DateTime.UtcNow);
        Assert.Equal([$"set {Approved} = {env.Registry.Read(Approved)}"], env.Registry.Changes);
    }

    [Fact]
    public void Restore_deletes_a_value_that_was_absent()
    {
        var env = With("false", null);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Null(env.Registry.Read(Approved));
    }

    [Fact]
    public void Another_app_s_entry_is_not_Edge_s()
    {
        var env = With("true", null);
        env.Registry.Delete(Run);
        env.Registry.Set(new(RegistryRoot.CurrentUser, RunKey, "MicrosoftEdgeUpdate"), new StringData("x"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Contains("this PC does not have the feature", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_the_startup_entry_only_off_is_satisfied()
    {
        var off = With("false", null);
        off.Registry.Delete(Run);
        off.Registry.Changes.Clear();
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("true", null);
        on.Registry.Delete(Run);
        Assert.Equal(ExitCodes.Incomplete, on.Run("check", "u.json"));
    }

    [Fact]
    public void Several_entries_are_an_error()
    {
        var env = With("false", null);
        env.Registry.Set(new(RegistryRoot.CurrentUser, RunKey, "MicrosoftEdgeAutoLaunch_FEDCBA"), new StringData("x"));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains($"{Key}: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains("MicrosoftEdgeAutoLaunch_FEDCBA", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_policy_against_the_account_s_startup_entries_satisfies_off_and_conflicts_with_on(bool machine)
    {
        var root = machine ? RegistryRoot.LocalMachine : RegistryRoot.CurrentUser;
        var policy = new RegistryValueName(
            root, root == RegistryRoot.LocalMachine ? @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer" : @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer",
            "DisableCurrentUserRun");
        var off = With("false", On);
        off.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("true", Off);
        on.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains($"{Key}: a policy keeps true from taking effect ({policy} is 1).", on.Stderr.ToString(), StringComparison.Ordinal);

        on.Registry.Set(policy, new DwordData(0));
        Assert.Equal(ExitCodes.Success, on.Run("apply", "u.json"));
    }
}
