using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>lockScreen.background and ads.lockScreen, which Windows also copies to a key of the sign-in screen, against an in-memory registry.</summary>
public class LockScreenTests
{
    const string Background = "windows-user:lockScreen.background";
    const string Ads = "windows-user:ads.lockScreen";
    const string Current = @"Software\Microsoft\Windows\CurrentVersion\";
    const string Personalization = @"SOFTWARE\Policies\Microsoft\Windows\Personalization";
    const string CloudContent = @"Software\Policies\Microsoft\Windows\CloudContent";

    internal static readonly RegistryValueName Rotating = User(Current + "ContentDeliveryManager", "RotatingLockScreenEnabled");
    internal static readonly RegistryValueName Slideshow = User(Current + "Lock Screen", "SlideshowEnabled");
    internal static readonly RegistryValueName FoldersSet = User(Current + "Lock Screen", "SlideshowSourceDirectoriesSet");
    internal static readonly RegistryValueName Overlay = User(Current + "ContentDeliveryManager", "RotatingLockScreenOverlayEnabled");
    internal static readonly RegistryValueName OverlayContent = User(Current + "ContentDeliveryManager", "SubscribedContent-338387Enabled");
    internal static readonly RegistryValueName AutoLock = User(@"Control Panel\Desktop", "LockScreenAutoLockActive");
    internal static readonly RegistryValueName LockDelay = User(@"Control Panel\Desktop", "DelayLockInterval");

    internal static RegistryValueName Copy(string sid, string name) => new(
        RegistryRoot.LocalMachine, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI\Creative\{sid}", name);

    static readonly RegistryValueName RotatingCopy = Copy(FakeEnvironment.Sid, "RotatingLockScreenEnabled");
    static readonly RegistryValueName OverlayCopy = Copy(FakeEnvironment.Sid, "RotatingLockScreenOverlayEnabled");

    static RegistryValueName User(string key, string name) => new(RegistryRoot.CurrentUser, key, name);

    /// <summary>A PC with these numbers stored, null meaning absent, whose user has chosen folders for a slideshow before.</summary>
    static FakeEnvironment With(string settings, params (RegistryValueName Name, uint? Data)[] stored)
    {
        var env = new FakeEnvironment();
        env.Registry.Set(FoldersSet, new DwordData(1));
        foreach (var (name, data) in stored)
        {
            if (data is { } number)
                env.Registry.Set(name, new DwordData(number));
        }
        env.Files["u.json"] = $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", {{settings}} }""";
        return env;
    }

    static FakeEnvironment WithBackground(string value, uint? rotating, uint? slideshow) =>
        With($$"""
            "lockScreen": { "background": "{{value}}" }
            """, (Rotating, rotating), (Slideshow, slideshow));

    static FakeEnvironment WithAds(string value, uint? overlay, uint? content) =>
        With($$"""
            "ads": { "lockScreen": {{value}} }
            """, (Overlay, overlay), (OverlayContent, content));

    static uint? Number(FakeEnvironment env, RegistryValueName name) => (env.Registry.Read(name) as DwordData)?.Value;

    [Theory]
    [InlineData("spotlight", 1u, 0u)]
    [InlineData("spotlight", 1u, null)]
    [InlineData("picture", 0u, 0u)]
    [InlineData("picture", 0u, null)]
    [InlineData("slideshow", 0u, 1u)]
    [InlineData("slideshow", 1u, 1u)]
    public void Two_values_decide_the_background(string value, uint? rotating, uint? slideshow)
    {
        var env = WithBackground(value, rotating, slideshow);
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData(null, 0u)]
    [InlineData(null, null)]
    [InlineData(2u, 0u)]
    [InlineData(1u, 2u)]
    public void Other_data_for_the_background_is_an_error(uint? rotating, uint? slideshow)
    {
        var env = WithBackground("picture", rotating, slideshow);
        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains($"{Background}: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData("picture", 1u, 0u, 0u, 0u)]
    [InlineData("spotlight", 0u, 0u, 1u, 0u)]
    [InlineData("slideshow", 1u, 0u, 0u, 1u)]
    [InlineData("picture", 0u, 1u, 0u, 0u)]
    public void Apply_writes_both_values_and_the_copy_and_restore_puts_them_back(
        string value, uint rotatingBefore, uint slideshowBefore, uint rotating, uint slideshow)
    {
        var env = WithBackground(value, rotatingBefore, slideshowBefore);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal((rotating, slideshow, rotating), (Number(env, Rotating), Number(env, Slideshow), Number(env, RotatingCopy)));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal((rotatingBefore, slideshowBefore, rotatingBefore), (Number(env, Rotating), Number(env, Slideshow), Number(env, RotatingCopy)));
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void A_slideshow_also_locks_an_idle_PC_as_choosing_it_in_Settings_does()
    {
        var env = WithBackground("slideshow", 0, 0);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new StringData("1"), env.Registry.Read(AutoLock));
        Assert.Equal(new DwordData(0), env.Registry.Read(LockDelay));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(new StringData("0"), env.Registry.Read(AutoLock));
        Assert.Null(env.Registry.Read(LockDelay));
    }

    [Fact]
    public void Without_a_slideshow_involved_locking_is_left_alone()
    {
        var env = WithBackground("picture", 1, 0);
        env.Registry.Set(LockDelay, new DwordData(5));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Null(env.Registry.Read(AutoLock));
        Assert.Equal(new DwordData(5), env.Registry.Read(LockDelay));
    }

    /// <summary>settle does not choose folders, so the user must have chosen them in Settings once.</summary>
    [Fact]
    public void A_slideshow_needs_folders_the_user_chose()
    {
        var env = WithBackground("slideshow", 0, 0);
        env.Registry.Delete(FoldersSet);
        env.Registry.Changes.Clear();

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains("choose Slideshow in Settings once", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData(CloudContent, "DisableWindowsSpotlightFeatures", 1u, "spotlight")]
    [InlineData(CloudContent, "ConfigureWindowsSpotlight", 2u, "spotlight")]
    [InlineData(Personalization, "NoLockScreenSlideshow", 1u, "slideshow")]
    public void A_policy_can_keep_a_background_from_taking_effect(string key, string name, uint data, string prevented)
    {
        var policy = new RegistryValueName(key == CloudContent ? RegistryRoot.CurrentUser : RegistryRoot.LocalMachine, key, name);
        var env = WithBackground(prevented, 0, 0);
        env.Registry.Set(policy, new DwordData(data));
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains($"{Background}: a policy keeps \"{prevented}\" from taking effect", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);

        var picture = WithBackground("picture", 0, 1);
        picture.Registry.Set(policy, new DwordData(data));
        Assert.Equal(ExitCodes.Success, picture.Run("apply", "u.json"));
        Assert.Equal(0u, Number(picture, Slideshow));
    }

    /// <summary>NoChangingLockScreen keeps the user from changing the background, so the current one counts as forced.</summary>
    [Theory]
    [InlineData("NoChangingLockScreen")]
    [InlineData("NoLockScreen")]
    public void A_policy_can_freeze_the_background(string name)
    {
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, Personalization, name);
        var same = WithBackground("spotlight", 1, 0);
        same.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Success, same.Run("apply", "u.json"));

        var other = WithBackground("picture", 1, 0);
        other.Registry.Set(policy, new DwordData(1));
        Assert.Equal(ExitCodes.Incomplete, other.Run("apply", "u.json"));
        Assert.Contains($"{Background}: a policy keeps \"picture\" from taking effect", other.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(other.Registry.Changes);
    }

    /// <summary>The policy's picture shows instead of Windows spotlight and a slideshow.</summary>
    [Fact]
    public void A_policy_s_picture_keeps_other_backgrounds_and_ads_away()
    {
        var image = new RegistryValueName(RegistryRoot.LocalMachine, Personalization, "LockScreenImage");
        foreach (var value in (string[])["spotlight", "slideshow"])
        {
            var env = WithBackground(value, 0, 0);
            env.Registry.Set(image, new StringData(@"C:\lock.jpg"));
            Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
            Assert.Contains($"{Background}: a policy keeps \"{value}\" from taking effect", env.Stderr.ToString(), StringComparison.Ordinal);
        }
        var ads = WithAds("false", 1, 1);
        ads.Registry.Set(image, new StringData(@"C:\lock.jpg"));
        Assert.Equal(ExitCodes.Success, ads.Run("apply", "u.json"));
        Assert.Empty(ads.Registry.Changes);
    }

    [Theory]
    [InlineData("false", 1u, null, 0u, 1u)]
    [InlineData("false", 1u, 1u, 0u, 1u)]
    [InlineData("true", 0u, 0u, 1u, 0u)]
    public void Apply_turns_the_ads_and_their_copy_and_restore_turns_them_back(string value, uint overlay, uint? content, uint applied, uint restored)
    {
        var env = WithAds(value, overlay, content);
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        env.Stderr.GetStringBuilder().Clear();

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal((applied, applied, applied), (Number(env, Overlay), Number(env, OverlayContent), Number(env, OverlayCopy)));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal((restored, restored, restored), (Number(env, Overlay), Number(env, OverlayContent), Number(env, OverlayCopy)));
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, 0u)]
    [InlineData(0u, 1u)]
    [InlineData(1u, 0u)]
    [InlineData(2u, 2u)]
    public void Other_data_for_the_ads_is_an_error(uint? overlay, uint? content)
    {
        var env = WithAds("false", overlay, content);
        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains($"{Ads}: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData(CloudContent, "DisableWindowsSpotlightFeatures", 1u)]
    [InlineData(CloudContent, "ConfigureWindowsSpotlight", 2u)]
    [InlineData(Personalization, "LockScreenOverlaysDisabled", 1u)]
    [InlineData(Personalization, "NoLockScreen", 1u)]
    public void A_policy_can_force_the_ads_off(string key, string name, uint data)
    {
        var policy = new RegistryValueName(key == CloudContent ? RegistryRoot.CurrentUser : RegistryRoot.LocalMachine, key, name);
        var off = WithAds("false", 1, 1);
        off.Registry.Set(policy, new DwordData(data));
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.Registry.Changes);

        var on = WithAds("true", 0, 0);
        on.Registry.Set(policy, new DwordData(data));
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains($"{Ads}: a policy keeps true from taking effect", on.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Windows spotlight brings the ads with it, and Settings offers no switch for them then.</summary>
    [Fact]
    public void Spotlight_without_its_ads_is_an_invalid_file()
    {
        var env = With("\"lockScreen\": { \"background\": \"spotlight\" }, \"ads\": { \"lockScreen\": false }", (Rotating, 0), (Slideshow, 0), (Overlay, 1));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains("Windows spotlight", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }
}
