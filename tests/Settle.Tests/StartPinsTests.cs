using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>start.pins, which unpins apps through Explorer and pins packaged apps directly, against an in-memory Start.</summary>
public class StartPinsTests
{
    internal const string Edge = "MSEdge";
    internal const string Calculator = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
    const string OneDrivePhotos = "Microsoft.OneDrive.Photos_8wekyb3d8bbwe!OneDrive.App";
    const string WindowsPhotos = "Microsoft.Windows.Photos_8wekyb3d8bbwe!App";
    const string EdgeKey = "windows-user:start.pins.microsoftEdge";
    const string CalculatorKey = "windows-user:start.pins.calculator";
    const string PhotosKey = "windows-user:start.pins.photos";

    /// <summary>Edge and Calculator installed and pinned, as on a clean install, and a file with these pins.</summary>
    static FakeEnvironment With(string pins)
    {
        var env = new FakeEnvironment();
        env.StartMenu.Apps[Edge] = PinOffer.Unpin;
        env.StartMenu.OnceUnpinned[Edge] = PinOffer.Neither; // Edge offers no verb once unpinned, only its shortcut does
        env.StartMenu.Apps[Calculator] = PinOffer.Unpin;
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "start": { "pins": { {{pins}} } } }
            """;
        return env;
    }

    static string Listed(string key, string value, string steps) =>
        $"{key}: settle can change this to {value} only through the UI. Add --allow-uia to allow that, or do it by hand: {steps}.";

    const string UnpinEdgeSteps = "Start > Pinned > Microsoft Edge > Unpin from Start";
    const string PinEdgeSteps = "Start > All > Microsoft Edge > Pin to Start";
    const string UnpinCalculatorSteps = "Start > Pinned > Calculator > Unpin from Start";
    const string PinCalculatorSteps = "Start > All > Calculator > Pin to Start";

    [Theory]
    [InlineData(true, "true", "false")]
    [InlineData(false, "false", "true")]
    public void Check_reads_the_pin_from_the_context_menu(bool pinned, string value, string other)
    {
        var offer = pinned ? PinOffer.Unpin : PinOffer.Pin;
        var env = With($"\"calculator\": {value}");
        env.StartMenu.Apps[Calculator] = offer;
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        env = With($"\"calculator\": {other}");
        env.StartMenu.Apps[Calculator] = offer;
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal($"{CalculatorKey}: is {value}; the file wants {other}.", env.Stderr.ToString().Trim());
        Assert.Empty(env.StartMenu.Changes);
    }

    /// <summary>Start will not pin Edge from shell:AppsFolder once it is unpinned, so its menu there offers neither.</summary>
    [Fact]
    public void An_app_that_offers_neither_counts_as_unpinned_while_Settings_offers_one()
    {
        var env = With("\"microsoftEdge\": false");
        env.StartMenu.Apps[Edge] = PinOffer.Neither;
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        env.StartMenu.Apps[FakeStartMenu.Settings] = PinOffer.Pin;
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    /// <summary>While Start's host restarts, every app offers neither. Fail safe.</summary>
    [Fact]
    public void When_Settings_offers_neither_too_Start_is_not_answering()
    {
        var env = With("\"microsoftEdge\": false");
        env.StartMenu.Apps[Edge] = PinOffer.Neither;
        env.StartMenu.Apps[FakeStartMenu.Settings] = PinOffer.Neither;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal(
            $"{EdgeKey}: cannot tell the current value: Start is not answering: not even Settings offers to pin or unpin it. Try again in a moment.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.StartMenu.Changes);
    }

    [Fact]
    public void An_app_that_is_not_installed_satisfies_false_and_cannot_be_pinned()
    {
        var env = With("\"clock\": false, \"paint\": false");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Empty(env.StartMenu.Changes);

        env = With("\"clock\": true");
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal(
            "windows-user:start.pins.clock: this PC does not have the feature, so true cannot take effect.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.StartMenu.Changes);
    }

    [Fact]
    public void Without_the_flag_apply_changes_nothing_and_lists_the_steps_to_unpin()
    {
        var env = With("\"microsoftEdge\": false, \"calculator\": false");

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal(
            [Listed(EdgeKey, "false", UnpinEdgeSteps), Listed(CalculatorKey, "false", UnpinCalculatorSteps)],
            env.Stderr.ToString().Trim().Split(Environment.NewLine));
        Assert.Empty(env.StartMenu.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void With_the_flag_apply_unpins_through_Explorer()
    {
        var env = With("\"microsoftEdge\": false, \"calculator\": false");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "--allow-uia", "u.json"));
        Assert.Equal([$"explorer unpin {Edge}", $"explorer unpin {Calculator}"], env.StartMenu.Changes);
        Assert.Empty(env.Stderr.ToString());
        Assert.Contains($"{EdgeKey}: true -> false", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));

        env.StartMenu.Changes.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Empty(env.StartMenu.Changes);
    }

    [Fact]
    public void A_packaged_app_is_pinned_directly_without_the_flag()
    {
        var env = With("\"calculator\": true");
        env.StartMenu.Apps[Calculator] = PinOffer.Pin;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$"request pin {Calculator}"], env.StartMenu.Changes);
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Edge_is_pinned_through_Explorer_and_only_with_the_flag()
    {
        var env = With("\"microsoftEdge\": true");
        env.StartMenu.Apps[Edge] = PinOffer.Neither;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal(Listed(EdgeKey, "true", PinEdgeSteps), env.Stderr.ToString().Trim());
        Assert.Empty(env.StartMenu.Changes);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal([$"explorer pin {Edge}"], env.StartMenu.Changes);
    }

    [Fact]
    public void An_app_with_several_IDs_is_pinned_while_any_of_them_is()
    {
        var env = With("\"photos\": true");
        env.StartMenu.Apps[OneDrivePhotos] = PinOffer.Pin;
        env.StartMenu.Apps[WindowsPhotos] = PinOffer.Unpin;
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        env.StartMenu.Apps[WindowsPhotos] = PinOffer.Pin;
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
    }

    [Fact]
    public void False_unpins_every_ID_of_an_app()
    {
        var env = With("\"photos\": false");
        env.StartMenu.Apps[OneDrivePhotos] = PinOffer.Unpin;
        env.StartMenu.Apps[WindowsPhotos] = PinOffer.Unpin;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal([$"explorer unpin {OneDrivePhotos}", $"explorer unpin {WindowsPhotos}"], env.StartMenu.Changes);
    }

    [Theory]
    [InlineData(true, OneDrivePhotos)]
    [InlineData(false, WindowsPhotos)]
    public void True_pins_the_first_ID_that_is_installed(bool oneDrivePhotos, string pinned)
    {
        var env = With("\"photos\": true");
        if (oneDrivePhotos)
            env.StartMenu.Apps[OneDrivePhotos] = PinOffer.Pin;
        env.StartMenu.Apps[WindowsPhotos] = PinOffer.Pin;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$"request pin {pinned}"], env.StartMenu.Changes);
    }

    [Fact]
    public void When_Explorer_fails_apply_says_why_and_lists_the_steps()
    {
        var env = With("\"microsoftEdge\": false");
        env.StartMenu.ExplorerFails = true;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Equal(
            $"{EdgeKey}: settle could not change this to false, because Explorer did not show the app. Do it by hand: {UnpinEdgeSteps}.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void When_Start_does_not_pin_an_app_apply_lists_the_steps()
    {
        var env = With("\"calculator\": true");
        env.StartMenu.Apps[Calculator] = PinOffer.Pin;
        env.StartMenu.RefusesRequests = true;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal(
            $"{CalculatorKey}: settle could not change this to true, because Start did not pin it. Do it by hand: {PinCalculatorSteps}.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void A_change_that_Start_ignores_is_not_a_success()
    {
        var env = With("\"calculator\": false");
        env.StartMenu.IgnoresChanges = true;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "u.json"));
        Assert.Contains("Start did not change", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Restore_pins_a_packaged_app_again_directly()
    {
        var env = With("\"calculator\": false");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        env.StartMenu.Changes.Clear();

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([$"request pin {Calculator}"], env.StartMenu.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Restore_needs_the_flag_to_pin_Edge_again()
    {
        var env = With("\"microsoftEdge\": false");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "u.json"));
        env.StartMenu.Changes.Clear();
        env.ClearOutput();

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Equal(Listed(EdgeKey, "true", PinEdgeSteps), env.Stderr.ToString().Trim());
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-uia"));
        Assert.Equal([$"explorer pin {Edge}"], env.StartMenu.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }
}
