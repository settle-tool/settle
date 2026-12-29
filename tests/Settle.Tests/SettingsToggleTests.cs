using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// The settings that settle reads from the registry but can only turn in the Settings app, because it may not write the value
/// or Windows ignores one that settle writes: lockScreen.backgroundOnSignInScreen and appPermissions.unpairedDevices.
/// </summary>
public class SettingsToggleTests
{
    const string SignIn = "lockScreen.backgroundOnSignInScreen";
    const string Unpaired = "appPermissions.unpairedDevices";

    internal static RegistryValueName Hidden(string sid) => new(
        RegistryRoot.LocalMachine,
        $@"SOFTWARE\Microsoft\Windows\CurrentVersion\SystemProtectedUserData\{sid}\AnyoneRead\LockScreen",
        "HideLogonBackgroundImage");

    internal static readonly RegistryValueName Consent = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\bluetoothSync", "Value");

    static RegistryValueName Location(string key) => key == SignIn ? Hidden(FakeEnvironment.Sid) : Consent;

    static RegistryData Data(string key, bool on) => key == SignIn ? new DwordData(on ? 0u : 1u) : new StringData(on ? "Allow" : "Deny");

    /// <summary>A PC whose Settings turns the value, as Windows does, and a file that asks for one.</summary>
    static FakeEnvironment With(string key, bool value, bool? stored)
    {
        var env = new FakeEnvironment();
        if (stored is { } on)
            env.Registry.Set(Location(key), Data(key, on));
        env.SettingsApp.OnFlip = to => env.Registry.Set(Location(key), Data(key, to));
        env.Files["u.json"] =
            $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", {{RegistrySettingTests.Json(key, value ? "true" : "false")}} }""";
        return env;
    }

    [Theory]
    [InlineData(SignIn, true, true)]
    [InlineData(SignIn, false, false)]
    [InlineData(SignIn, null, true)]
    [InlineData(Unpaired, true, true)]
    [InlineData(Unpaired, false, false)]
    [InlineData(Unpaired, null, true)]
    public void Check_reads_the_registry(string key, bool? stored, bool value)
    {
        Assert.Equal(ExitCodes.Success, With(key, value, stored).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, With(key, !value, stored).Run("check", "u.json"));
    }

    [Theory]
    [InlineData(SignIn, "ms-settings:lockscreen SystemSettings_Personalize_LogonScreenBackgroundUseColor_ToggleSwitch")]
    [InlineData(Unpaired, "ms-settings:privacy-customdevices SystemSettings_CapabilityAccess_BluetoothSync_UserGlobal_ToggleSwitch")]
    public void Apply_and_restore_turn_the_switch_in_Settings_with_the_flag(string key, string toggle)
    {
        var env = With(key, false, true);
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains("Add --allow-uia", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.SettingsApp.Flips);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal([$"{toggle} off"], env.SettingsApp.Flips);
        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-uia"));
        Assert.Equal([$"{toggle} off", $"{toggle} on"], env.SettingsApp.Flips);
        Assert.Equal(Data(key, true), env.Registry.Read(Location(key)));
        Assert.Empty(env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    /// <summary>The switch cannot delete the value, so an original "absent" becomes what it means.</summary>
    [Theory]
    [InlineData(SignIn)]
    [InlineData(Unpaired)]
    public void Restoring_an_absent_value_turns_the_switch_on(string key)
    {
        var env = With(key, false, null);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-uia"));
        Assert.Equal(Data(key, true), env.Registry.Read(Location(key)));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Other_data_is_an_error()
    {
        foreach (var (key, data) in ((string, RegistryData)[])[(SignIn, new DwordData(2)), (Unpaired, new StringData("Prompt"))])
        {
            var env = With(key, false, null);
            env.Registry.Set(Location(key), data);
            Assert.Equal(ExitCodes.Error, env.Run("apply", "--allow-uia", "u.json"));
            Assert.Contains($"windows-user:{key}: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
            Assert.Empty(env.SettingsApp.Flips);
        }
    }

    [Theory]
    [InlineData(SignIn, @"SOFTWARE\Policies\Microsoft\Windows\System", "DisableLogonBackgroundImage", 1u, false)]
    [InlineData(SignIn, @"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoChangingLockScreen", 1u, true)]
    [InlineData(Unpaired, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsSyncWithDevices", 1u, true)]
    [InlineData(Unpaired, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsSyncWithDevices", 2u, false)]
    public void A_policy_forces_a_value_or_freezes_the_current_one(string key, string policyKey, string name, uint data, bool forced)
    {
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, policyKey, name);
        var same = With(key, forced, true);
        same.Registry.Set(policy, new DwordData(data));
        Assert.Equal(ExitCodes.Success, same.Run("apply", "--allow-uia", "u.json"));
        Assert.Empty(same.SettingsApp.Flips);

        var other = With(key, !forced, true);
        other.Registry.Set(policy, new DwordData(data));
        Assert.Equal(ExitCodes.Incomplete, other.Run("apply", "--allow-uia", "u.json"));
        Assert.Contains($"windows-user:{key}: a policy keeps {(forced ? "false" : "true")} from taking effect", other.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(other.SettingsApp.Flips);

        other.Registry.Set(policy, new DwordData(0));
        Assert.Equal(ExitCodes.Success, other.Run("apply", "--allow-uia", "u.json"));
    }
}
