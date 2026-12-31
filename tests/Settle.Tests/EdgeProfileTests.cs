using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Edge's profile preferences that are not a single boolean: copilot.showButton and passwords.autofill, which Edge keeps in two
/// preferences each, and siteSettings.protectedContentIds and copilot.pageContentAccess, whose numbers mean on or off.
/// </summary>
public class EdgeProfileTests
{
    static readonly ChromiumTests.Browser Edge = ChromiumTests.Named("edge");

    static FakeEnvironment With(string settings, string preferences)
    {
        var env = ChromiumTests.With(Edge, "true", preferences);
        env.Files["b.json"] = $$"""{ "$schema": "{{Edge.Schema}}", "profile": {{{settings}}} }""";
        return env;
    }

    static string Identifiers(int value) => "{\"profile\":{\"default_content_setting_values\":{\"protected_media_identifier\":" + value + "}}}";

    static string ProtectedContentIds(bool value) => $"\"siteSettings\": {{ \"protectedContentIds\": {$"{value}".ToLowerInvariant()} }}";

    /// <summary>The switch writes 1 when turned on and 0 when off, and shows an edited 2 (block) as off.</summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    [InlineData(false, 2)]
    public void ProtectedContentIds_reads_what_Edge_stores(bool value, int? stored)
    {
        var env = With(ProtectedContentIds(value), stored is { } s ? Identifiers(s) : "{}");

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
    }

    [Fact]
    public void ProtectedContentIds_writes_what_the_switch_writes_and_restores()
    {
        var env = With(ProtectedContentIds(false), "{}");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal("edge:profile.siteSettings.protectedContentIds: is true; the file wants false.", env.Stderr.ToString().Trim());
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(Identifiers(0), env.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"profile":{"default_content_setting_values":{}}}""", env.Files[Edge.Preferences()]);

        env.Files["b.json"] = With(ProtectedContentIds(true), "{}").Files["b.json"];
        env.Files[Edge.Preferences()] = Identifiers(2);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(Identifiers(1), env.Files[Edge.Preferences()]);
    }

    [Theory]
    [InlineData("3")]
    [InlineData("true")]
    public void ProtectedContentIds_values_Edge_does_not_store_are_errors(string stored)
    {
        var env = With(ProtectedContentIds(false), "{\"profile\":{\"default_content_setting_values\":{\"protected_media_identifier\":" + stored + "}}}");

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Equal(
            $"edge:profile.siteSettings.protectedContentIds: cannot tell the current value: profile.default_content_setting_values.protected_media_identifier in {Edge.Preferences()} is {stored}; expected 1, 0, or 2.",
            env.Stderr.ToString().Trim());
    }

    static string CopilotButton(bool value) => $"\"copilot\": {{ \"showButton\": {$"{value}".ToLowerInvariant()} }}";

    /// <summary>The switch and the button go by the first preference; Edge writes the second to match it.</summary>
    [Theory]
    [InlineData(true, "{}")]
    [InlineData(true, """{"browser":{"show_toolbar_edge_generic_sidebar_button":false}}""")]
    [InlineData(false, """{"browser":{"show_discover_toolbar_button":false}}""")]
    public void CopilotButton_reads_the_preference_the_button_goes_by(bool value, string preferences)
    {
        Assert.Equal(ExitCodes.Success, With(CopilotButton(value), preferences).Run("check", "b.json"));
    }

    [Fact]
    public void CopilotButton_writes_both_preferences_as_the_switch_does_and_restore_removes_both()
    {
        var env = With(CopilotButton(false), """{"a":1}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(
            """{"browser":{"show_discover_toolbar_button":false,"show_toolbar_edge_generic_sidebar_button":false},"a":1}""",
            env.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"browser":{},"a":1}""", env.Files[Edge.Preferences()]);
    }

    /// <summary>Neither syncs, so while Edge syncs settings, both are edited directly.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void While_Edge_syncs_settings_both_are_edited_directly(bool copilot)
    {
        var env = With(copilot ? CopilotButton(false) : ProtectedContentIds(false), """{"account_info":[{}],"a":1}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Empty(env.Stderr.ToString());
        Assert.Contains(copilot ? "\"show_discover_toolbar_button\":false" : "\"protected_media_identifier\":0", env.Files[Edge.Preferences()], StringComparison.Ordinal);
    }

    static string AutofillPasswords(bool value) => $"\"passwords\": {{ \"autofill\": {$"{value}".ToLowerInvariant()} }}";

    /// <summary>The switch writes auto sign-in along with autofill, and Edge does not correct one that differs.</summary>
    [Fact]
    public void AutofillPasswords_writes_both_preferences_as_the_switch_does_and_restore_removes_both()
    {
        var env = With(AutofillPasswords(false), """{"a":1}""");

        Assert.Equal(ExitCodes.Success, With(AutofillPasswords(true), """{"credentials_enable_autosignin":false}""").Run("check", "b.json"));
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"credentials_enable_autofill_passwords":false,"credentials_enable_autosignin":false,"a":1}""", env.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"a":1}""", env.Files[Edge.Preferences()]);
    }

    /// <summary>Of the policy's values, only 3 turns autofill off; the others say what to ask for before it.</summary>
    [Theory]
    [InlineData(0u, true)]
    [InlineData(1u, true)]
    [InlineData(2u, true)]
    [InlineData(3u, false)]
    internal void AutofillPasswords_conflicts_only_with_the_policy_that_turns_it_off(uint number, bool allowed)
    {
        var env = With(AutofillPasswords(true), "{}");
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, Edge.PolicyKey, "PrimaryPasswordSetting");
        env.Registry.Set(policy, new DwordData(number));

        Assert.Equal(allowed ? ExitCodes.Success : ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(allowed ? "" : $"edge:profile.passwords.autofill: a policy keeps true from taking effect ({policy} is 3).", env.Stderr.ToString().Trim());
    }

    static string PageContentAccess(bool value) => $"\"copilot\": {{ \"pageContentAccess\": {$"{value}".ToLowerInvariant()} }}";

    /// <summary>Edge stores nothing until the user chooses, which means off; the switch then writes 1 or 2.</summary>
    [Theory]
    [InlineData(false, "{}")]
    [InlineData(false, """{"browser":{"underside_chat_consent":0}}""")]
    [InlineData(false, """{"browser":{"underside_chat_consent":2}}""")]
    [InlineData(true, """{"browser":{"underside_chat_consent":1}}""")]
    public void PageContentAccess_reads_what_Edge_stores(bool value, string preferences)
    {
        Assert.Equal(ExitCodes.Success, With(PageContentAccess(value), preferences).Run("check", "b.json"));
    }

    [Fact]
    public void PageContentAccess_writes_what_the_switch_writes_and_restores()
    {
        var env = With(PageContentAccess(false), """{"browser":{"underside_chat_consent":1}}""");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"browser":{"underside_chat_consent":2}}""", env.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"browser":{"underside_chat_consent":1}}""", env.Files[Edge.Preferences()]);

        env = With(PageContentAccess(true), "{}");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"browser":{"underside_chat_consent":1}}""", env.Files[Edge.Preferences()]);
    }

    /// <summary>Both sync, and both have a switch on Edge's settings pages.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void While_Edge_syncs_settings_autofill_and_page_access_need_the_flags(bool autofill)
    {
        var env = With(autofill ? AutofillPasswords(false) : PageContentAccess(true), """{"account_info":[{}],"a":1}""");

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Contains("--allow-uia and --allow-sync", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal("""{"account_info":[{}],"a":1}""", env.Files[Edge.Preferences()]);
    }

    const string EdgeProgram = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
    const string ButtonLabel = "Show Copilot button in toolbar";
    const string AccessLabel = "Allow Copilot to read context clues on the web";
    const string Syncing = "\"account_info\":[{}]";

    static string Copilot(string members) => $"\"copilot\": {{ {members} }}";

    /// <summary>What Edge stores for its Copilot button and for page access, in a profile that syncs settings.</summary>
    static string Stored(bool button, int access)
    {
        var shown = $"{button}".ToLowerInvariant();
        return $"{{\"browser\":{{\"show_discover_toolbar_button\":{shown},\"show_toolbar_edge_generic_sidebar_button\":{shown},\"underside_chat_consent\":{access}}},{Syncing}}}";
    }

    static string Switch(string label, bool on) => $"{EdgeProgram} [Default] edge://settings/ai {label} {(on ? "on" : "off")}";

    /// <summary>A profile that syncs settings, in an Edge whose two Copilot switches work.</summary>
    static FakeEnvironment SyncingCopilot(string settings, string preferences)
    {
        var env = With(settings, preferences);
        env.Registry.Set(
            new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe", ""), new StringData(EdgeProgram));
        env.ChromiumUi.OnSetSynced = (label, on) => Turn(env, label, on);
        return env;
    }

    static void Turn(FakeEnvironment env, string label, bool on)
    {
        Assert.Empty(env.Held); // or Edge could not start
        var now = env.Files[Edge.Preferences()];
        var shown = now.Contains("\"show_discover_toolbar_button\":true", StringComparison.Ordinal);
        if (label == ButtonLabel)
            env.Files[Edge.Preferences()] = Stored(on, now.Contains("\"underside_chat_consent\":1", StringComparison.Ordinal) ? 1 : 2);
        else if (shown)
            env.Files[Edge.Preferences()] = Stored(true, on ? 1 : 2);
        else
            Assert.Fail("Edge greys out the switch while its Copilot button is hidden.");
    }

    static readonly string[] Allowed = ["--allow-uia", "--allow-sync"];

    [Fact]
    public void PageContentAccess_shows_a_hidden_Copilot_button_for_a_moment_while_Edge_syncs_settings()
    {
        var env = SyncingCopilot(PageContentAccess(false), Stored(button: false, access: 1));

        Assert.Equal(ExitCodes.Success, env.Run(["apply", "-v", .. Allowed, "b.json"]));
        Assert.Equal([Switch(ButtonLabel, true), Switch(AccessLabel, false), Switch(ButtonLabel, false)], env.ChromiumUi.Switches);
        Assert.Equal(Stored(button: false, access: 2), env.Files[Edge.Preferences()]);
        Assert.Empty(env.Stderr.ToString());
        Assert.DoesNotContain("showButton", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("showButton", env.Files[Edge.State()], StringComparison.Ordinal);

        Assert.Equal(ExitCodes.Success, env.Run(["restore", .. Allowed]));
        Assert.Equal(Switch(AccessLabel, true), env.ChromiumUi.Switches[4]);
        Assert.Equal(Stored(button: false, access: 1), env.Files[Edge.Preferences()]);
        Assert.False(env.Files.ContainsKey(Edge.State()));
    }

    /// <summary>The file's value for the button is the one to end with, and its original stays the one from before settle.</summary>
    [Fact]
    public void PageContentAccess_ends_with_the_files_value_for_the_Copilot_button()
    {
        var hide = SyncingCopilot(Copilot("\"showButton\": false, \"pageContentAccess\": false"), Stored(button: true, access: 1));
        Assert.Equal(ExitCodes.Success, hide.Run(["apply", .. Allowed, "b.json"]));
        Assert.Equal(3, hide.ChromiumUi.Switches.Count);
        Assert.Equal(Stored(button: false, access: 2), hide.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, hide.Run(["restore", .. Allowed]));
        Assert.Equal(Stored(button: true, access: 1), hide.Files[Edge.Preferences()]);
        Assert.False(hide.Files.ContainsKey(Edge.State()));

        var show = SyncingCopilot(Copilot("\"showButton\": true, \"pageContentAccess\": false"), Stored(button: false, access: 1));
        Assert.Equal(ExitCodes.Success, show.Run(["apply", .. Allowed, "b.json"]));
        Assert.Equal([Switch(AccessLabel, false)], show.ChromiumUi.Switches);
        Assert.Equal(Stored(button: true, access: 2), show.Files[Edge.Preferences()]);
    }

    [Fact]
    public void PageContentAccess_hides_the_Copilot_button_again_when_the_switch_fails()
    {
        var env = SyncingCopilot(PageContentAccess(false), Stored(button: false, access: 1));
        env.ChromiumUi.OnSetSynced = (label, on) => Turn(env, label, on || label == AccessLabel);

        Assert.Equal(ExitCodes.Incomplete, env.Run(["apply", .. Allowed, "b.json"]));
        Assert.StartsWith(
            "edge:profile.copilot.pageContentAccess: settle could not change this to false, because Edge did not keep the value.",
            env.Stderr.ToString(),
            StringComparison.Ordinal);
        Assert.Equal(Stored(button: false, access: 1), env.Files[Edge.Preferences()]);
        Assert.DoesNotContain("showButton", env.Files[Edge.State()], StringComparison.Ordinal);
    }

    /// <summary>The button does not sync, so when its switch fails, settle can still edit the file once Edge has closed.</summary>
    [Fact]
    public void PageContentAccess_hides_the_Copilot_button_in_the_file_when_its_switch_fails()
    {
        var env = SyncingCopilot(PageContentAccess(false), Stored(button: false, access: 1));
        env.ChromiumUi.OnSetSynced = (label, on) => Turn(env, label, on || label == ButtonLabel);

        Assert.Equal(ExitCodes.Success, env.Run(["apply", .. Allowed, "b.json"]));
        Assert.Equal(Stored(button: false, access: 2), env.Files[Edge.Preferences()]);
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>A policy that shows the button may leave the switch available, so settle tries it, but never the button's.</summary>
    [Fact]
    public void PageContentAccess_leaves_a_Copilot_button_alone_that_a_policy_shows()
    {
        var env = SyncingCopilot(PageContentAccess(false), Stored(button: false, access: 1));
        env.Registry.Set(new(RegistryRoot.LocalMachine, Edge.PolicyKey, "Microsoft365CopilotChatIconEnabled"), new DwordData(1));
        env.ChromiumUi.OnSetSynced = (_, on) => env.Files[Edge.Preferences()] = Stored(button: false, access: on ? 1 : 2);

        Assert.Equal(ExitCodes.Success, env.Run(["apply", .. Allowed, "b.json"]));
        Assert.Equal([Switch(AccessLabel, false)], env.ChromiumUi.Switches);
    }

    /// <summary>Without sync, settle edits the file, which needs neither the button nor its policy.</summary>
    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    internal void PageContentAccess_does_not_need_the_Copilot_button_without_sync(uint policy)
    {
        var env = With(PageContentAccess(false), """{"browser":{"show_discover_toolbar_button":false,"underside_chat_consent":1}}""");
        env.Registry.Set(new(RegistryRoot.LocalMachine, Edge.PolicyKey, "Microsoft365CopilotChatIconEnabled"), new DwordData(policy));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"browser":{"show_discover_toolbar_button":false,"underside_chat_consent":2}}""", env.Files[Edge.Preferences()]);
    }

    /// <summary>A profile as settle leaves it when it is stopped just before it turns a switch.</summary>
    static FakeEnvironment StoppedBefore(string label, string settings, string preferences)
    {
        var env = SyncingCopilot(settings, preferences);
        Dictionary<string, string>? files = null;
        env.ChromiumUi.OnSetSynced = (l, on) =>
        {
            if (l == label)
                files ??= new(env.Files);
            Turn(env, l, on);
        };
        env.Run(["apply", .. Allowed, "b.json"]);
        var stopped = SyncingCopilot(settings, preferences);
        foreach (var (path, text) in files!)
            stopped.Files[path] = text;
        return stopped;
    }

    /// <summary>The state file has the button's original before settle shows it, so restore can hide it again.</summary>
    [Theory]
    [InlineData("restore")]
    [InlineData("restore", "--force", "edge:profile.copilot.showButton")]
    public void Restore_hides_the_Copilot_button_if_settle_stopped_while_showing_it(params string[] restore)
    {
        var env = StoppedBefore(AccessLabel, PageContentAccess(false), Stored(button: false, access: 1));
        Assert.Contains("\"show_discover_toolbar_button\":true", env.Files[Edge.Preferences()], StringComparison.Ordinal);

        env.Run(restore);
        Assert.Contains("\"show_discover_toolbar_button\":false", env.Files[Edge.Preferences()], StringComparison.Ordinal);
        Assert.DoesNotContain("showButton", env.Files.GetValueOrDefault(Edge.State()) ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("showButton", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>settle can wait a minute for sync before it shows the button, so stopping it then must leave nothing to resolve.</summary>
    [Fact]
    public void Restore_has_nothing_to_do_for_the_Copilot_button_if_settle_stopped_before_showing_it()
    {
        var env = StoppedBefore(ButtonLabel, PageContentAccess(false), Stored(button: false, access: 1));
        Assert.Contains("showButton", env.Files[Edge.State()], StringComparison.Ordinal);

        Assert.Equal(ExitCodes.Success, env.Run(["restore", .. Allowed]));
        Assert.Equal(Stored(button: false, access: 1), env.Files[Edge.Preferences()]);
        Assert.False(env.Files.ContainsKey(Edge.State()));

        // The same where settle hid the button itself, whose original is then another value.
        var hidden = StoppedBefore(ButtonLabel, Copilot("\"showButton\": false, \"pageContentAccess\": false"), Stored(button: true, access: 1));
        Assert.Equal(ExitCodes.Success, hidden.Run(["restore", .. Allowed]));
        Assert.Equal(Stored(button: true, access: 1), hidden.Files[Edge.Preferences()]);
        Assert.False(hidden.Files.ContainsKey(Edge.State()));
    }

    [Fact]
    public void Apply_hides_the_Copilot_button_if_settle_stopped_while_showing_it_and_the_file_hides_it()
    {
        var env = StoppedBefore(
            AccessLabel, Copilot("\"showButton\": false, \"pageContentAccess\": false"), Stored(button: true, access: 1));

        Assert.Equal(ExitCodes.Success, env.Run(["apply", .. Allowed, "b.json"]));
        Assert.Equal(Stored(button: false, access: 2), env.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run(["restore", .. Allowed]));
        Assert.Equal(Stored(button: true, access: 1), env.Files[Edge.Preferences()]);
    }

    /// <summary>In apply and in restore, settle says so when the button stays, and keeps its original for the next restore.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Copilot_button_that_settle_cannot_hide_again_is_reported_and_restored_later(bool restoring)
    {
        var env = SyncingCopilot(PageContentAccess(false), Stored(button: false, access: 1));
        if (restoring)
            Assert.Equal(ExitCodes.Success, env.Run(["apply", .. Allowed, "b.json"]));
        env.ChromiumUi.OnSetSynced = (label, on) =>
        {
            Turn(env, label, on || label == ButtonLabel);
            env.HeldElsewhere.Add(Edge.Lockfile); // Edge started again in the background
        };

        Assert.Equal(ExitCodes.Incomplete, env.Run(restoring ? ["restore", .. Allowed] : ["apply", .. Allowed, "b.json"]));
        Assert.Equal(
            "edge:profile.copilot.showButton: settle turned this on for a moment to change another setting, and could not turn it off again "
            + "(Edge started meanwhile). Do it by hand, in the profile \"Person 1\" (folder Default): "
            + $"Settings > Copilot and AI > Copilot in Edge > {ButtonLabel} (edge://settings/ai).",
            env.Stderr.ToString().Trim());
        Assert.Equal(Stored(button: true, access: restoring ? 1 : 2), env.Files[Edge.Preferences()]);

        env.HeldElsewhere.Clear();
        env.ChromiumUi.OnSetSynced = (label, on) => Turn(env, label, on);
        Assert.Equal(ExitCodes.Success, env.Run(["restore", .. Allowed]));
        Assert.Equal(Stored(button: false, access: 1), env.Files[Edge.Preferences()]);
        Assert.False(env.Files.ContainsKey(Edge.State()));
    }

    /// <summary>Restore hides a button that settle showed, and shows it for a moment again to turn the switch.</summary>
    [Fact]
    public void Restore_keeps_the_Copilot_buttons_original_if_it_cannot_hide_the_button_again()
    {
        var env = SyncingCopilot(Copilot("\"showButton\": true, \"pageContentAccess\": false"), Stored(button: false, access: 1));
        Assert.Equal(ExitCodes.Success, env.Run(["apply", .. Allowed, "b.json"]));
        env.ChromiumUi.OnSetSynced = (label, on) =>
        {
            Turn(env, label, on || label == ButtonLabel);
            env.HeldElsewhere.Add(Edge.Lockfile);
        };

        Assert.Equal(ExitCodes.Incomplete, env.Run(["restore", "-v", .. Allowed]));
        Assert.Contains("could not turn it off again", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("showButton: true -> false", env.Stdout.ToString(), StringComparison.Ordinal);

        env.HeldElsewhere.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(Stored(button: false, access: 1), env.Files[Edge.Preferences()]);
        Assert.False(env.Files.ContainsKey(Edge.State()));
    }

    /// <summary>settle never works around a policy, so it leaves both switches alone.</summary>
    [Fact]
    public void PageContentAccess_is_left_alone_when_a_policy_hides_the_Copilot_button()
    {
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, Edge.PolicyKey, "Microsoft365CopilotChatIconEnabled");
        var because = $"({policy} is 0, which hides Edge's Copilot button, and Edge greys out this switch without it)";
        var env = SyncingCopilot(PageContentAccess(false), Stored(button: false, access: 1));
        env.Registry.Set(policy, new DwordData(0));

        Assert.Equal(ExitCodes.Incomplete, env.Run(["apply", .. Allowed, "b.json"]));
        Assert.Equal($"edge:profile.copilot.pageContentAccess: a policy keeps false from taking effect {because}.", env.Stderr.ToString().Trim());
        Assert.Equal(ExitCodes.Success, env.Run(["apply", "--skip-policy-controlled", .. Allowed, "b.json"]));
        Assert.Empty(env.ChromiumUi.Switches);
        Assert.Equal(Stored(button: false, access: 1), env.Files[Edge.Preferences()]);

        // The policy can also come between apply and restore.
        var applied = SyncingCopilot(PageContentAccess(false), Stored(button: false, access: 1));
        Assert.Equal(ExitCodes.Success, applied.Run(["apply", .. Allowed, "b.json"]));
        applied.Registry.Set(policy, new DwordData(0));
        Assert.Equal(ExitCodes.Incomplete, applied.Run(["restore", .. Allowed]));
        Assert.Contains($"a policy keeps true from taking effect {because}.", applied.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(3, applied.ChromiumUi.Switches.Count);
        Assert.Equal(Stored(button: false, access: 2), applied.Files[Edge.Preferences()]);
        Assert.True(applied.Files.ContainsKey(Edge.State()));
    }

    static string BuyNowPayLater(bool value) => $"\"ads\": {{ \"buyNowPayLater\": {$"{value}".ToLowerInvariant()} }}";

    const string Greyed =
        "edge:profile.ads.buyNowPayLater: is true, and while Edge syncs settings, sync puts back the account's value and Edge greys out "
        + "the switch, so false cannot take effect. To change it, turn off \"Settings\" in Edge's sync settings, then run settle again.";

    /// <summary>Edge greys out the switch, so while Edge syncs settings, settle can read the value but not change it.</summary>
    [Theory]
    [InlineData("check")]
    [InlineData("apply")]
    public void BuyNowPayLater_cannot_change_while_Edge_syncs_settings(string command)
    {
        const string preferences = """{"account_info":[{}],"a":1}""";
        var env = With(BuyNowPayLater(false), preferences);

        string[] flags = command == "apply" ? ["--allow-uia", "--allow-sync"] : [];
        Assert.Equal(ExitCodes.Incomplete, env.Run([command, .. flags, "b.json"]));
        Assert.Equal(Greyed, env.Stderr.ToString().Trim());
        Assert.Equal(preferences, env.Files[Edge.Preferences()]);
        Assert.Empty(env.ChromiumUi.Switches);
    }

    [Fact]
    public void BuyNowPayLater_already_in_effect_is_satisfied_while_Edge_syncs_settings()
    {
        var env = With(BuyNowPayLater(false), """{"account_info":[{}],"edge_wallet_bnpl_enabled":false}""");

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>Applied while nobody was signed in, it cannot be restored once Edge syncs settings, so restore keeps the original.</summary>
    [Fact]
    public void BuyNowPayLater_restore_waits_while_Edge_syncs_settings()
    {
        var env = With(BuyNowPayLater(false), """{"a":1}""");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"edge_wallet_bnpl_enabled":false,"a":1}""", env.Files[Edge.Preferences()]);
        env.Files[Edge.Preferences()] = """{"edge_wallet_bnpl_enabled":false,"account_info":[{}],"a":1}""";

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore", "--allow-uia", "--allow-sync"));
        Assert.Equal(
            "edge:profile.ads.buyNowPayLater: is false, and while Edge syncs settings, sync puts back the account's value and Edge greys "
            + "out the switch, so true cannot take effect. To change it, turn off \"Settings\" in Edge's sync settings, then run settle again.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.ChromiumUi.Switches);
        Assert.True(env.Files.ContainsKey(Edge.State()));

        env.Files[Edge.Preferences()] = """{"edge_wallet_bnpl_enabled":false,"a":1}""";
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"a":1}""", env.Files[Edge.Preferences()]);
    }

    /// <summary>Each policy's 1 forces true and its 0 false.</summary>
    [Theory]
    [InlineData("siteSettings.protectedContentIds", "ProtectedContentIdentifiersAllowed", true)]
    [InlineData("siteSettings.protectedContentIds", "ProtectedContentIdentifiersAllowed", false)]
    [InlineData("copilot.showButton", "Microsoft365CopilotChatIconEnabled", true)]
    [InlineData("copilot.showButton", "Microsoft365CopilotChatIconEnabled", false)]
    [InlineData("copilot.pageContentAccess", "EdgeEntraCopilotPageContext", true)]
    [InlineData("copilot.pageContentAccess", "CopilotPageContext", true)]
    internal void A_policy_conflicts_with_the_other_value(string key, string name, bool value)
    {
        var settings = key switch
        {
            "copilot.showButton" => CopilotButton(value),
            "copilot.pageContentAccess" => PageContentAccess(value),
            _ => ProtectedContentIds(value),
        };
        var env = With(settings, "{}");
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, Edge.PolicyKey, name);
        var forced = value ? 0u : 1u;
        env.Registry.Set(policy, new DwordData(forced));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            $"edge:profile.{key}: a policy keeps {$"{value}".ToLowerInvariant()} from taking effect ({policy} is {forced}).",
            env.Stderr.ToString().Trim());
        Assert.Equal("{}", env.Files[Edge.Preferences()]);
    }
}
