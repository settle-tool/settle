using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-user xboxMode, against an in-memory registry.</summary>
public class XboxModeTests
{
    internal const string Package = "Microsoft.GamingApp_8wekyb3d8bbwe";
    internal const string Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Gaming_GamingPosture_EnableFullScreenExperienceToggle_Old";
    const string App = $"{Package}!Microsoft.Xbox.App";

    internal static readonly RegistryValueName HomeApp = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GamingConfiguration", "GamingHomeApp");

    static FakeEnvironment With(string value, string? stored, bool installed = true, bool registered = true)
    {
        var env = new FakeEnvironment();
        if (registered)
            env.Registry.AddKey(RegistryRoot.LocalMachine, Registration);
        if (installed)
            env.Packages.Add(Package);
        if (stored is not null)
            env.Registry.Set(HomeApp, new StringData(stored));
        env.Files["u.json"] = $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "xboxMode": {{value}} }""";
        return env;
    }

    [Theory]
    [InlineData(App, "true")]
    [InlineData("", "false")]
    [InlineData(null, "true")]
    public void Check_reads_the_home_app(string? stored, string value)
    {
        Assert.Equal(ExitCodes.Success, With(value, stored).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, With(value == "true" ? "false" : "true", stored).Run("check", "u.json"));
    }

    [Theory]
    [InlineData("false", App, "")]
    [InlineData("false", null, "")]
    [InlineData("true", "", App)]
    public void Apply_stores_what_Settings_stores_and_restore_puts_back_the_original(string value, string? stored, string applied)
    {
        var env = With(value, stored);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new StringData(applied), env.Registry.Read(HomeApp));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(stored is null ? null : new StringData(stored), env.Registry.Read(HomeApp));
    }

    /// <summary>Settings may offer other home apps some day, and a boolean could not bring one back.</summary>
    [Fact]
    public void Another_home_app_is_an_error()
    {
        var env = With("false", "Contoso.Games_h91ms92gdsmmt!App");

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains("windows-user:xboxMode: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Without_the_app_or_the_switch_there_is_no_XBOX_mode(bool installed, bool registered)
    {
        var off = With("false", null, installed, registered);
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("true", null, installed, registered);
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains("windows-user:xboxMode: this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
    }
}
