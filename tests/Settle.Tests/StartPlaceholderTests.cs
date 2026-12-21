using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>ads.startPins, which hides the pins Windows adds for promoted apps that are not installed, against an in-memory registry.</summary>
public class StartPlaceholderTests
{
    const string Key = "windows-user:ads.startPins";
    const string WhatsApp = "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App";
    const string Contoso = "Contoso.Promoted_1a2b3c4d5e6f7!App";
    static readonly string Host = Features.WindowsUser.StartPlaceholders.Host;

    static readonly string Current = PlaceholderCollection.Data().Key;

    /// <summary>Start's host installed and running, its collection as given, and a file with this value.</summary>
    static FakeEnvironment With(bool value, RegistryData? collection)
    {
        var env = new FakeEnvironment();
        env.Packages.Add("Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy");
        env.Programs.Running[Host] = false;
        if (collection is not null)
            env.Registry.Set(PlaceholderCollection.Data(), collection);
        env.Registry.Set(PlaceholderCollection.LocalData(), PlaceholderCollection.Empty);
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "ads": { "startPins": {{(value ? "true" : "false")}} } }
            """;
        return env;
    }

    [Fact]
    public void A_collection_that_names_apps_is_true()
    {
        var env = With(false, PlaceholderCollection.With(WhatsApp, Contoso));
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal($"{Key}: is true; the file wants false.", env.Stderr.ToString().Trim());

        env = With(true, PlaceholderCollection.With(WhatsApp));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Programs.Ended);
    }

    /// <summary>
    /// Windows leaves an empty collection in place of a deleted one, and a new account starts with one. Until Start's host
    /// starts again, there may be none. The copy Start derives for installed apps does not count.
    /// </summary>
    [Fact]
    public void An_empty_or_missing_collection_is_false()
    {
        foreach (var collection in (RegistryData?[])[PlaceholderCollection.Empty, PlaceholderCollection.With(), null])
        {
            var env = With(false, collection);
            env.Registry.Set(PlaceholderCollection.LocalData(), PlaceholderCollection.With(Contoso));
            Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
            Assert.Empty(env.Stderr.ToString());
        }

        var none = With(false, null);
        none.Registry.AddKey(RegistryRoot.CurrentUser, Current);
        Assert.Equal(ExitCodes.Success, none.Run("check", "u.json"));
        Assert.Empty(none.Stderr.ToString());
    }

    /// <summary>The prefix differs between PCs, so settle looks at every collection, and any that names an app counts.</summary>
    [Fact]
    public void Every_collection_counts_whatever_its_prefix()
    {
        const string other = "$de${0b6f3f3e-1111-4c2a-9d8e-7a5b4c3d2e1f}";
        var env = With(false, PlaceholderCollection.Empty);
        env.Registry.Set(PlaceholderCollection.Data(other), PlaceholderCollection.With(Contoso));
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(
            [$@"delete key HKCU\{PlaceholderCollection.Data(other).Key}", $@"delete key HKCU\{Current}"],
            env.Registry.Changes.Order());
    }

    [Theory]
    [InlineData("DWORD")]
    [InlineData("short")]
    [InlineData("not compact binary")]
    [InlineData("another field")]
    public void A_collection_settle_does_not_recognize_is_an_error(string kind)
    {
        var good = PlaceholderCollection.With(WhatsApp).Value;
        RegistryData data = kind switch
        {
            "DWORD" => new DwordData(1),
            "short" => new BinaryData(good[..20]),
            "not compact binary" => new BinaryData([.. good[..16], (byte)'S', (byte)'P', 1, 0, .. good[20..]]),
            _ => new BinaryData([.. good[..20], 0x29, .. good[21..]]),
        };
        var env = With(false, data);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.StartsWith(
            $@"{Key}: cannot tell the current value: HKCU\{Current}\Data holds ",
            env.Stderr.ToString().Trim(),
            StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Programs.Ended);
    }

    /// <summary>Start's host reads the collection when it starts, so settle ends it, and Explorer starts it again.</summary>
    [Fact]
    public void False_deletes_the_collection_and_restarts_Start_s_host_without_a_flag()
    {
        var env = With(false, PlaceholderCollection.With(WhatsApp, Contoso));
        var local = env.Registry.Read(PlaceholderCollection.LocalData());

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "u.json"));
        Assert.Equal([$@"delete key HKCU\{Current}"], env.Registry.Changes);
        Assert.Equal([Host], env.Programs.Ended);
        Assert.EndsWith(@"\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe", Host, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(env.Stderr.ToString());
        Assert.Contains($"{Key}: true -> false", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.Equal(local, env.Registry.Read(PlaceholderCollection.LocalData()));

        // Windows leaves an empty collection once the host starts again.
        env.Registry.Set(PlaceholderCollection.Data(), PlaceholderCollection.Empty);
        env.Registry.Changes.Clear();
        env.Programs.Ended.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Programs.Ended);
    }

    /// <summary>Explorer stops restarting the host after a few ends, and opening Start starts it then, so settle never waits for it.</summary>
    [Fact]
    public void A_host_that_does_not_run_is_left_to_start_with_Start()
    {
        var env = With(false, PlaceholderCollection.With(WhatsApp));
        env.Programs.Running.Clear();

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([$@"delete key HKCU\{Current}"], env.Registry.Changes);
        Assert.Empty(env.Stderr.ToString());
    }

    const string CannotBringBack =
        $"{Key}: is false, and only Windows can bring back Start's pins for apps that are not installed, when it downloads them again, "
        + "so true cannot take effect.";

    [Fact]
    public void True_cannot_take_effect()
    {
        var env = With(true, PlaceholderCollection.Empty);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal(CannotBringBack, env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Programs.Ended);
    }

    /// <summary>Restore keeps the original until Windows downloads the collection again, or the user forgets it.</summary>
    [Fact]
    public void Restore_cannot_bring_the_pins_back()
    {
        var env = With(false, PlaceholderCollection.With(WhatsApp));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        env.Registry.Set(PlaceholderCollection.Data(), PlaceholderCollection.Empty);
        env.Registry.Changes.Clear();
        env.Programs.Ended.Clear();
        env.Stderr.GetStringBuilder().Clear();

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Equal(CannotBringBack, env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Programs.Ended);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));

        env.Registry.Set(PlaceholderCollection.Data(), PlaceholderCollection.With(Contoso));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Without_Start_s_host_false_is_satisfied_and_true_cannot_take_effect()
    {
        var env = With(false, PlaceholderCollection.With(WhatsApp));
        env.Packages.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);

        env = With(true, null);
        env.Packages.Clear();
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal($"{Key}: this PC does not have the feature, so true cannot take effect.", env.Stderr.ToString().Trim());
    }
}
