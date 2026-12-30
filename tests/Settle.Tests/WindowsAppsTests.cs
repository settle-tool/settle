using Settle.Results;
using Settle.Settings;

namespace Settle.Tests;

/// <summary>windows-user apps, the apps that come with Windows, against an in-memory list of packages.</summary>
public class WindowsAppsTests
{
    const string Clipchamp = "Clipchamp.Clipchamp_yxz26nhyzhsrt";
    const string ClipchampKey = "windows-user:apps.clipchamp";
    const string InstallSteps = "Microsoft Store > Microsoft Clipchamp > Install (ms-windows-store://pdp/?ProductId=9P1J8S7CCWWT)";

    /// <summary>Each key, and the package family it removes.</summary>
    public static TheoryData<string, string> Apps => new()
    {
        { "bing", "Microsoft.BingSearch_8wekyb3d8bbwe" },
        { "camera", "Microsoft.WindowsCamera_8wekyb3d8bbwe" },
        { "clipchamp", "Clipchamp.Clipchamp_yxz26nhyzhsrt" },
        { "clock", "Microsoft.WindowsAlarms_8wekyb3d8bbwe" },
        { "copilot", "Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe" },
        { "edgeForGameBar", "Microsoft.Edge.GameAssist_8wekyb3d8bbwe" },
        { "feedbackHub", "Microsoft.WindowsFeedbackHub_8wekyb3d8bbwe" },
        { "gameBar", "Microsoft.XboxGamingOverlay_8wekyb3d8bbwe" },
        { "getHelp", "Microsoft.GetHelp_8wekyb3d8bbwe" },
        { "mailAndCalendar", "microsoft.windowscommunicationsapps_8wekyb3d8bbwe" },
        { "maps", "Microsoft.WindowsMaps_8wekyb3d8bbwe" },
        { "mediaPlayer", "Microsoft.ZuneMusic_8wekyb3d8bbwe" },
        { "news", "Microsoft.BingNews_8wekyb3d8bbwe" },
        { "outlook", "Microsoft.OutlookForWindows_8wekyb3d8bbwe" },
        { "people", "Microsoft.People_8wekyb3d8bbwe" },
        { "phoneLink", "Microsoft.YourPhone_8wekyb3d8bbwe" },
        { "photos", "Microsoft.OneDrive.Photos_8wekyb3d8bbwe" },
        { "powerAutomate", "Microsoft.PowerAutomateDesktop_8wekyb3d8bbwe" },
        { "quickAssist", "MicrosoftCorporationII.QuickAssist_8wekyb3d8bbwe" },
        { "solitaireAndCasualGames", "Microsoft.MicrosoftSolitaireCollection_8wekyb3d8bbwe" },
        { "soundRecorder", "Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe" },
        { "stickyNotes", "Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe" },
        { "teams", "MSTeams_8wekyb3d8bbwe" },
        { "toDo", "Microsoft.Todos_8wekyb3d8bbwe" },
        { "weather", "Microsoft.BingWeather_8wekyb3d8bbwe" },
        { "xbox", "Microsoft.GamingApp_8wekyb3d8bbwe" },
        { "xboxLive", "Microsoft.Xbox.TCUI_8wekyb3d8bbwe" },
    };

    static FakeEnvironment With(string apps, params string[] installed)
    {
        var env = new FakeEnvironment();
        env.Packages.UnionWith(installed);
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "apps": { {{apps}} } }
            """;
        return env;
    }

    [Theory]
    [MemberData(nameof(Apps))]
    public void False_removes_the_app_and_nothing_else(string key, string family)
    {
        var env = With($"\"{key}\": false", [.. Apps.Select(a => a.Data.Item2), "Microsoft.Windows.Photos_8wekyb3d8bbwe", "Microsoft.Windows.DevHome_8wekyb3d8bbwe"]);
        var others = env.Packages.Where(p => p != family).ToList();

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Empty(env.RemovedPackages);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([family], env.RemovedPackages);
        Assert.Equal(others, [.. env.Packages]);
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Single(env.RemovedPackages);
    }

    [Fact]
    public void The_keys_are_the_agreed_apps() => Assert.Equal(
        Apps.Select(a => $"apps.{a.Data.Item1}").Order(StringComparer.Ordinal),
        Catalog.All.Select(s => s.Key).Where(k => k.StartsWith("apps.", StringComparison.Ordinal)).Order(StringComparer.Ordinal));

    /// <summary>settle is not a package manager, so it never installs an app.</summary>
    [Fact]
    public void True_lists_the_steps()
    {
        Assert.Equal(ExitCodes.Success, With("\"clipchamp\": true", Clipchamp).Run("apply", "u.json"));

        var env = With("\"clipchamp\": true");
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal($"{ClipchampKey}: settle cannot change this to true, so do it by hand: {InstallSteps}.", env.Stderr.ToString().Trim());
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Restore_lists_the_steps_until_the_app_is_back()
    {
        var env = With("\"clipchamp\": false", Clipchamp);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Contains(InstallSteps, env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));

        env.Packages.Add(Clipchamp);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void A_failed_removal_lists_the_steps_and_the_others_go_on()
    {
        var env = With("\"clipchamp\": false, \"weather\": false", Clipchamp, "Microsoft.BingWeather_8wekyb3d8bbwe");
        env.PackageErrors[Clipchamp] = new ByHandException("Windows did not uninstall it (Access is denied.)");

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains(
            $"{ClipchampKey}: settle could not change this to false, because Windows did not uninstall it (Access is denied.). Do it by hand: "
            + "Settings > Apps > Installed apps > Microsoft Clipchamp > More > Uninstall (ms-settings:appsfeatures).",
            env.Stderr.ToString(),
            StringComparison.Ordinal);
        Assert.Equal(["Microsoft.BingWeather_8wekyb3d8bbwe"], env.RemovedPackages);
    }
}
