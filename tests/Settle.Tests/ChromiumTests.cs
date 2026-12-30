using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>Browser preferences, through profile.doNotTrack, against in-memory files and registry.</summary>
public class ChromiumTests
{
    /// <summary>What differs between the browsers.</summary>
    internal sealed record Browser(string Type, string Name, string UserData, string ClientKey, string PolicyKey)
    {
        public string LocalState => $@"{UserData}\Local State";
        public string Lockfile => $@"{UserData}\lockfile";
        public string Preferences(string profile = "Default") => $@"{UserData}\{profile}\Preferences";
        public string State(string profile = "Default") => $@"{FakeEnvironment.UserStateFolder}\{Type}.{profile}.state.json";
        public string Schema => $"https://settle-tool.github.io/schemas/{Type}/v1.json";
    }

    internal static readonly Browser Edge = new(
        "edge",
        "Edge",
        FakeEnvironment.LocalAppData + @"\Microsoft\Edge\User Data",
        @"Microsoft\EdgeUpdate\Clients\{56EB18F8-B008-4CBD-B6D2-8C97FE7E9062}",
        @"SOFTWARE\Policies\Microsoft\Edge");

    internal static readonly Browser Chrome = new(
        "chrome",
        "Chrome",
        FakeEnvironment.LocalAppData + @"\Google\Chrome\User Data",
        @"Google\Update\Clients\{8A69D345-D564-463c-AFF1-A69D9E530F96}",
        @"SOFTWARE\Policies\Google\Chrome");

    internal static Browser Named(string type) => new[] { Edge, Chrome }.Single(b => b.Type == type);

    public static TheoryData<string> Browsers => ["edge", "chrome"];

    /// <summary>An installed browser whose last-used profile holds these preferences, and a file asking for doNotTrack.</summary>
    internal static FakeEnvironment With(Browser browser, string value, string? preferences, string lastUsed = "Default")
    {
        var env = new FakeEnvironment();
        Install(env, browser);
        env.Files[browser.LocalState] = $$$"""{"profile":{"info_cache":{"{{{lastUsed}}}":{"name":"Person 1"}},"last_used":"{{{lastUsed}}}"}}""";
        if (preferences is not null)
            env.Files[browser.Preferences(lastUsed)] = preferences;
        Ask(env, browser, value);
        return env;
    }

    internal static void Install(FakeEnvironment env, Browser browser) =>
        env.Registry.Set(new(RegistryRoot.LocalMachine, $@"SOFTWARE\WOW6432Node\{browser.ClientKey}", "pv"), new StringData("159.0.0.0"));

    static void Ask(FakeEnvironment env, Browser browser, string value) =>
        env.Files["b.json"] = $$$"""{ "$schema": "{{{browser.Schema}}}", "profile": { "doNotTrack": {{{value}}} } }""";

    const string SignedIn = "\"account_info\":[{}]";

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Apply_changes_one_preference_and_nothing_else(string type)
    {
        var b = Named(type);
        var env = With(b, "true", """{"a":1.0,"enable_do_not_track":false,"z":"\u003C"}""");
        var localState = env.Files[b.LocalState];

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"a":1.0,"enable_do_not_track":true,"z":"\u003C"}""", env.Files[b.Preferences()]);
        Assert.Equal(localState, env.Files[b.LocalState]);
        Assert.Empty(env.Stdout.ToString());
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void An_absent_preference_is_off(string type)
    {
        var b = Named(type);

        var off = With(b, "false", "{}");
        Assert.Equal(ExitCodes.Success, off.Run("apply", "b.json"));
        Assert.Equal("{}", off.Files[b.Preferences()]);

        var on = With(b, "true", "{}");
        Assert.Equal(ExitCodes.Incomplete, on.Run("check", "b.json"));
        Assert.Equal($"{type}:profile.doNotTrack: is false; the file wants true.", on.Stderr.ToString().Trim());
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Restore_returns_the_exact_text(string type)
    {
        var b = Named(type);
        const string original = """{"a":1,"z":2}""";
        var env = With(b, "true", original);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(original, env.Files[b.Preferences()]);
        Assert.False(env.Files.ContainsKey(b.State()));
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_preference_that_is_not_a_boolean_is_an_error(string type)
    {
        var b = Named(type);
        var env = With(b, "true", """{"enable_do_not_track":1}""");

        Assert.Equal(ExitCodes.Error, env.Run("apply", "b.json"));
        Assert.Equal(
            $"{type}:profile.doNotTrack: cannot tell the current value: enable_do_not_track in {b.Preferences()} is 1; expected true or false.",
            env.Stderr.ToString().Trim());
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Unreadable_preferences_are_an_error(string type)
    {
        var b = Named(type);
        var env = With(b, "true", "{");

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Contains($"{b.Preferences()} is not valid JSON", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    // The browser must be closed to change anything.

    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_running_browser_stops_the_run_before_any_write(string type)
    {
        var b = Named(type);
        var env = With(b, "true", "{}");
        env.HeldElsewhere.Add(b.Lockfile);
        env.Registry.AddKey(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\ShellHWDetection");
        env.Files["u.json"] = """{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": false }""";

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json", "b.json"));
        Assert.StartsWith($"{b.Name} is running, so settle changed nothing. Close it", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal("{}", env.Files[b.Preferences()]);
        Assert.False(env.Files.ContainsKey(b.State()));
        Assert.Empty(env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
        Assert.Empty(env.Held);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_running_browser_does_not_matter_when_nothing_would_change(string type)
    {
        var b = Named(type);
        var env = With(b, "true", """{"enable_do_not_track":true}""");
        env.HeldElsewhere.Add(b.Lockfile);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void The_browser_cannot_start_while_settle_writes(string type)
    {
        var b = Named(type);
        var env = With(b, "true", "{}");
        var held = new List<bool>();
        env.OnFileWrite = _ => held.Add(env.Held.Contains(b.Lockfile));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal([true, true], held); // the state file, then the preferences
        Assert.Empty(env.Held);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_running_browser_stops_restore_before_any_write(string type)
    {
        var b = Named(type);
        var env = With(b, "true", "{}");
        env.Run("apply", "b.json");
        var applied = env.Files[b.Preferences()];
        env.HeldElsewhere.Add(b.Lockfile);

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.StartsWith($"{b.Name} is running, so settle changed nothing.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(applied, env.Files[b.Preferences()]);
        Assert.True(env.Files.ContainsKey(b.State()));
    }

    // The last-used profile is the one configured.

    [Theory]
    [MemberData(nameof(Browsers))]
    public void The_last_used_profile_is_configured_and_has_its_own_state(string type)
    {
        var b = Named(type);
        var env = With(b, "true", "{}", lastUsed: "Profile 2");
        env.Files[b.Preferences()] = "{}";

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"enable_do_not_track":true}""", env.Files[b.Preferences("Profile 2")]);
        Assert.Equal("{}", env.Files[b.Preferences()]);
        Assert.Equal(
            $$"""
            {
              "original": {
                "$schema": "{{b.Schema}}"
              },
              "applied": {
                "$schema": "{{b.Schema}}",
                "profile": {
                  "doNotTrack": true
                }
              }
            }

            """.ReplaceLineEndings("\n"),
            env.Files[b.State("Profile 2")]);
        Assert.False(env.Files.ContainsKey(b.State()));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Restore_acts_on_the_last_used_profile_only(string type)
    {
        var b = Named(type);
        var env = With(b, "true", "{}");
        env.Run("apply", "b.json");
        env.Files[b.LocalState] = """{"profile":{"last_used":"Profile 2"}}""";
        env.Files[b.Preferences("Profile 2")] = "{}";

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.True(env.Files.ContainsKey(b.State()));
        Assert.Equal(ExitCodes.Error, env.Run("forget", $"{type}:profile.doNotTrack"));

        env.Files[b.LocalState] = """{"profile":{"last_used":"Default"}}""";
        Assert.Equal(ExitCodes.Success, env.Run("forget", $"{type}:profile.doNotTrack"));
        Assert.False(env.Files.ContainsKey(b.State()));
    }

    /// <summary>As the browsers do.</summary>
    [Theory]
    [InlineData("edge", "{}")]
    [InlineData("chrome", "{}")]
    [InlineData("edge", """{"profile":{"last_used":""}}""")]
    [InlineData("chrome", """{"profile":{"last_used":""}}""")]
    [InlineData("edge", """{"profile":{"last_used":"System Profile"}}""")]
    [InlineData("chrome", """{"profile":{"last_used":"System Profile"}}""")]
    public void The_default_profile_is_used_when_none_was_last_used(string type, string localState)
    {
        var b = Named(type);
        var env = With(b, "true", "{}");
        env.Files[b.LocalState] = localState;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"enable_do_not_track":true}""", env.Files[b.Preferences()]);
    }

    [Theory]
    [InlineData("edge", """{"profile":{"last_used":"..\\\\x"}}""")]
    [InlineData("chrome", """{"profile":{"last_used":"..\\\\x"}}""")]
    [InlineData("edge", """{"profile":{"last_used":7}}""")]
    [InlineData("chrome", """{"profile":{"last_used":7}}""")]
    [InlineData("edge", "[")]
    [InlineData("chrome", "[")]
    public void An_unusable_last_used_profile_is_an_error(string type, string localState)
    {
        var b = Named(type);
        var env = With(b, "true", "{}");
        env.Files[b.LocalState] = localState;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "b.json"));
        Assert.Contains(b.LocalState, env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal("{}", env.Files[b.Preferences()]);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Verbose_names_the_profile(string type)
    {
        var b = Named(type);
        var env = With(b, "true", "{}", lastUsed: "Profile 2");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "b.json"));
        Assert.Equal(
            $"{type}: configures the profile \"Person 1\" (folder Profile 2).\n{type}:profile.doNotTrack: false -> true",
            env.Stdout.ToString().ReplaceLineEndings("\n").Trim());
        env.ClearOutput();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "b.json"));
        Assert.Empty(env.Stdout.ToString());
    }

    // Browsers that are missing, never used, or keep their profiles elsewhere.

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Without_the_browser_only_off_is_satisfied(string type)
    {
        var b = Named(type);
        var env = new FakeEnvironment();
        // Edge's updater leaves a per-user key without a version where Edge is installed for the machine.
        env.Registry.AddKey(RegistryRoot.CurrentUser, $@"Software\{b.ClientKey}");
        Ask(env, b, "false");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));

        Ask(env, b, "true");
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Contains("does not have the feature", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_browser_installed_for_one_user_counts(string type)
    {
        var b = Named(type);
        var env = new FakeEnvironment();
        env.Registry.Set(new(RegistryRoot.CurrentUser, $@"Software\{b.ClientKey}", "pv"), new StringData("159.0.0.0"));
        env.Files[b.Preferences()] = "{}";
        Ask(env, b, "true");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
    }

    [Theory]
    [InlineData("edge", "check", "true")]
    [InlineData("chrome", "check", "true")]
    [InlineData("edge", "apply", "true")]
    [InlineData("chrome", "apply", "true")]
    [InlineData("edge", "apply", "false")]
    [InlineData("chrome", "apply", "false")]
    public void A_browser_that_never_ran_must_be_opened_once(string type, string command, string value)
    {
        var b = Named(type);
        var env = new FakeEnvironment();
        Install(env, b);
        Ask(env, b, value);

        Assert.Equal(ExitCodes.Incomplete, env.Run(command, "b.json"));
        Assert.Equal(
            $"{b.Name} has no profile on this account yet. Open and close {b.Name} once, then run settle again.",
            env.Stderr.ToString().Trim());
        Assert.False(env.Files.ContainsKey(b.Preferences()));
    }

    [Theory]
    [InlineData("edge", RegistryRoot.LocalMachine)]
    [InlineData("chrome", RegistryRoot.LocalMachine)]
    [InlineData("edge", RegistryRoot.CurrentUser)]
    [InlineData("chrome", RegistryRoot.CurrentUser)]
    internal void Profiles_moved_by_policy_are_an_error(string type, RegistryRoot root)
    {
        var b = Named(type);
        var env = With(b, "true", "{}");
        env.Registry.Set(new(root, b.PolicyKey, "UserDataDir"), new StringData(@"D:\Profiles"));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "b.json"));
        Assert.Contains("UserDataDir", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal("{}", env.Files[b.Preferences()]);

        env.ClearOutput();
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Empty(env.Stderr.ToString());
    }

    // Sync.

    [Theory]
    [MemberData(nameof(Browsers))]
    public void An_account_value_wins_while_signed_in(string type)
    {
        var b = Named(type);
        var env = With(b, "true", $$$"""{"account_values":{"enable_do_not_track":true},"enable_do_not_track":false,{{{SignedIn}}}}""");

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void A_leftover_account_value_does_not_count_when_signed_out(string type)
    {
        var b = Named(type);
        var env = With(b, "true", """{"account_values":{"enable_do_not_track":true},"enable_do_not_track":false,"account_info":[]}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(
            """{"account_values":{"enable_do_not_track":true},"enable_do_not_track":true,"account_info":[]}""",
            env.Files[b.Preferences()]);
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void Changing_a_synced_value_needs_allow_sync(string type)
    {
        var b = Named(type);
        var preferences = $$$"""{"account_values":{"enable_do_not_track":false},{{{SignedIn}}}}""";
        var env = With(b, "true", preferences);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            $"{type}:profile.doNotTrack: this setting syncs, so changing it may change it on your other devices too. "
            + "Add --allow-sync to allow that.",
            env.Stderr.ToString().Trim());
        Assert.Equal(preferences, env.Files[b.Preferences()]);
        Assert.False(env.Files.ContainsKey(b.State()));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public void With_allow_sync_the_account_value_changes_and_restores(string type)
    {
        var b = Named(type);
        var preferences = $$$"""{"account_values":{"enable_do_not_track":false},{{{SignedIn}}}}""";
        var env = With(b, "true", preferences);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-sync", "b.json"));
        Assert.Equal(
            $$$"""{"account_values":{"enable_do_not_track":true},{{{SignedIn}}}}""",
            env.Files[b.Preferences()]);

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Contains("--allow-sync", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(b.State()));

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-sync"));
        Assert.Equal(preferences, env.Files[b.Preferences()]);
        Assert.False(env.Files.ContainsKey(b.State()));
    }

    /// <summary>The browser would fetch a deleted account value from the server again.</summary>
    [Theory]
    [MemberData(nameof(Browsers))]
    public void Restoring_absent_over_an_account_value_writes_the_default(string type)
    {
        var b = Named(type);
        var env = With(b, "true", "{}");
        env.Run("apply", "b.json");
        env.Files[b.Preferences()] = $$$"""{"account_values":{"enable_do_not_track":true},"enable_do_not_track":true,{{{SignedIn}}}}""";

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-sync"));
        Assert.Equal(
            $$$"""{"account_values":{"enable_do_not_track":false},"enable_do_not_track":true,{{{SignedIn}}}}""",
            env.Files[b.Preferences()]);
    }

    const string EdgeProgram = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
    const string EdgeSteps = "Settings > Privacy, search, and services > Privacy > Send \"Do Not Track\" requests (edge://settings/privacy/privacy).";
    const string InProfile = "in the profile \"Person 1\" (folder Default)";

    /// <summary>A profile that syncs its settings, so Edge takes the server's value at each launch, and a switch in Edge that works.</summary>
    static FakeEnvironment SyncingEdge(string value, string preferences)
    {
        var env = With(Edge, value, preferences);
        env.Registry.Set(
            new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe", ""), new StringData(EdgeProgram));
        env.ChromiumUi.OnSetSynced = (_, on) =>
        {
            Assert.Empty(env.Held); // or Edge could not start
            env.Files[Edge.Preferences()] = on ? SyncedOn : SyncedOff;
        };
        return env;
    }

    const string SyncedOn = "{\"enable_do_not_track\":true," + SignedIn + "}";
    const string SyncedOff = "{\"enable_do_not_track\":false," + SignedIn + "}";

    static string Switch(string value) => $"{EdgeProgram} [Default] edge://settings/privacy/privacy Send \"Do Not Track\" requests {value}";

    /// <summary>An edit to the file alone would not last, because Edge takes the server's value at each launch.</summary>
    [Theory]
    [InlineData("{{{SignedIn}}}")]
    [InlineData("\"sync\":{\"keep_everything_synced\":true,\"preferences\":true},{{{SignedIn}}}")]
    [InlineData("\"sync\":{\"keep_everything_synced\":false,\"preferences\":true},{{{SignedIn}}}")]
    [InlineData("\"sync\":{\"preferences\":false},{{{SignedIn}}}")]
    public void While_Edge_syncs_settings_it_changes_through_the_UI(string members)
    {
        var env = SyncingEdge("true", $"{{{members.Replace("{{{SignedIn}}}", SignedIn, StringComparison.Ordinal)}}}");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "--allow-uia", "--allow-sync", "b.json"));
        Assert.Equal([Switch("on")], env.ChromiumUi.Switches);
        Assert.Contains("edge:profile.doNotTrack: false -> true", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Stderr.ToString());
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
    }

    [Theory]
    [InlineData("settle can change this to true only through the UI, and it may change on your other devices too, because it syncs. Add --allow-uia and --allow-sync to allow that, or do it by hand, " + InProfile + ": " + EdgeSteps)]
    [InlineData("settle can change this to true only through the UI. Add --allow-uia to allow that, or do it by hand, " + InProfile + ": " + EdgeSteps, "--allow-sync")]
    [InlineData("this setting syncs, so changing it may change it on your other devices too. Add --allow-sync to allow that.", "--allow-uia")]
    public void While_Edge_syncs_settings_both_flags_are_needed(string message, params string[] flags)
    {
        var env = SyncingEdge("true", SyncedOff);

        Assert.Equal(ExitCodes.Incomplete, env.Run(["apply", .. flags, "b.json"]));
        Assert.Equal($"edge:profile.doNotTrack: {message}", env.Stderr.ToString().Trim());
        Assert.Equal(SyncedOff, env.Files[Edge.Preferences()]);
        Assert.Empty(env.ChromiumUi.Switches);
        Assert.False(env.Files.ContainsKey(Edge.State()));
    }

    /// <summary>The edit shows when sync has started, so it is made like any other: only while Edge cannot start.</summary>
    [Fact]
    public void The_wanted_value_is_in_the_file_before_Edge_starts()
    {
        var env = SyncingEdge("true", SyncedOff);
        env.OnFileWrite = path =>
        {
            if (path == Edge.Preferences())
                Assert.Contains(Edge.Lockfile, env.Held);
        };
        var set = env.ChromiumUi.OnSetSynced!;
        env.ChromiumUi.OnSetSynced = (label, on) =>
        {
            Assert.Equal(SyncedOn, env.Files[Edge.Preferences()]);
            set(label, on);
        };

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "--allow-sync", "b.json"));
        Assert.Single(env.ChromiumUi.Switches);
    }

    [Fact]
    public void An_Edge_that_starts_meanwhile_is_left_alone()
    {
        var env = SyncingEdge("true", SyncedOff);
        env.OnFileWrite = _ => env.HeldElsewhere.Add(Edge.Lockfile); // the state file, after settle made sure that Edge was closed

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "--allow-sync", "b.json"));
        Assert.Equal(
            $"edge:profile.doNotTrack: settle could not change this to true, because Edge started meanwhile. Do it by hand, {InProfile}: {EdgeSteps}",
            env.Stderr.ToString().Trim());
        Assert.Equal(SyncedOff, env.Files[Edge.Preferences()]);
        Assert.Empty(env.ChromiumUi.Switches);
    }

    [Fact]
    public void When_Edge_does_not_keep_the_value_apply_says_so_and_lists_the_steps()
    {
        var env = SyncingEdge("true", SyncedOff);
        env.ChromiumUi.OnSetSynced = (_, _) => env.Files[Edge.Preferences()] = SyncedOff;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "--allow-sync", "b.json"));
        Assert.Equal(
            $"edge:profile.doNotTrack: settle could not change this to true, because Edge did not keep the value. Do it by hand, {InProfile}: {EdgeSteps}",
            env.Stderr.ToString().Trim());
    }

    /// <summary>A running Edge saves the file by replacing it, so it can be gone or incomplete for a moment.</summary>
    [Fact]
    public void While_Edge_saves_its_file_the_value_is_not_saved_yet()
    {
        foreach (var text in new[] { null, "{" })
        {
            var env = SyncingEdge("true", SyncedOff);
            env.ChromiumUi.OnSetSynced = (_, _) =>
            {
                env.Files.Remove(Edge.Preferences());
                if (text is not null)
                    env.Files[Edge.Preferences()] = text;
            };

            Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "--allow-sync", "b.json"));
            Assert.Contains("because Edge did not keep the value", env.Stderr.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Restore_goes_through_the_UI_while_Edge_syncs_settings()
    {
        var env = SyncingEdge("true", SyncedOff);
        env.Run("apply", "--allow-uia", "--allow-sync", "b.json");

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Contains("Add --allow-uia and --allow-sync to allow that", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(Edge.State()));

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-uia", "--allow-sync"));
        Assert.Equal([Switch("on"), Switch("off")], env.ChromiumUi.Switches);
        Assert.False(env.Files.ContainsKey(Edge.State()));
    }

    const string OfferToSave = "edge://settings/autofill/passwords Ask to save passwords and passkeys";

    /// <summary>Two synced switches, where Edge keeps what settle wrote unless a test says otherwise.</summary>
    static FakeEnvironment SyncingEdgeWithTwo()
    {
        var env = SyncingEdge("true", SyncedOff);
        env.Files["b.json"] = $$"""{ "$schema": "{{Edge.Schema}}", "profile": { "doNotTrack": true, "passwords": { "offerToSave": false } } }""";
        env.ChromiumUi.OnSetSynced = (_, _) => Assert.Empty(env.Held);
        return env;
    }

    /// <summary>Sync starts once per launch, so the switches settle sets while Edge syncs share one, in apply and in restore.</summary>
    [Fact]
    public void Synced_switches_share_one_launch_of_Edge()
    {
        var env = SyncingEdgeWithTwo();

        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-uia", "--allow-sync", "b.json"));
        Assert.Equal(1, env.ChromiumUi.Launches);
        Assert.Equal([Switch("on"), $"{EdgeProgram} [Default] {OfferToSave} off"], env.ChromiumUi.Switches);
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--allow-uia", "--allow-sync"));
        Assert.Equal(2, env.ChromiumUi.Launches);
        Assert.Equal(4, env.ChromiumUi.Switches.Count);
        Assert.False(env.Files.ContainsKey(Edge.State()));
    }

    [Fact]
    public void A_synced_switch_that_fails_leaves_the_others_set()
    {
        var env = SyncingEdgeWithTwo();
        env.ChromiumUi.OnSetSynced = (label, _) =>
        {
            if (label.Contains("Do Not Track", StringComparison.Ordinal))
                env.Files[Edge.Preferences()] = env.Files[Edge.Preferences()].Replace("\"enable_do_not_track\":true", "\"enable_do_not_track\":false", StringComparison.Ordinal);
        };

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "--allow-sync", "b.json"));
        Assert.Equal(
            $"edge:profile.doNotTrack: settle could not change this to true, because Edge did not keep the value. Do it by hand, {InProfile}: {EdgeSteps}",
            env.Stderr.ToString().Trim());
        Assert.Equal(1, env.ChromiumUi.Launches);
        Assert.Contains("\"credentials_enable_service\":false", env.Files[Edge.Preferences()], StringComparison.Ordinal);
    }

    /// <summary>A switch cannot remove a value, so restore sets what absent means, and accepts that from the user too.</summary>
    [Fact]
    public void Restoring_absent_while_Edge_syncs_settings_turns_it_off()
    {
        foreach (var byHand in new[] { false, true })
        {
            var env = SyncingEdge("true", $"{{{SignedIn}}}");
            env.Run("apply", "--allow-uia", "--allow-sync", "b.json");

            Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
            Assert.Contains($"settle can change this to false only through the UI", env.Stderr.ToString(), StringComparison.Ordinal);
            if (byHand)
                env.Files[Edge.Preferences()] = SyncedOff;
            env.ClearOutput();

            Assert.Equal(ExitCodes.Success, env.Run("restore", "-v", "--allow-uia", "--allow-sync"));
            Assert.Equal(byHand ? 1 : 2, env.ChromiumUi.Switches.Count);
            Assert.Equal(SyncedOff, env.Files[Edge.Preferences()]);
            Assert.False(env.Files.ContainsKey(Edge.State()));
            Assert.Empty(env.Stderr.ToString());
        }
    }

    [Fact]
    public void Edge_can_change_while_signed_in_without_syncing_settings()
    {
        const string members = "\"sync\":{\"keep_everything_synced\":false,\"preferences\":false}," + SignedIn;
        var env = With(Edge, "true", $"{{{members}}}");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal($"{{\"enable_do_not_track\":true,{members}}}", env.Files[Edge.Preferences()]);
    }

    /// <summary>Chrome syncs only account values, so a signed-in profile without one is changed on this device only.</summary>
    [Fact]
    public void A_signed_in_Chrome_profile_without_an_account_value_stays_local()
    {
        var env = With(Chrome, "true", $$"""{{{SignedIn}}}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal($$"""{"enable_do_not_track":true,{{SignedIn}}}""", env.Files[Chrome.Preferences()]);
    }

    /// <summary>The same key in both browsers: one run sets both, and a bare key is ambiguous.</summary>
    [Fact]
    public void Both_browsers_can_be_configured_in_one_run()
    {
        var env = With(Edge, "true", "{}");
        env.Files["edge.json"] = env.Files["b.json"];
        Install(env, Chrome);
        env.Files[Chrome.Preferences()] = "{}";
        Ask(env, Chrome, "true");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "edge.json", "b.json"));
        Assert.Equal(env.Files[Edge.Preferences()], env.Files[Chrome.Preferences()]);

        Assert.Equal(ExitCodes.Error, env.Run("forget", "profile.doNotTrack"));
        Assert.Contains("Qualify it as one of edge:profile.doNotTrack, chrome:profile.doNotTrack.", env.Stderr.ToString(), StringComparison.Ordinal);

        env.HeldElsewhere.Add(Chrome.Lockfile);
        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.True(env.Files.ContainsKey(Edge.State()));
        Assert.Empty(env.Held);

        env.HeldElsewhere.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("{}", env.Files[Edge.Preferences()]);
        Assert.Equal("{}", env.Files[Chrome.Preferences()]);
    }

    // Edge's policy.

    static readonly RegistryValueName MachinePolicy = new(RegistryRoot.LocalMachine, Edge.PolicyKey, "ConfigureDoNotTrack");
    static readonly RegistryValueName UserPolicy = new(RegistryRoot.CurrentUser, Edge.PolicyKey, "ConfigureDoNotTrack");

    [Theory]
    [InlineData("true", 0u)]
    [InlineData("false", 1u)]
    public void Edges_policy_conflicts_with_the_other_value(string value, uint policy)
    {
        var env = With(Edge, value, "{}");
        env.Registry.Set(UserPolicy, new DwordData(policy));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            $"edge:profile.doNotTrack: a policy keeps {value} from taking effect ({UserPolicy} is {policy}).",
            env.Stderr.ToString().Trim());
        Assert.Equal("{}", env.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--skip-policy-controlled", "b.json"));
    }

    [Fact]
    public void Edges_machine_policy_wins_over_the_users()
    {
        var env = With(Edge, "true", """{"enable_do_not_track":true}""");
        env.Registry.Set(MachinePolicy, new DwordData(1));
        env.Registry.Set(UserPolicy, new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
    }

    [Fact]
    public void Edges_policy_satisfies_its_own_value()
    {
        var env = With(Edge, "true", "{}");
        env.Registry.Set(MachinePolicy, new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("{}", env.Files[Edge.Preferences()]);
    }

    [Fact]
    public void Chrome_has_no_such_policy()
    {
        var env = With(Chrome, "true", "{}");
        env.Registry.Set(new(RegistryRoot.LocalMachine, Chrome.PolicyKey, "ConfigureDoNotTrack"), new DwordData(0));
        env.Registry.Set(MachinePolicy, new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
    }

    [Fact]
    public void An_unknown_policy_value_is_an_error()
    {
        var env = With(Edge, "true", "{}");
        env.Registry.Set(MachinePolicy, new DwordData(2));

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Contains($"{MachinePolicy} holds 2; expected 0 or 1.", env.Stderr.ToString(), StringComparison.Ordinal);
    }
}
