using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-user notifications.apps, the switches for single senders, against an in-memory registry.</summary>
public class AppNotificationTests
{
    const string Settings = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";

    /// <summary>Each key, the sender's app user model ID, and its name in Settings.</summary>
    public static TheoryData<string, string, string> Senders => new()
    {
        { "oneDrive", "Microsoft.SkyDrive.Desktop", "OneDrive" },
        { "phoneLinkSetup", "Microsoft.YourPhone_8wekyb3d8bbwe!YourPhoneSetup", "Setup" },
    };

    internal static RegistryValueName Enabled(string sender) => new(RegistryRoot.CurrentUser, $@"{Settings}\{sender}", "Enabled");

    static FakeEnvironment With(string key, string value, string sender, uint? enabled)
    {
        var env = new FakeEnvironment();
        if (enabled is { } e)
            env.Registry.Set(Enabled(sender), new DwordData(e));
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "notifications": { "apps": { "{{key}}": {{value}} } } }
            """;
        return env;
    }

    /// <summary>Settings turns a sender on by deleting the value. Other programs may store a 1.</summary>
    [Theory]
    [MemberData(nameof(Senders))]
    public void Check_reads_the_sender_s_switch(string key, string sender, string name)
    {
        _ = name;
        foreach (var on in (uint?[])[null, 1])
        {
            Assert.Equal(ExitCodes.Success, With(key, "true", sender, on).Run("check", "u.json"));
            Assert.Equal(ExitCodes.Incomplete, With(key, "false", sender, on).Run("check", "u.json"));
        }
        Assert.Equal(ExitCodes.Success, With(key, "false", sender, 0).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, With(key, "true", sender, 0).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Error, With(key, "true", sender, 2).Run("check", "u.json"));
    }

    /// <summary>Windows follows a value that turns a sender off, but not one that turns it on again.</summary>
    [Theory]
    [MemberData(nameof(Senders))]
    public void Turning_it_off_is_direct_and_turning_it_on_is_by_hand(string key, string sender, string name)
    {
        var steps = $"Settings > System > Notifications > {name} (ms-settings:notifications)";
        var env = With(key, "false", sender, null);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new DwordData(0), env.Registry.Read(Enabled(sender)));

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Contains(
            $"windows-user:notifications.apps.{key}: settle cannot change this to true, so do it by hand: {steps}.",
            env.Stderr.ToString(),
            StringComparison.Ordinal);
        Assert.Equal(new DwordData(0), env.Registry.Read(Enabled(sender)));
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));

        env.Registry.Delete(Enabled(sender)); // as Settings does
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));

        var off = With(key, "true", sender, 0);
        Assert.Equal(ExitCodes.Incomplete, off.Run("apply", "u.json"));
        Assert.Contains(steps, off.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(off.Registry.Changes);
    }

    /// <summary>This policy turns off every notification.</summary>
    [Fact]
    public void The_policy_against_notifications_forces_false()
    {
        var policy = new RegistryValueName(
            RegistryRoot.CurrentUser, @"Software\Policies\Microsoft\Windows\CurrentVersion\PushNotifications", "NoToastApplicationNotification");
        var satisfied = With("oneDrive", "false", "Microsoft.SkyDrive.Desktop", null);
        satisfied.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Success, satisfied.Run("apply", "u.json"));
        Assert.Empty(satisfied.Registry.Changes);

        var conflicting = With("oneDrive", "true", "Microsoft.SkyDrive.Desktop", null);
        conflicting.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Incomplete, conflicting.Run("apply", "u.json"));
        Assert.Contains("NoToastApplicationNotification is 1", conflicting.Stderr.ToString(), StringComparison.Ordinal);
    }
}
