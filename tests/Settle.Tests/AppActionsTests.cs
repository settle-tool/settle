using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-user appActions, against an in-memory list of the apps that are off.</summary>
public class AppActionsTests
{
    internal const string Paint = "Microsoft.Paint_8wekyb3d8bbwe";

    public static TheoryData<string, string> Apps => new()
    {
        { "copilot", "Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe" },
        { "paint", Paint },
        { "photoViewer", "Microsoft.Windows.Photos_8wekyb3d8bbwe" },
    };

    static FakeEnvironment With(string app, string value, string? installed, bool registered = true)
    {
        var env = new FakeEnvironment();
        if (registered)
            env.Registry.AddKey(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_ActionFramework_AppActionsList");
        if (installed is not null)
            env.Packages.Add(installed);
        env.Files["u.json"] =
            $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", {{RegistrySettingTests.Json($"appActions.{app}", value)}} }""";
        return env;
    }

    [Theory]
    [MemberData(nameof(Apps))]
    public void Apply_and_restore_change_only_that_app(string app, string family)
    {
        var env = With(app, "false", family);
        env.AppActions.Off.Add("Contoso.Other_h91ms92gdsmmt");
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));

        Assert.Equal([$"off {family}", $"on {family}"], env.AppActions.Changes);
        Assert.Equal(["Contoso.Other_h91ms92gdsmmt"], env.AppActions.Off);
    }

    [Theory]
    [MemberData(nameof(Apps))]
    public void True_turns_an_app_back_on(string app, string family)
    {
        var env = With(app, "true", family);
        env.AppActions.Off.Add(family);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.AppActions.Off);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([family], env.AppActions.Off);
    }

    /// <summary>An app that is not there has no actions, and a build without the page recommends none.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(Paint, false)]
    public void Without_the_app_or_the_page_there_are_no_actions(string? installed, bool registered)
    {
        var off = With("paint", "false", installed, registered);
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.AppActions.Changes);

        var on = With("paint", "true", installed, registered);
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains("windows-user:appActions.paint: this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_that_do_not_open_are_an_error()
    {
        var env = With("paint", "false", Paint);
        env.AppActions.Fails = true;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains("windows-user:appActions.paint: cannot tell the current value: the settings did not open", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.AppActions.Changes);
    }
}
