using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// profile.search.defaultEngine. The browser protects the choice with an integrity hash, so settle reads it and lists the steps
/// to change it.
/// </summary>
public class DefaultEngineTests
{
    static string Key(string type) => $"{type}:profile.search.defaultEngine";

    static string SecurePreferences(string type) => $@"{ChromiumTests.Named(type).UserData}\Default\Secure Preferences";

    static string Chosen(int prepopulateId, string name = "Engine") =>
        $$$"""{"default_search_provider_data":{"template_url_data":{"keyword":"e.com","prepopulate_id":{{{prepopulateId}}},"short_name":"{{{name}}}"}},"protection":{}}""";

    static FakeEnvironment With(string type, string value, string? securePreferences, string preferences = "{}")
    {
        var b = ChromiumTests.Named(type);
        var env = ChromiumTests.With(b, "true", preferences);
        if (securePreferences is not null)
            env.Files[SecurePreferences(type)] = securePreferences;
        env.Files["b.json"] = $$"""{ "$schema": "{{b.Schema}}", "profile": { "search": { "defaultEngine": {{value}} } } }""";
        return env;
    }

    [Theory]
    [InlineData("chrome", "google", 1)]
    [InlineData("chrome", "yahoo", 2)]
    [InlineData("chrome", "bing", 3)]
    [InlineData("chrome", "yandex", 15)]
    [InlineData("chrome", "duckDuckGo", 92)]
    [InlineData("chrome", "ecosia", 101)]
    [InlineData("chrome", "brave", 109)]
    [InlineData("edge", "bing", 1)]
    [InlineData("edge", "yahoo", 2)]
    [InlineData("edge", "google", 3)]
    [InlineData("edge", "yandex", 15)]
    [InlineData("edge", "duckDuckGo", 92)]
    public void Check_reads_the_engine_the_browser_chose(string type, string value, int prepopulateId)
    {
        Assert.Equal(ExitCodes.Success, With(type, $"\"{value}\"", Chosen(prepopulateId)).Run("check", "b.json"));
    }

    /// <summary>
    /// Chrome falls back to Google wherever its list of engines for the country has it, which is everywhere but China. Edge falls
    /// back to Bing.
    /// </summary>
    [Theory]
    [InlineData("chrome", "google", """{"protection":{}}""")]
    [InlineData("chrome", "google", null)]
    [InlineData("edge", "bing", """{"protection":{}}""")]
    [InlineData("edge", "bing", null)]
    public void Without_a_choice_the_browser_uses_its_fallback(string type, string value, string? securePreferences)
    {
        Assert.Equal(ExitCodes.Success, With(type, $"\"{value}\"", securePreferences).Run("check", "b.json"));
    }

    [Fact]
    public void Without_a_choice_Chrome_uses_Baidu_in_China()
    {
        var env = With("chrome", "\"google\"", "{}", """{"countryid_at_install":17230}""");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal($"{Key("chrome")}: is \"Baidu\"; the file wants \"google\".", env.Stderr.ToString().Trim());
    }

    /// <summary>An engine the user added has no ID in the browser's list. In Edge, which does not list Brave, Brave is one.</summary>
    [Theory]
    [InlineData("chrome", "Startpage")]
    [InlineData("edge", "Brave")]
    public void An_engine_settle_does_not_know_goes_by_its_name(string type, string name)
    {
        var env = With(type, "\"bing\"", Chosen(0, name));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal($"{Key(type)}: is \"{name}\"; the file wants \"bing\".", env.Stderr.ToString().Trim());
    }

    /// <summary>The user chooses the name of an engine they add, so it can be the same as one of the file's values.</summary>
    [Theory]
    [InlineData("chrome", "brave")]
    [InlineData("edge", "google")]
    public void An_added_engine_with_a_built_in_engines_name_is_not_that_engine(string type, string name)
    {
        var env = With(type, $"\"{name}\"", Chosen(0, name));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal($"{Key(type)}: is \"{name} (not built in)\"; the file wants \"{name}\".", env.Stderr.ToString().Trim());
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
    }

    /// <summary>Edge does not come with these engines, so a file cannot name them.</summary>
    [Theory]
    [InlineData("brave")]
    [InlineData("ecosia")]
    public void Edge_takes_only_the_engines_it_comes_with(string value)
    {
        var env = With("edge", $"\"{value}\"", Chosen(0));

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Contains("profile.search.defaultEngine", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Unknown key", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("chrome", "bing", 1)]
    [InlineData("edge", "google", 1)]
    public void Apply_lists_the_steps_and_changes_nothing(string type, string value, int chosen)
    {
        var env = With(type, $"\"{value}\"", Chosen(chosen));
        var before = env.Files[SecurePreferences(type)];

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "b.json"));
        Assert.StartsWith(
            $"{Key(type)}: settle cannot change this to \"{value}\", so do it by hand, in the profile \"Person 1\" (folder Default): Settings > ",
            env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, env.Files[SecurePreferences(type)]);
        Assert.False(env.Files.ContainsKey(ChromiumTests.Named(type).State()));
        Assert.Empty(env.Held);
    }

    [Theory]
    [InlineData("""{"default_search_provider_data":{"template_url_data":{"prepopulate_id":"3"}}}""")]
    [InlineData("""{"default_search_provider_data":{"template_url_data":7}}""")]
    [InlineData("""{"default_search_provider_data":{"template_url_data":{"keyword":"x"}}}""")]
    public void A_choice_settle_does_not_understand_is_an_error(string securePreferences)
    {
        var env = With("chrome", "\"bing\"", securePreferences);

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Contains($"{Key("chrome")}: cannot tell the current value: ", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains(SecurePreferences("chrome"), env.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The browser ignores the default search policies on a PC its organization does not manage, which settle cannot tell.</summary>
    [Theory]
    [InlineData("chrome", "google")]
    [InlineData("edge", "bing")]
    internal void A_default_search_policy_counts_as_a_conflict(string type, string value)
    {
        var env = With(type, $"\"{value}\"", null);
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, ChromiumTests.Named(type).PolicyKey, "DefaultSearchProviderEnabled");
        env.Registry.Set(policy, new DwordData(1));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Contains($"a policy keeps \"{value}\" from taking effect ({policy} is 1)", env.Stderr.ToString(), StringComparison.Ordinal);
    }
}
