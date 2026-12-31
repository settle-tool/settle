using Settle.Settings;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>Reading each app's context menu once a run, which Start's pins and the taskbar's share.</summary>
public class AppMenusTests
{
    const string App = "App";
    static readonly Dictionary<string, string> Pinned = new() { [AppMenus.UnpinFromStart] = "Unpin from Start" };
    static readonly Dictionary<string, string> Unpinned = new() { [AppMenus.PinToStart] = "Pin to Start" };
    static readonly Dictionary<string, string> Neither = new() { ["open"] = "Open" };

    readonly List<string> reads = [];
    IReadOnlyDictionary<string, string>? menu = Pinned;

    /// <summary>For how many reads the shell leaves out the app, though it is installed.</summary>
    int gap;

    bool installed;

    AppMenus Menus() => new(
        app =>
        {
            reads.Add(app);
            return gap-- > 0 ? null : menu;
        },
        _ => installed,
        patience: TimeSpan.FromMilliseconds(500));

    [Fact]
    public void Each_app_is_read_once()
    {
        var menus = Menus();
        Assert.Same(Pinned, menus.Verbs(App));
        Assert.Same(Pinned, menus.Verbs(App));
        menus.Verbs("Other");
        Assert.Equal([App, "Other"], reads);
    }

    [Fact]
    public void An_app_that_is_not_installed_is_looked_for_once()
    {
        menu = null;
        var menus = Menus();
        Assert.Null(menus.Verbs(App));
        Assert.Null(menus.Verbs(App));
        Assert.Single(reads);
    }

    /// <summary>
    /// The shell's list of apps once lacked Edge for a moment on CI. Taken as not installed, that satisfied false, so apply did
    /// nothing and said nothing.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_installed_app_that_the_shell_leaves_out_for_a_moment_is_read_again(bool keeps)
    {
        (installed, gap) = (true, 2);
        var menus = Menus();
        if (!keeps)
            menus.StopKeeping();
        Assert.Same(Pinned, menus.Verbs(App));
        Assert.Equal(3, reads.Count);
    }

    [Fact]
    public void An_installed_app_that_the_shell_keeps_leaving_out_is_an_error()
    {
        (installed, menu) = (true, null);
        Assert.Equal(
            "App is installed, but the shell does not list it now. Try again in a moment.",
            Assert.Throws<SettingReadException>(() => Menus().Verbs(App)).Message);
    }

    /// <summary>While Start's host restarts, menus lack its commands, so such a menu may be out of date a moment later.</summary>
    [Fact]
    public void A_menu_without_either_of_Starts_commands_is_read_again()
    {
        menu = Neither;
        var menus = Menus();
        Assert.Same(Neither, menus.Verbs(App));
        menu = Pinned;
        Assert.Same(Pinned, menus.Verbs(App));
    }

    [Fact]
    public void Whether_Start_answers_is_never_remembered()
    {
        var menus = Menus();
        menus.Verbs(AppMenus.SettingsApp);
        Assert.True(menus.StartAnswers());
        menu = Neither;
        Assert.False(menus.StartAnswers());
        menu = Unpinned;
        Assert.True(menus.StartAnswers());
        menu = null;
        Assert.False(menus.StartAnswers());
    }

    [Fact]
    public void Once_settle_starts_to_write_nothing_is_kept()
    {
        var menus = Menus();
        menus.Verbs(App);
        menus.StopKeeping();
        menu = Unpinned;
        Assert.Same(Unpinned, menus.Verbs(App));
        menu = null;
        Assert.Null(menus.Verbs(App));
    }

    /// <summary>A run may uninstall an app and then unpin it, and it waits until a pin has changed, so its writes need fresh menus.</summary>
    [Fact]
    public void Apply_and_restore_stop_keeping_menus_before_they_write_and_check_never_does()
    {
        var env = new FakeEnvironment();
        env.StartMenu.Apps[StartPinsTests.Calculator] = PinOffer.Unpin;
        env.Files["u.json"] = """
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "start": { "pins": { "calculator": false } } }
            """;
        var keptDuringWrites = new List<bool>();
        env.StartMenu.OnChange = () => keptDuringWrites.Add(env.AppMenus!.Keeps);

        env.Run("check", "u.json");
        Assert.True(env.AppMenus!.Keeps);
        env.Run("apply", "--allow-uia", "u.json");
        env.Run("restore", "--allow-uia");
        Assert.Equal([false, false], keptDuringWrites);
    }
}
