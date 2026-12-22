using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>Edge's browser-wide settings in Local State. What they share with Chrome's is tested in BrowserWideTests.</summary>
public class EdgeBrowserWideTests
{
    static readonly ChromiumTests.Browser Edge = ChromiumTests.Named("edge");

    /// <param name="Key">The setting's key in the browser section.</param>
    /// <param name="Name">The preference's dotted name in Local State.</param>
    /// <param name="Policy">The boolean policy that sets it.</param>
    public sealed record Pref(string Key, string Name, string Policy)
    {
        public override string ToString() => Key;
    }

    public static TheoryData<Pref> Cases =>
    [
        new Pref("backgroundApps", "background_mode.enabled", "BackgroundModeEnabled"),
        new Pref("startupBoost", "startup_boost.enabled", "StartupBoostEnabled"),
        new Pref("smartScreen", "smartscreen.enabled", "SmartScreenEnabled"),
        new Pref("typoProtection", "typosquatting.enabled", "TyposquattingCheckerEnabled"),
        new Pref("addressBar.searchAndSiteSuggestions", "user_experience_metrics.reporting_keystrokes_omnibox_telemetry_enabled", "SearchSuggestEnabled"),
    ];

    static string Nested(string key, string json) => Enumerable.Reverse(key.Split('.')).Aggregate(json, (inner, name) => $"{{ \"{name}\": {inner} }}");

    static FakeEnvironment With(Pref p, string value, string localState)
    {
        var env = new FakeEnvironment();
        ChromiumTests.Install(env, Edge);
        env.Files[Edge.LocalState] = localState;
        env.Files[Edge.Preferences()] = "{}";
        env.Files["b.json"] = $$"""{ "$schema": "{{Edge.Schema}}", "browser": {{Nested(p.Key, value)}} }""";
        return env;
    }

    /// <summary>All are on where nothing is stored, as in a new profile, except that Edge stores SmartScreen's true there.</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Absent_is_on_and_apply_and_restore_round_trip(Pref p)
    {
        Assert.Equal(ExitCodes.Success, With(p, "true", "{}").Run("check", "b.json"));

        var env = With(p, "false", "{}");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        var parts = p.Name.Split('.');
        Assert.Equal("{\"" + parts[0] + "\":{\"" + parts[1] + "\":false}}", env.Files[Edge.LocalState]);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("{\"" + parts[0] + "\":{}}", env.Files[Edge.LocalState]);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    internal void A_policy_conflicts_with_the_other_value(Pref p)
    {
        var env = With(p, "false", "{}");
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, Edge.PolicyKey, p.Policy);
        env.Registry.Set(policy, new DwordData(1));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal($"edge:browser.{p.Key}: a policy keeps false from taking effect ({policy} is 1).", env.Stderr.ToString().Trim());
    }

    /// <summary>The key's default value, which Edge copies into Local State at launch.</summary>
    static readonly RegistryValueName SmartScreenCopy = new(RegistryRoot.CurrentUser, @"Software\Microsoft\Edge\SmartScreenEnabled", "");

    static readonly Pref SmartScreen = new("smartScreen", "smartscreen.enabled", "SmartScreenEnabled");

    /// <summary>Edge goes by the registry's copy where there is one, and by Local State otherwise.</summary>
    [Theory]
    [InlineData(false, 0u, "{\"smartscreen\":{\"enabled\":true}}")]
    [InlineData(true, 1u, "{\"smartscreen\":{\"enabled\":false}}")]
    [InlineData(false, null, "{\"smartscreen\":{\"enabled\":false}}")]
    [InlineData(true, null, "{}")]
    internal void SmartScreen_goes_by_the_registry_copy_first(bool value, uint? copy, string localState)
    {
        var env = With(SmartScreen, $"{value}".ToLowerInvariant(), localState);
        if (copy is { } c)
            env.Registry.Set(SmartScreenCopy, new DwordData(c));

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
    }

    [Fact]
    internal void SmartScreen_writes_Local_State_and_the_registry_copy_and_restores_both()
    {
        var env = With(SmartScreen, "false", "{\"smartscreen\":{\"enabled\":true}}");
        env.Registry.Set(SmartScreenCopy, new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("{\"smartscreen\":{\"enabled\":false}}", env.Files[Edge.LocalState]);
        Assert.Equal(new DwordData(0), env.Registry.Read(SmartScreenCopy));
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("{\"smartscreen\":{\"enabled\":true}}", env.Files[Edge.LocalState]);
        Assert.Equal(new DwordData(1), env.Registry.Read(SmartScreenCopy));
    }

    [Fact]
    internal void SmartScreen_removes_both_to_restore_an_original_absent()
    {
        var env = With(SmartScreen, "false", "{}");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(new DwordData(0), env.Registry.Read(SmartScreenCopy));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("{\"smartscreen\":{}}", env.Files[Edge.LocalState]);
        Assert.Null(env.Registry.Read(SmartScreenCopy));
    }

    [Fact]
    internal void SmartScreen_registry_copy_that_is_not_0_or_1_is_an_error()
    {
        var env = With(SmartScreen, "false", "{}");
        env.Registry.Set(SmartScreenCopy, new DwordData(2));

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Equal(
            $"edge:browser.smartScreen: cannot tell the current value: {SmartScreenCopy} holds 2; expected 0 or 1.",
            env.Stderr.ToString().Trim());
    }
}
