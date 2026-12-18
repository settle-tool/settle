using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Chrome's profile.signIn. Chrome reads the choice at its next start, from a preference and a cache of it, so settle writes both.
/// Turning it off while someone is signed in would sign them out, so that is left to the user.
/// </summary>
public class SignInTests
{
    const string Key = "chrome:profile.signIn";
    const string SignedIn = "\"account_info\":[{}]";

    static readonly ChromiumTests.Browser Chrome = ChromiumTests.Named("chrome");

    static FakeEnvironment With(bool value, string preferences)
    {
        var env = ChromiumTests.With(Chrome, "true", preferences);
        env.Files["b.json"] = $$"""{ "$schema": "{{Chrome.Schema}}", "profile": { "signIn": {{$"{value}".ToLowerInvariant()}} } }""";
        return env;
    }

    [Fact]
    public void Absent_means_allowed()
    {
        Assert.Equal(ExitCodes.Success, With(true, "{}").Run("check", "b.json"));

        var env = With(false, "{}");
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal($"{Key}: is true; the file wants false.", env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Apply_writes_the_preference_and_its_cache_and_restore_removes_both()
    {
        var env = With(false, """{"a":1}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(
            """{"signin":{"allowed_on_next_startup":false,"allowed_on_next_startup_cache":false},"a":1}""",
            env.Files[Chrome.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"signin":{},"a":1}""", env.Files[Chrome.Preferences()]);
        Assert.False(env.Files.ContainsKey(Chrome.State()));
    }

    /// <summary>Chrome goes by a cache that differs from the preference for one more start, so settle changes both.</summary>
    [Fact]
    public void Apply_changes_an_existing_cache_in_place()
    {
        var env = With(true, """{"signin":{"allowed_on_next_startup":false,"allowed_on_next_startup_cache":false}}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(
            """{"signin":{"allowed_on_next_startup":true,"allowed_on_next_startup_cache":true}}""",
            env.Files[Chrome.Preferences()]);
    }

    [Fact]
    public void A_stored_value_that_is_not_a_boolean_is_an_error()
    {
        var env = With(false, """{"signin":{"allowed_on_next_startup":1}}""");

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Equal(
            $"{Key}: cannot tell the current value: signin.allowed_on_next_startup in {Chrome.Preferences()} is 1; expected true or false.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void While_signed_in_turning_it_off_is_manual()
    {
        var preferences = $$"""{{{SignedIn}}}""";
        var env = With(false, preferences);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.StartsWith(
            $"{Key}: settle cannot change this to false, so do it by hand, in the profile \"Person 1\" (folder Default): Settings > You and Google > Google services > Allow Chrome sign-in",
            env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(preferences, env.Files[Chrome.Preferences()]);
        Assert.False(env.Files.ContainsKey(Chrome.State()));
    }

    /// <summary>The preference does not sync, so turning it on needs no flag, even while signed in.</summary>
    [Fact]
    public void While_signed_in_turning_it_on_is_direct_and_restoring_off_is_manual()
    {
        var env = With(true, $$"""{"signin":{"allowed_on_next_startup":false},{{SignedIn}}}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(
            $$"""{"signin":{"allowed_on_next_startup_cache":true,"allowed_on_next_startup":true},{{SignedIn}}}""",
            env.Files[Chrome.Preferences()]);

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Contains("Allow Chrome sign-in", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(Chrome.State()));
    }

    [Theory]
    [InlineData("BrowserSignin", 0u, true)]
    [InlineData("BrowserSignin", 1u, false)]
    [InlineData("BrowserSignin", 2u, false)]
    [InlineData("SigninAllowed", 0u, true)]
    [InlineData("SigninAllowed", 1u, false)]
    internal void A_policy_conflicts_with_the_other_value(string name, uint number, bool value)
    {
        var env = With(value, "{}");
        var policy = new RegistryValueName(RegistryRoot.CurrentUser, Chrome.PolicyKey, name);
        env.Registry.Set(policy, new DwordData(number));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            $"{Key}: a policy keeps {$"{value}".ToLowerInvariant()} from taking effect ({policy} is {number}).",
            env.Stderr.ToString().Trim());
        Assert.Equal("{}", env.Files[Chrome.Preferences()]);
    }

    /// <summary>Chrome uses the older policy only where the newer one is not set, even when the older one is the machine's.</summary>
    [Fact]
    internal void BrowserSignin_wins_over_SigninAllowed()
    {
        var env = With(true, "{}");
        env.Registry.Set(new(RegistryRoot.LocalMachine, Chrome.PolicyKey, "SigninAllowed"), new DwordData(0));
        env.Registry.Set(new(RegistryRoot.CurrentUser, Chrome.PolicyKey, "BrowserSignin"), new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
    }

    [Fact]
    internal void A_BrowserSignin_settle_does_not_know_is_an_error()
    {
        var env = With(true, "{}");
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, Chrome.PolicyKey, "BrowserSignin");
        env.Registry.Set(policy, new DwordData(3));

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Contains($"{policy} holds", env.Stderr.ToString(), StringComparison.Ordinal);
    }
}
