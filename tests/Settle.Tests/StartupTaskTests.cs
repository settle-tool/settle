using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-user startupApps.copilot and startupApps.mobileDevices, packaged apps' startup tasks, against an in-memory registry.</summary>
public class StartupTaskTests
{
    internal const string AppData = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
    internal const string Copilot = "Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe";
    internal const string MobileDevices = "MicrosoftWindows.CrossDevice_cw5n1h2txyewy";

    const string SystemPolicies = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    const string ExplorerPolicies = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer";

    /// <summary>Each key, and its package family and task.</summary>
    public static TheoryData<string, string, string> Tasks => new()
    {
        { "copilot", Copilot, "WebViewHostStartupId" },
        { "mobileDevices", MobileDevices, "CrossDevice.Start" },
    };

    internal static RegistryValueName Value(string family, string task, string name) => new(RegistryRoot.CurrentUser, $@"{AppData}\{family}\{task}", name);

    static RegistryValueName Of(string name) => Value(Copilot, "WebViewHostStartupId", name);

    /// <summary>A PC with Copilot whose task is in a state, and a file that asks for the given value.</summary>
    static FakeEnvironment With(string value, uint? state)
    {
        var env = new FakeEnvironment();
        env.Packages.Add(Copilot);
        if (state is { } s)
            env.Registry.Set(Of("State"), new DwordData(s));
        env.Files["u.json"] = File("copilot", value);
        return env;
    }

    static string File(string key, string value) => $$"""
        { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "startupApps": { "{{key}}": {{value}} } }
        """;

    /// <summary>The states of Windows' StartupTaskState. Nothing is stored until Windows first needs the task, and it is on by then.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(0u, false)]
    [InlineData(1u, false)]
    [InlineData(2u, true)]
    public void Check_reads_the_task_s_state(uint? state, bool on)
    {
        Assert.Equal(ExitCodes.Success, With(on ? "true" : "false", state).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, With(on ? "false" : "true", state).Run("check", "u.json"));
    }

    [Theory]
    [MemberData(nameof(Tasks))]
    public void Turning_it_off_stores_what_Settings_stores(string key, string family, string task)
    {
        var env = new FakeEnvironment();
        env.Packages.Add(family);
        env.Registry.Set(Value(family, task, "State"), new DwordData(2));
        env.Files["u.json"] = File(key, "false");
        var before = (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new DwordData(1), env.Registry.Read(Value(family, task, "State")));
        var at = Assert.IsType<QwordData>(env.Registry.Read(Value(family, task, "LastDisabledTime"))).Value;
        Assert.InRange(at, before, (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        env.Registry.Changes.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(new DwordData(2), env.Registry.Read(Value(family, task, "State")));
    }

    /// <summary>Without the second value, Windows does not start the task of an app that was never opened.</summary>
    [Fact]
    public void Turning_it_on_stores_what_Settings_stores()
    {
        var env = With("true", 1);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new DwordData(2), env.Registry.Read(Of("State")));
        Assert.Equal(new DwordData(1), env.Registry.Read(Of("UserEnabledStartupOnce")));
    }

    [Fact]
    public void Restore_removes_a_state_that_was_absent()
    {
        var env = With("false", null);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Null(env.Registry.Read(Of("State")));
        Assert.Null(env.Registry.Read(Of("LastDisabledTime")));
    }

    /// <summary>Settings greys the switch out in these two states, off in 3 and on in 4.</summary>
    [Theory]
    [InlineData(3u, "false", "true")]
    [InlineData(4u, "true", "false")]
    public void A_state_set_by_policy_forces_its_value(uint state, string forced, string other)
    {
        var satisfied = With(forced, state);
        Assert.Equal(ExitCodes.Success, satisfied.Run("apply", "u.json"));
        Assert.Empty(satisfied.Registry.Changes);

        var conflicting = With(other, state);
        Assert.Equal(ExitCodes.Incomplete, conflicting.Run("apply", "u.json"));
        Assert.Contains($"windows-user:startupApps.copilot: a policy keeps {other} from taking effect", conflicting.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(conflicting.Registry.Changes);
    }

    /// <summary>These override the task's state without changing it, and Windows starts it, or does not, accordingly.</summary>
    [Theory]
    [InlineData(RegistryRoot.LocalMachine, SystemPolicies, "EnableFullTrustStartupTasks", 0u, "false", "true")]
    [InlineData(RegistryRoot.LocalMachine, SystemPolicies, "EnableFullTrustStartupTasks", 1u, "true", "false")]
    [InlineData(RegistryRoot.LocalMachine, SystemPolicies, "SupportFullTrustStartupTasks", 0u, "false", "true")]
    [InlineData(RegistryRoot.LocalMachine, ExplorerPolicies, "DisableCurrentUserRun", 1u, "false", "true")]
    [InlineData(RegistryRoot.CurrentUser, ExplorerPolicies, "DisableCurrentUserRun", 1u, "false", "true")]
    internal void A_policy_forces_its_value(RegistryRoot root, string key, string name, uint data, string forced, string other)
    {
        var satisfied = With(forced, forced == "true" ? 1u : 2u);
        satisfied.Registry.Set(new(root, key, name), new DwordData(data));
        Assert.Equal(ExitCodes.Success, satisfied.Run("apply", "u.json"));
        Assert.Empty(satisfied.Registry.Changes);

        var conflicting = With(other, null);
        conflicting.Registry.Set(new(root, key, name), new DwordData(data));
        Assert.Equal(ExitCodes.Incomplete, conflicting.Run("apply", "u.json"));
        Assert.Contains($"{name} is {data}", conflicting.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(conflicting.Registry.Changes);
    }

    /// <summary>What a clean install has.</summary>
    [Fact]
    public void Policies_that_leave_the_choice_to_the_user_do_nothing()
    {
        var env = With("false", 2);
        env.Registry.Set(new(RegistryRoot.LocalMachine, SystemPolicies, "EnableFullTrustStartupTasks"), new DwordData(2));
        env.Registry.Set(new(RegistryRoot.LocalMachine, SystemPolicies, "SupportFullTrustStartupTasks"), new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new DwordData(1), env.Registry.Read(Of("State")));
    }

    [Fact]
    public void Without_the_app_only_off_is_satisfied()
    {
        var off = With("false", null);
        off.Packages.Clear();
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("true", null);
        on.Packages.Clear();
        Assert.Equal(ExitCodes.Incomplete, on.Run("check", "u.json"));
        Assert.Contains("this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_state_settle_does_not_know_is_an_error()
    {
        var env = With("false", 5);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains("State holds 5", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }
}
