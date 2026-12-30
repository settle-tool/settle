using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-user startupApps.oneDrive, against an in-memory registry. What it shares with Edge's entry is in EdgeStartupTests.</summary>
public class OneDriveStartupTests
{
    const string Key = "windows-user:startupApps.oneDrive";

    static readonly RegistryValueName Run = new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "OneDrive");
    static readonly RegistryValueName Approved =
        new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "OneDrive");

    static FakeEnvironment With(string value, bool entry = true)
    {
        var env = new FakeEnvironment();
        if (entry)
            env.Registry.Set(Run, new StringData(@"""C:\Program Files\Microsoft OneDrive\OneDrive.exe"" /background"));
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "startupApps": { "oneDrive": {{value}} } }
            """;
        return env;
    }

    [Fact]
    public void Turning_it_off_keeps_the_entry_and_restore_puts_back_the_original()
    {
        var env = With("false");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(1, Assert.IsType<BinaryData>(env.Registry.Read(Approved)).Value[0]);
        Assert.NotNull(env.Registry.Read(Run));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Null(env.Registry.Read(Approved));
    }

    /// <summary>OneDrive's own switch removes the entry, and its installer adds one with another name.</summary>
    [Fact]
    public void Without_the_startup_entry_only_off_is_satisfied()
    {
        var off = With("false", entry: false);
        off.Registry.Set(Run with { Name = "OneDriveSetup" }, new StringData("x"));
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("true", entry: false);
        Assert.Equal(ExitCodes.Incomplete, on.Run("check", "u.json"));
        Assert.Contains($"{Key}: this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_policy_against_the_account_s_startup_entries_satisfies_off()
    {
        var env = With("false");
        env.Registry.Set(new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisableCurrentUserRun"), new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);
    }
}
