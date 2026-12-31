using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-user lockScreen.widgets.weather, against an in-memory registry and Settings app.</summary>
public class LockScreenWeatherTests
{
    const string Platform = "Microsoft.WidgetsPlatformRuntime_8wekyb3d8bbwe";
    const string Weather = "Microsoft.StartExperiencesApp_8wekyb3d8bbwe";
    const string LockScreen = @"Software\Microsoft\Windows\CurrentVersion\DSH\Widgets\Properties\3A44A231-7D1F-4DF3-A8C0-465BEBA4664A";
    const string Session = FakeEnvironment.LocalAppData + $@"\Packages\{Platform}\LocalState\WidgetSessions\{Weather}!MicrosoftStart!!MicrosoftStartWeatherWidgets\";
    const string Ours = "2a188213-9494-437d-a2ad-11d8452325d4";
    const string Other = "ef99bf34-2017-488e-961f-3a838c0f14a1";

    static readonly RegistryValueName Enabled = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Lock Screen", "LockScreenWidgetsEnabled");

    static FakeEnvironment With(string settings, bool shown)
    {
        var env = new FakeEnvironment();
        env.Registry.AddKey(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Personalize_LockScreenWidgetsEnabled");
        env.Packages.UnionWith([Platform, Weather]);
        if (shown)
        {
            env.Registry.AddKey(RegistryRoot.CurrentUser, $@"{LockScreen}\{Ours}");
            env.Files[$"{Session}{Ours}.dat"] = "";
        }
        env.SettingsApp.OnChoose = () =>
        {
            // Settings lists the widgets only while the lock screen shows any.
            if (env.Registry.Read(Enabled) == new DwordData(0))
                throw new UiException("Settings did not show the item");
            env.Files.Remove($"{Session}{Ours}.dat");
        };
        env.Files["u.json"] = $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "lockScreen": { "widgets": { {{settings}} } } }""";
        return env;
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void Check_reads_whether_the_lock_screen_has_the_widget(bool shown, string value)
    {
        Assert.Equal(ExitCodes.Success, With($"\"weather\": {value}", shown).Run("check", "u.json"));
        Assert.Equal(ExitCodes.Incomplete, With($"\"weather\": {(shown ? "false" : "true")}", shown).Run("check", "u.json"));
    }

    /// <summary>Windows leaves keys of widgets that are gone, and the taskbar's widgets have files but no key here.</summary>
    [Fact]
    public void Only_a_key_and_a_file_together_are_a_widget()
    {
        var env = With("\"weather\": false", shown: false);
        env.Registry.AddKey(RegistryRoot.CurrentUser, $@"{LockScreen}\{Ours}");
        env.Files[$"{Session}{Other}.dat"] = "";

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    [Fact]
    public void Removing_it_needs_the_UI_and_adding_it_back_is_manual()
    {
        var env = With("\"weather\": false", shown: true);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Empty(env.SettingsApp.Choices);
        Assert.Contains("--allow-uia", env.Stderr.ToString(), StringComparison.Ordinal);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal(["ms-settings:lockscreen LockScreenWidgetSetting_Weather_EntityItem Remove"], env.SettingsApp.Choices);
        Assert.Empty(env.Registry.Changes);

        env.ClearOutput();
        Assert.Equal(ExitCodes.Incomplete, env.Run("restore", "--allow-uia"));
        Assert.Contains("Settings > Personalization > Lock screen > Add widget > Weather", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Single(env.SettingsApp.Choices);
    }

    /// <summary>Both keys in one file, in a first run and when the widgets were already off.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0u)]
    public void Widgets_that_are_off_come_on_only_while_it_is_removed(uint? enabled)
    {
        var env = With("\"enabled\": false, \"weather\": false", shown: true);
        if (enabled is { } data)
            env.Registry.Set(Enabled, new DwordData(data));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));

        Assert.Single(env.SettingsApp.Choices);
        Assert.Equal(new DwordData(0), env.Registry.Read(Enabled));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    [Fact]
    public void Widgets_go_off_again_when_removing_it_fails()
    {
        var env = With("\"weather\": false", shown: true);
        env.Registry.Set(Enabled, new DwordData(0));
        env.SettingsApp.OnChoose = null;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "u.json"));

        Assert.Contains("Settings did not show the item", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(new DwordData(0), env.Registry.Read(Enabled));
    }

    [Theory]
    [InlineData("DisableWidgetsOnLockScreen")]
    [InlineData("AllowNewsAndInterests")]
    public void A_policy_against_widgets_hides_it(string policy)
    {
        var name = new RegistryValueName(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", policy);
        var off = With("\"weather\": false", shown: true);
        off.Registry.Set(name, new DwordData(0));
        Assert.Equal(ExitCodes.Success, off.Run("check", "u.json"));

        var on = With("\"weather\": true", shown: true);
        on.Registry.Set(name, new DwordData(0));
        Assert.Equal(ExitCodes.Incomplete, on.Run("check", "u.json"));
    }

    [Theory]
    [InlineData(Platform)]
    [InlineData(Weather)]
    public void Without_its_apps_there_is_no_widget(string missing)
    {
        var off = With("\"weather\": false", shown: false);
        off.Packages.Remove(missing);
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));

        var on = With("\"weather\": true", shown: false);
        on.Packages.Remove(missing);
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains("windows-user:lockScreen.widgets.weather: this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
    }
}
