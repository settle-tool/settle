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
