using Settle.Results;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Chrome's profile.extensions.googleDocsOffline, against in-memory files and registry. settle leaves adding an extension to the
/// user, and removes one through Chrome's UI, only with --allow-uia.
/// </summary>
public class ExtensionTests
{
    const string Key = "chrome:profile.extensions.googleDocsOffline";
    const string Id = "ghbmnnjooekpmoecnnnilnnbdlolhkhi";

    static readonly ChromiumTests.Browser Chrome = ChromiumTests.Named("chrome");
    static string SecurePreferences(string profile = "Default") => $@"{Chrome.UserData}\{profile}\Secure Preferences";

    // What Chrome stores, shortened.
    const string ByDefault = """{"location":6,"was_installed_by_default":true}""";
    const string FromTheWebStore = """{"location":1,"was_installed_by_default":false}""";
    const string TurnedOff = """{"disable_reasons":[1],"location":6}""";
    const string ForcedByPolicy = """{"location":7}""";
    const string Removed = "{}";
    const string OnlyBookkeeping = """{"ack_external":true,"lastpingday":"13443004800676839"}""";

    /// <summary>Chrome with this stored for the extension, or nothing if null, and a file that asks for a value.</summary>
    static FakeEnvironment With(string value, string? entry, string profile = "Default")
    {
        var env = ChromiumTests.With(Chrome, "true", """{"enable_do_not_track":false}""", profile);
        var settings = entry is null ? "{}" : $$"""{"{{Id}}":{{entry}}}""";
        env.Files[SecurePreferences(profile)] = $$$"""{"extensions":{"settings":{{{settings}}}}}""";
        env.Files["m.json"] = $$$"""
            { "$schema": "{{{Chrome.Schema}}}", "profile": { "extensions": { "googleDocsOffline": {{{value}}} } } }
            """;
        return env;
    }

    const string RemoveSteps = "Extensions > Manage extensions > Google Docs Offline > Details > Remove extension (chrome://extensions/?id=" + Id + ").";

    static string Step(bool value, string profile = "Default")
    {
        var target = $"in the profile \"Person 1\" (folder {profile}): ";
        return value
            ? $"{Key}: settle cannot change this to true, so do it by hand, {target}"
                + $"Chrome Web Store > Google Docs Offline > Add to Chrome (https://chromewebstore.google.com/detail/google-docs-offline/{Id})."
            : $"{Key}: settle can change this to false only through the UI. Add --allow-uia to allow that, or do it by hand, {target}{RemoveSteps}";
    }

    [Theory]
    [InlineData(ByDefault, true)]
    [InlineData(FromTheWebStore, true)]
    [InlineData(TurnedOff, true)]
    [InlineData(ForcedByPolicy, true)]
    [InlineData(Removed, false)]
    [InlineData(OnlyBookkeeping, false)]
    [InlineData(null, false)]
    public void Check_tells_whether_the_extension_is_installed(string? entry, bool installed)
    {
        Assert.Equal(ExitCodes.Success, With(installed ? "true" : "false", entry).Run("check", "m.json"));
    }

    [Fact]
    public void Check_reports_drift_like_any_setting()
    {
        var env = With("false", ByDefault);

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        Assert.Equal($"{Key}: is true; the file wants false.", env.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData("\"on\"")]
    [InlineData("""{"path":"extension"}""")]
    [InlineData("""{"location":"6"}""")]
    public void An_entry_settle_does_not_understand_is_an_error(string entry)
    {
        var env = With("false", entry);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Equal(
            $"{Key}: cannot tell the current value: extensions.settings.{Id} in {SecurePreferences()} "
            + "is not an entry settle understands.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Extensions_stored_in_another_shape_are_an_error()
    {
        var env = With("false", null);
        env.Files[SecurePreferences()] = """{"extensions":{"settings":[]}}""";

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Contains("does not hold its extensions where settle expects them", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_profile_without_extensions_does_not_have_it()
    {
        var env = With("false", null);
        env.Files[SecurePreferences()] = "{}";

        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
    }

    [Theory]
    [InlineData(ByDefault, false)]
    [InlineData(Removed, true)]
    public void Apply_changes_nothing_and_lists_the_steps_for_the_files_value(string entry, bool value)
    {
        var env = With(value ? "true" : "false", entry);
        var before = new Dictionary<string, string>(env.Files);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Equal(Step(value), env.Stderr.ToString().Trim());
        Assert.Empty(env.Stdout.ToString());
        Assert.Equal(before, env.Files); // no state file: settle changed nothing, so it has nothing to restore
    }

    [Fact]
    public void The_steps_name_the_profile_they_are_for()
    {
        var env = With("false", ByDefault, "Profile 2");

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Equal(Step(false, "Profile 2"), env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Apply_is_silent_once_the_user_has_followed_the_steps()
    {
        var env = With("false", ByDefault);
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        env.ClearOutput();

        env.Files[SecurePreferences()] = env.Files[SecurePreferences()].Replace(ByDefault, Removed, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Apply_does_not_need_the_browser_closed_to_list_steps()
    {
        var env = With("false", ByDefault);
        env.HeldElsewhere.Add(Chrome.Lockfile);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Equal(Step(false), env.Stderr.ToString().Trim());
    }

    [Fact]
    public void The_other_settings_are_still_applied()
    {
        var env = With("false", ByDefault);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "-v", "m.json", "b.json"));
        Assert.Equal("""{"enable_do_not_track":true}""", env.Files[Chrome.Preferences()]);
        Assert.Equal(Step(false), env.Stderr.ToString().Trim());
        Assert.Contains("chrome:profile.doNotTrack: false -> true", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("googleDocsOffline", env.Files[Chrome.State()], StringComparison.Ordinal);
    }

    [Fact]
    public void Restore_has_nothing_to_restore()
    {
        var env = With("false", ByDefault);
        env.Run("apply", "m.json");
        env.ClearOutput();

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Empty(env.Stderr.ToString());
        Assert.Equal(ExitCodes.Error, env.Run("restore", "--force", Key));
        Assert.Equal($"{Key}: settle has no original value to restore.", env.Stderr.ToString().Trim());
    }

    const string Program = @"C:\Program Files\Google\Chrome\Application\chrome.exe";

    /// <summary>As <see cref="With"/>, where Chrome's UI can remove the extension.</summary>
    static FakeEnvironment Removable(string entry = ByDefault, string profile = "Default")
    {
        var env = With("false", entry, profile);
        env.Registry.Set(AppPath(RegistryRoot.LocalMachine), new StringData(Program));
        env.ChromiumUi.OnRemove = () => env.Files[SecurePreferences(profile)] =
            env.Files[SecurePreferences(profile)].Replace(entry, Removed, StringComparison.Ordinal);
        return env;
    }

    static RegistryValueName AppPath(RegistryRoot root) =>
        new(root, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe", "");

    static string Removal(string profile = "Default", string program = Program) =>
        $"{program} [{profile}] chrome://extensions/?id={Id} remove-extension";

    [Theory]
    [InlineData(ByDefault, "Default")]
    [InlineData(FromTheWebStore, "Profile 2")]
    [InlineData(TurnedOff, "Default")]
    public void With_the_flag_apply_removes_it_through_the_UI(string entry, string profile)
    {
        var env = Removable(entry, profile);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "--allow-uia", "m.json"));
        Assert.Equal([Removal(profile)], env.ChromiumUi.Removals);
        Assert.Empty(env.Stderr.ToString());
        Assert.Contains($"{Key}: true -> false", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(Chrome.State(profile)));
    }

    [Fact]
    public void A_Chrome_installed_for_this_user_is_the_one_opened()
    {
        const string own = @"C:\Users\alice\AppData\Local\Google\Chrome\Application\chrome.exe";
        var env = Removable();
        env.Registry.Set(AppPath(RegistryRoot.CurrentUser), new StringData(own));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Equal([Removal(program: own)], env.ChromiumUi.Removals);
    }

    [Fact]
    public void Adding_it_stays_manual_with_the_flag()
    {
        var env = With("true", Removed);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Equal(Step(true), env.Stderr.ToString().Trim());
    }

    /// <summary>Chrome must be closed for the edits to its files, and free to start for the UI.</summary>
    [Fact]
    public void The_files_are_edited_first_and_then_Chrome_may_start()
    {
        var env = Removable();
        var remove = env.ChromiumUi.OnRemove!;
        env.OnFileWrite = path =>
        {
            if (path == Chrome.Preferences())
                Assert.Contains(Chrome.Lockfile, env.Held);
        };
        env.ChromiumUi.OnRemove = () =>
        {
            Assert.Empty(env.Held);
            Assert.Equal("""{"enable_do_not_track":true}""", env.Files[Chrome.Preferences()]);
            remove();
        };

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "m.json", "b.json"));
        Assert.Single(env.ChromiumUi.Removals);
    }

    /// <summary>A running Chrome saves a file by replacing it, so each can be gone or incomplete for a moment.</summary>
    [Fact]
    public void While_Chrome_saves_its_files_the_extension_is_not_gone_yet()
    {
        var env = Removable(profile: "Profile 2");
        env.Files[Chrome.Preferences()] = "{}";
        env.Files[SecurePreferences()] = "{}"; // another profile, without the extension
        var remove = env.ChromiumUi.OnRemove!;
        env.ChromiumUi.OnRemove = () =>
        {
            foreach (var file in new[] { Chrome.LocalState, Chrome.Preferences("Profile 2"), SecurePreferences("Profile 2") })
            {
                var text = env.Files[file];
                env.Files.Remove(file);
                Assert.False(env.ChromiumUi.Removed!());
                env.Files[file] = "{";
                Assert.False(env.ChromiumUi.Removed!());
                env.Files[file] = text;
            }
            remove();
        };

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void A_failure_names_the_profile_even_while_Chrome_saves_its_files()
    {
        var env = Removable();
        env.ChromiumUi.OnRemove = () =>
        {
            env.Files[Chrome.LocalState] = "{";
            throw new UiException("Chrome did not ask");
        };

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Contains("because Chrome did not ask. Do it by hand, in the profile \"Person 1\" (folder Default): ", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_running_Chrome_stops_everything()
    {
        var env = Removable();
        env.HeldElsewhere.Add(Chrome.Lockfile);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Contains("Chrome is running, so settle changed nothing.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.ChromiumUi.Removals);
        Assert.False(env.Files.ContainsKey(Chrome.State()));
    }

    [Fact]
    public void When_the_UI_fails_apply_says_why_and_lists_the_steps()
    {
        var env = Removable();
        env.ChromiumUi.OnRemove = null;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Equal(
            $"{Key}: settle could not change this to false, because Chrome did not show the extension. "
            + $"Do it by hand, in the profile \"Person 1\" (folder Default): {RemoveSteps}",
            env.Stderr.ToString().Trim());

        env.ClearOutput();
        Assert.Equal(ExitCodes.Success, env.Run("restore")); // still there, so nothing to put back
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Without_a_registered_program_apply_lists_the_steps()
    {
        var env = Removable();
        env.Registry.Delete(AppPath(RegistryRoot.LocalMachine));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Contains("because Windows does not know where Chrome is. Do it by hand", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void In_a_signed_in_profile_removing_it_also_needs_allow_sync()
    {
        var env = Removable();
        env.Files[Chrome.Preferences()] = """{"account_info":[{}]}""";

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Contains("Add --allow-sync to allow that.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.ChromiumUi.Removals);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "--allow-sync", "m.json"));
        Assert.Single(env.ChromiumUi.Removals);
    }

    [Fact]
    public void Restore_after_a_removal_lists_the_steps_to_add_it_again()
    {
        var env = Removable();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "m.json"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore", "--allow-uia"));
        Assert.Equal(Step(true), env.Stderr.ToString().Trim());
        Assert.True(env.Files.ContainsKey(Chrome.State()));
    }

    /// <summary>For when settle can make a change but not undo it, as with an extension it removed.</summary>
    [Fact]
    public void Restore_lists_the_steps_and_keeps_the_entry_until_they_are_done()
    {
        var env = With("false", Removed);
        string Section(string value) => $$$"""{ "$schema": "{{{Chrome.Schema}}}", "profile": { "extensions": { "googleDocsOffline": {{{value}}} } } }""";
        env.Files[Chrome.State()] = $$"""{ "original": {{Section("true")}}, "applied": {{Section("false")}} }""";

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Equal(Step(true), env.Stderr.ToString().Trim());
        Assert.True(env.Files.ContainsKey(Chrome.State()));

        env.Files[SecurePreferences()] = env.Files[SecurePreferences()].Replace(Removed, FromTheWebStore, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.False(env.Files.ContainsKey(Chrome.State()));
    }

    [Fact]
    public void A_policy_that_installs_it_is_a_conflict_not_a_step()
    {
        const string conflict = "a policy keeps false from taking effect (ExtensionInstallForcelist or ExtensionSettings installs the extension).";
        var env = With("false", ForcedByPolicy);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Equal($"{Key}: {conflict}", env.Stderr.ToString().Trim());

        env.ClearOutput();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "--skip-policy-controlled", "m.json"));
        Assert.Equal($"{Key}: skipped: {conflict}", env.Stdout.ToString().Trim());
    }

    [Fact]
    public void Without_Chrome_only_false_is_satisfied()
    {
        var version = new RegistryValueName(RegistryRoot.LocalMachine, $@"SOFTWARE\WOW6432Node\{Chrome.ClientKey}", "pv");
        foreach (var (value, exitCode) in new[] { ("false", ExitCodes.Success), ("true", ExitCodes.Incomplete) })
        {
            var env = With(value, null);
            env.Registry.Delete(version);
            Assert.Equal(exitCode, env.Run("apply", "m.json"));
            Assert.DoesNotContain("by hand", env.Stderr.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>The steps come from the schemas in the binary, so this also fails if those are missing or out of step.</summary>
    [Fact]
    public void Every_setting_has_steps_in_the_binary()
    {
        foreach (var setting in Catalog.All)
        {
            foreach (var value in setting.Type == SettingType.Boolean ? (Value[])[BoolValue.True, BoolValue.False] : [new TextValue("x")])
                Assert.NotEmpty(ManualSteps.For(setting, value).Steps);
        }
    }
}
