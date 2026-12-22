using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// The profile's ordinary boolean preferences, each against in-memory files and registry. What they share with doNotTrack,
/// such as a running browser or the last-used profile, is tested there.
/// </summary>
public class ProfilePreferenceTests
{
    /// <param name="Type">The file type.</param>
    /// <param name="Key">The setting's key in its file.</param>
    /// <param name="Name">The preference's dotted name in the profile's Preferences file.</param>
    /// <param name="WhenMissing">What applies when nothing is stored.</param>
    /// <param name="Policy">The policy that controls it, or null for none.</param>
    /// <param name="OnlyForcesOff">Whether the policy forces only false: its 1 forces nothing.</param>
    public sealed record Pref(string Type, string Key, string Name, bool WhenMissing, string? Policy, bool OnlyForcesOff = false)
    {
        public override string ToString() => $"{Type}:{Key}";
    }

    public static TheoryData<Pref> Cases => [.. All];

    /// <summary>Edge keeps no account values; what it does while it syncs is tested with doNotTrack.</summary>
    public static TheoryData<Pref> ChromeCases => [.. All.Where(p => p.Type == "chrome")];

    static Pref[] All =>
    [
        new Pref("chrome", "profile.addressBar.improveSearchSuggestions", "search.suggest_enabled", true, "SearchSuggestEnabled"),
        new Pref("chrome", "profile.passwords.offerToSave", "credentials_enable_service", true, "PasswordManagerEnabled"),
        new Pref("chrome", "profile.passwords.signInAutomatically", "credentials_enable_autosignin", true, null),
        new Pref("chrome", "profile.passwords.breachWarnings", "profile.password_manager_leak_detection", true, "PasswordLeakDetectionEnabled"),
        new Pref("chrome", "profile.payments.saveAndFill", "autofill.credit_card_enabled", true, "AutofillCreditCardEnabled", OnlyForcesOff: true),
        new Pref("chrome", "profile.payments.allowSitesToCheck", "payments.can_make_payment_enabled", true, "PaymentMethodQueryEnabled"),
        new Pref("chrome", "profile.addresses.saveAndFill", "autofill.profile_enabled", true, "AutofillAddressEnabled", OnlyForcesOff: true),
        new Pref("edge", "profile.passwords.offerToSave", "credentials_enable_service", true, "PasswordManagerEnabled"),
        new Pref("edge", "profile.payments.saveAndFill", "autofill.credit_card_enabled", true, "AutofillCreditCardEnabled", OnlyForcesOff: true),
        new Pref("edge", "profile.addresses.saveAndFill", "autofill.profile_enabled", true, "AutofillAddressEnabled", OnlyForcesOff: true),
        new Pref("edge", "profile.navigationErrors.useWebService", "resolve_navigation_errors_use_web_service.enabled", true, "ResolveNavigationErrorsUseWebService"),
        new Pref("edge", "profile.navigationErrors.suggestSimilarSites", "alternate_error_pages.enabled", true, "AlternateErrorPagesEnabled"),
        new Pref("edge", "profile.ads.shopping", "edge_shopping_assistant_enabled", true, "EdgeShoppingAssistantEnabled"),
        new Pref("edge", "profile.ads.rewards", "edge_rewards.show", true, "ShowMicrosoftRewards"),
        new Pref("edge", "profile.tabOrganization", "edge_tab_services_enabled", true, "TabServicesEnabled"),
        new Pref("edge", "profile.newTabPage.preload", "ntp.enable_prerender", true, "NewTabPagePrerenderEnabled"),
        new Pref("edge", "profile.windowsIntegration.shareBrowsingData", "local_browser_data_share.enabled", true, "LocalBrowserDataShareEnabled"),
        new Pref("edge", "profile.addressBar.localSuggestions", "localsuggest.enabled", true, "LocalProvidersEnabled"),
        new Pref("edge", "profile.addressBar.searchFilters", "omnibox.scope_search_enabled", true, "SearchFiltersEnabled"),
        new Pref("edge", "profile.ads.buyNowPayLater", "edge_wallet_bnpl_enabled", true, null),
    ];

    const string SignedIn = "\"account_info\":[{}]";

    static FakeEnvironment With(Pref c, bool value, string preferences)
    {
        var b = ChromiumTests.Named(c.Type);
        var env = ChromiumTests.With(b, "true", preferences);
        var names = c.Key.Split('.');
        var json = $"{value}".ToLowerInvariant();
        for (var i = names.Length - 1; i > 0; i--)
            json = $"{{ \"{names[i]}\": {json} }}";
        env.Files["b.json"] = $$"""{ "$schema": "{{b.Schema}}", "{{names[0]}}": {{json}} }""";
        return env;
    }

    /// <summary>The preference as the browser stores it, in objects named by its parts.</summary>
    static string Nested(string name, string json)
    {
        var parts = name.Split('.');
        for (var i = parts.Length - 1; i >= 0; i--)
            json = $"{{\"{parts[i]}\":{json}}}";
        return json;
    }

    /// <summary>ads.buyNowPayLater, whose switch Edge greys out, is tested in EdgeProfileTests.</summary>
    public static TheoryData<Pref> EdgeCases => [.. All.Where(p => p.Type == "edge" && p.Key != "profile.ads.buyNowPayLater")];

    /// <summary>Edge's preferences that a signed-in profile showed to sync; its own others did not.</summary>
    static readonly string[] EdgeSyncs =
        ["profile.passwords.offerToSave", "profile.payments.saveAndFill", "profile.addresses.saveAndFill", "profile.navigationErrors.useWebService"];

    /// <summary>While Edge syncs settings, a preference that syncs goes through its page, and one that does not is edited directly.</summary>
    [Theory]
    [MemberData(nameof(EdgeCases))]
    public void While_Edge_syncs_settings_only_what_syncs_needs_the_flags(Pref c)
    {
        var b = ChromiumTests.Named(c.Type);
        var env = With(c, !c.WhenMissing, $$"""{{{SignedIn}},"a":1}""");

        if (EdgeSyncs.Contains(c.Key))
        {
            Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
            Assert.Contains("--allow-uia and --allow-sync", env.Stderr.ToString(), StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
            Assert.Empty(env.Stderr.ToString());
            Assert.Contains(Nested(c.Name, $"{!c.WhenMissing}".ToLowerInvariant())[1..^1], env.Files[b.Preferences()], StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Absent_is_the_default_and_apply_and_restore_round_trip(Pref c)
    {
        var b = ChromiumTests.Named(c.Type);
        var satisfied = With(c, c.WhenMissing, "{}");
        Assert.Equal(ExitCodes.Success, satisfied.Run("check", "b.json"));

        var env = With(c, !c.WhenMissing, """{"a":1}""");
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal($"{c}: is {$"{c.WhenMissing}".ToLowerInvariant()}; the file wants {$"{!c.WhenMissing}".ToLowerInvariant()}.", env.Stderr.ToString().Trim());

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        var applied = Nested(c.Name, $"{!c.WhenMissing}".ToLowerInvariant());
        Assert.Equal($"{{{applied[1..^1]},\"a\":1}}", env.Files[b.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.False(env.Files.ContainsKey(b.State()));
        Assert.DoesNotContain($"\"{c.Name.Split('.')[^1]}\"", env.Files[b.Preferences()], StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_stored_value_that_is_not_a_boolean_is_an_error(Pref c)
    {
        var b = ChromiumTests.Named(c.Type);
        var env = With(c, false, Nested(c.Name, "1"));

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Equal(
            $"{c}: cannot tell the current value: {c.Name} in {b.Preferences()} is 1; expected true or false.",
            env.Stderr.ToString().Trim());
    }

    /// <summary>The account value is in objects named by the preference's parts too, under account_values.</summary>
    [Theory]
    [MemberData(nameof(ChromeCases))]
    public void While_signed_in_an_account_value_wins_and_changing_it_needs_allow_sync(Pref c)
    {
        var b = ChromiumTests.Named(c.Type);
        var local = Nested(c.Name, "true")[1..^1];
        var preferences = $"{{\"account_values\":{Nested(c.Name, "false")},{local},{SignedIn}}}";
        var env = With(c, true, preferences);

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Contains("--allow-sync", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-sync", "b.json"));
        Assert.Equal($"{{\"account_values\":{Nested(c.Name, "true")},{local},{SignedIn}}}", env.Files[b.Preferences()]);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    internal void A_policy_conflicts_with_the_other_value(Pref c)
    {
        if (c.Policy is null)
            return;
        var b = ChromiumTests.Named(c.Type);
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, b.PolicyKey, c.Policy);
        foreach (var value in new[] { true, false })
        {
            var env = With(c, value, "{}");
            env.Registry.Set(policy, new DwordData(value ? 0u : 1u));

            if (!value && c.OnlyForcesOff)
            {
                Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json")); // its 1 forces nothing
                continue;
            }
            Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
            Assert.Equal(
                $"{c}: a policy keeps {$"{value}".ToLowerInvariant()} from taking effect ({policy} is {(value ? 0 : 1)}).",
                env.Stderr.ToString().Trim());
            Assert.Equal("{}", env.Files[b.Preferences()]);
        }
    }

    /// <summary>Chrome's policy that came before the two for payment methods and addresses counts only where neither of them is set.</summary>
    [Theory]
    [InlineData("profile.payments.saveAndFill")]
    [InlineData("profile.addresses.saveAndFill")]
    internal void Chromes_old_autofill_policy_forces_off_unless_a_newer_one_is_set(string key)
    {
        var c = All.Single(p => p.Type == "chrome" && p.Key == key);
        var b = ChromiumTests.Named(c.Type);
        var old = new RegistryValueName(RegistryRoot.CurrentUser, b.PolicyKey, "AutoFillEnabled");
        var env = With(c, true, "{}");
        env.Registry.Set(old, new DwordData(0));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal($"{c}: a policy keeps true from taking effect ({old} is 0).", env.Stderr.ToString().Trim());

        foreach (var either in new[] { "AutofillCreditCardEnabled", "AutofillAddressEnabled" })
        {
            var replaced = With(c, true, "{}");
            replaced.Registry.Set(old, new DwordData(0));
            replaced.Registry.Set(new(RegistryRoot.LocalMachine, b.PolicyKey, either), new DwordData(1));
            Assert.Equal(ExitCodes.Success, replaced.Run("apply", "b.json"));
        }
    }
}
