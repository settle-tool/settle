using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>desktop.background against an in-memory registry and desktop.</summary>
public class DesktopTests
{
    const string Key = "windows-user:desktop.background";
    const string Current = @"Software\Microsoft\Windows\CurrentVersion\";
    const string CloudContent = @"Software\Policies\Microsoft\Windows\CloudContent";
    const string Mine = @"C:\Pictures\mine.jpg";
    const string Older = @"C:\Pictures\older.jpg";

    internal static readonly RegistryValueName Enabled = User(Current + @"DesktopSpotlight\Settings", "EnabledState");
    internal static readonly RegistryValueName Type = User(Current + @"Explorer\Wallpapers", "BackgroundType");
    internal static readonly RegistryValueName WallPaper = User(@"Control Panel\Desktop", "WallPaper");

    internal static RegistryValueName History(int index) => User(Current + @"Explorer\Wallpapers", $"BackgroundHistoryPath{index}");

    static RegistryValueName User(string key, string name) => new(RegistryRoot.CurrentUser, key, name);

    /// <summary>A PC whose desktop shows one background, and whose user last had the picture <see cref="Mine"/>.</summary>
    static FakeEnvironment With(string now, string desired)
    {
        var env = new FakeEnvironment();
        env.Files[Mine] = env.Files[Older] = env.Files[FakeDesktopBackground.Spotlight] = "";
        env.Registry.Set(History(0), new StringData(Mine));
        env.Registry.Set(History(1), new StringData(Older));
        env.Registry.Set(Enabled, new DwordData(now == "spotlight" ? 1u : 0u));
        env.Desktop.Now = now switch
        {
            "solidColor" => ShownBackground.Color,
            "slideshow" => ShownBackground.Slideshow,
            _ => ShownBackground.Picture,
        };
        env.Files["u.json"] = $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "desktop": { "background": "{{desired}}" } }""";
        return env;
    }

    static void AssertUnchanged(FakeEnvironment env)
    {
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Desktop.Changes);
    }

    [Theory]
    [InlineData("spotlight")]
    [InlineData("picture")]
    [InlineData("solidColor")]
    public void The_background_in_effect_satisfies_the_file(string value)
    {
        var env = With(value, value);
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        AssertUnchanged(env);
    }

    /// <summary>Settings' own record of the choice can be missing or old, so settle does not go by it.</summary>
    [Fact]
    public void The_type_that_Settings_records_does_not_count()
    {
        var env = With("picture", "picture");
        env.Registry.Set(Type, new DwordData(3));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    /// <summary>An account that never had Windows spotlight stores nothing about it.</summary>
    [Fact]
    public void Without_a_stored_state_spotlight_is_off()
    {
        var env = With("picture", "picture");
        env.Registry.Delete(Enabled);
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    [Theory]
    [InlineData("spotlight", "picture", $"picture {Mine}", 0u, 0u)]
    [InlineData("solidColor", "picture", $"picture {Mine}", 0u, 0u)]
    [InlineData("spotlight", "solidColor", "color", 0u, 1u)]
    [InlineData("picture", "solidColor", "color", 0u, 1u)]
    [InlineData("picture", "spotlight", $"picture {FakeDesktopBackground.Spotlight}", 1u, 3u)]
    [InlineData("solidColor", "spotlight", $"picture {FakeDesktopBackground.Spotlight}", 1u, 3u)]
    public void Apply_changes_the_background_and_restore_brings_it_back(string now, string desired, string change, uint enabled, uint type)
    {
        var env = With(now, desired);
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        env.ClearOutput();

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([change], env.Desktop.Changes);
        Assert.Equal(new DwordData(enabled), env.Registry.Read(Enabled));
        Assert.Equal(new DwordData(type), env.Registry.Read(Type));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Empty(env.Stderr.ToString());
        env.Files["u.json"] = env.Files["u.json"].Replace($"\"{desired}\"", $"\"{now}\"", StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Equal(new StringData(Mine), env.Registry.Read(History(0))); // Windows spotlight's pictures are not the user's
        if (now == "picture")
            Assert.Equal(new StringData(Mine), env.Registry.Read(WallPaper));
    }

    [Fact]
    public void A_deleted_picture_gives_way_to_the_one_before_it()
    {
        var env = With("spotlight", "picture");
        env.Files.Remove(Mine);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$"picture {Older}"], env.Desktop.Changes);
    }

    /// <summary>settle never chooses a picture, so it leaves the one that Windows showed last.</summary>
    [Fact]
    public void Without_any_earlier_picture_the_last_one_shown_stays()
    {
        var env = With("spotlight", "picture");
        env.Registry.Delete(History(0));
        env.Registry.Delete(History(1));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(["last picture"], env.Desktop.Changes);
        Assert.Equal(new DwordData(0), env.Registry.Read(Enabled));
    }

    /// <summary>settle could not bring the slideshow back, so it leaves it alone.</summary>
    [Fact]
    public void A_slideshow_is_left_alone()
    {
        var env = With("slideshow", "picture");
        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains($"{Key}: cannot tell the current value: the desktop shows a slideshow", env.Stderr.ToString(), StringComparison.Ordinal);
        AssertUnchanged(env);
    }

    [Fact]
    public void An_unknown_state_is_an_error()
    {
        var env = With("picture", "picture");
        env.Registry.Set(Enabled, new DwordData(2));
        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains($"{Key}: cannot tell the current value: {Enabled} holds 2", env.Stderr.ToString(), StringComparison.Ordinal);

        var silent = With("picture", "picture");
        silent.Desktop.Silent = true;
        Assert.Equal(ExitCodes.Error, silent.Run("check", "u.json"));
    }

    [Fact]
    public void A_PC_without_spotlight_for_the_desktop_cannot_show_it()
    {
        var env = With("picture", "spotlight");
        env.Files.Remove(FakeDesktopBackground.Spotlight);
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains($"{Key}: this PC does not have Windows spotlight for the desktop", env.Stderr.ToString(), StringComparison.Ordinal);
        AssertUnchanged(env);
    }

    [Theory]
    [InlineData("DisableSpotlightCollectionOnDesktop")]
    [InlineData("DisableWindowsSpotlightFeatures")]
    public void A_policy_can_keep_spotlight_away(string name)
    {
        var policy = User(CloudContent, name);
        var spotlight = With("picture", "spotlight");
        spotlight.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Incomplete, spotlight.Run("apply", "u.json"));
        Assert.Contains($"{Key}: a policy keeps \"spotlight\" from taking effect", spotlight.Stderr.ToString(), StringComparison.Ordinal);
        AssertUnchanged(spotlight);

        var color = With("picture", "solidColor");
        color.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Success, color.Run("apply", "u.json"));
    }

    /// <summary>Settings greys the choice out, though the API settle uses would still change it.</summary>
    [Theory]
    [InlineData("NoChangingWallPaper")]
    [InlineData("Wallpaper")]
    public void A_policy_can_freeze_the_background(string name)
    {
        void Set(FakeEnvironment env)
        {
            if (name == "Wallpaper")
                env.Registry.Set(User(Current + @"Policies\System", name), new StringData(@"C:\company.jpg"));
            else
                env.Registry.Set(User(Current + @"Policies\ActiveDesktop", name), new DwordData(1));
        }

        var same = With("picture", "picture");
        Set(same);
        Assert.Equal(ExitCodes.Success, same.Run("apply", "u.json"));

        var other = With("picture", "solidColor");
        Set(other);
        Assert.Equal(ExitCodes.Incomplete, other.Run("apply", "u.json"));
        Assert.Contains($"{Key}: a policy keeps \"solidColor\" from taking effect", other.Stderr.ToString(), StringComparison.Ordinal);
        AssertUnchanged(other);
    }
}
