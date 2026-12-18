using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Chrome's profile.search.defaultEngine. Chrome protects the choice with an integrity hash, so settle reads it and lists the
/// steps to change it.
/// </summary>
public class DefaultEngineTests
{
    const string Key = "chrome:profile.search.defaultEngine";

    static readonly ChromiumTests.Browser Chrome = ChromiumTests.Named("chrome");
    static string SecurePreferences => $@"{Chrome.UserData}\Default\Secure Preferences";

    static string Chosen(int prepopulateId, string name = "Engine") =>
        $$$"""{"default_search_provider_data":{"template_url_data":{"keyword":"e.com","prepopulate_id":{{{prepopulateId}}},"short_name":"{{{name}}}"}},"protection":{}}""";

    static FakeEnvironment With(string value, string? securePreferences, string preferences = "{}")
    {
        var env = ChromiumTests.With(Chrome, "true", preferences);
        if (securePreferences is not null)
            env.Files[SecurePreferences] = securePreferences;
        env.Files["b.json"] = $$"""{ "$schema": "{{Chrome.Schema}}", "profile": { "search": { "defaultEngine": {{value}} } } }""";
        return env;
    }

    [Theory]
    [InlineData("\"google\"", 1)]
    [InlineData("\"yahoo\"", 2)]
    [InlineData("\"bing\"", 3)]
    [InlineData("\"yandex\"", 15)]
    [InlineData("\"duckDuckGo\"", 92)]
    public void Check_reads_the_engine_Chrome_chose(string value, int prepopulateId)
    {
        Assert.Equal(ExitCodes.Success, With(value, Chosen(prepopulateId)).Run("check", "b.json"));
    }

    /// <summary>Chrome falls back to Google wherever its list of engines for the country has it, which is everywhere but China.</summary>
    [Theory]
    [InlineData("""{"protection":{}}""")]
    [InlineData(null)]
    public void Without_a_choice_Chrome_uses_Google(string? securePreferences)
    {
        Assert.Equal(ExitCodes.Success, With("\"google\"", securePreferences).Run("check", "b.json"));
    }

    [Fact]
    public void Without_a_choice_Chrome_uses_Baidu_in_China()
    {
        var env = With("\"google\"", "{}", """{"countryid_at_install":17230}""");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal($"{Key}: is \"Baidu\"; the file wants \"google\".", env.Stderr.ToString().Trim());
    }

    [Fact]
    public void An_engine_settle_does_not_know_goes_by_its_name()
    {
        var env = With("\"bing\"", Chosen(0, "Startpage"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal($"{Key}: is \"Startpage\"; the file wants \"bing\".", env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Apply_lists_the_steps_and_changes_nothing()
    {
        var env = With("\"bing\"", Chosen(1));
        var before = env.Files[SecurePreferences];

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "b.json"));
        Assert.StartsWith(
            $"{Key}: settle cannot change this to \"bing\", so do it by hand, in the profile \"Person 1\" (folder Default): Settings > Search engine",
            env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, env.Files[SecurePreferences]);
        Assert.False(env.Files.ContainsKey(Chrome.State()));
        Assert.Empty(env.Held);
    }

    [Theory]
    [InlineData("""{"default_search_provider_data":{"template_url_data":{"prepopulate_id":"3"}}}""")]
    [InlineData("""{"default_search_provider_data":{"template_url_data":7}}""")]
    [InlineData("""{"default_search_provider_data":{"template_url_data":{"keyword":"x"}}}""")]
    public void A_choice_settle_does_not_understand_is_an_error(string securePreferences)
    {
        var env = With("\"bing\"", securePreferences);

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Contains($"{Key}: cannot tell the current value: ", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains(SecurePreferences, env.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Chrome ignores the default search policies on a PC its organization does not manage, which settle cannot tell.</summary>
    [Fact]
    internal void A_default_search_policy_counts_as_a_conflict()
    {
        var env = With("\"google\"", null);
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, Chrome.PolicyKey, "DefaultSearchProviderEnabled");
        env.Registry.Set(policy, new DwordData(1));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Contains($"a policy keeps \"google\" from taking effect ({policy} is 1)", env.Stderr.ToString(), StringComparison.Ordinal);
    }
}
