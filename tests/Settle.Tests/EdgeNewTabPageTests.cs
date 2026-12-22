using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// The choices on Edge's new tab page: newTabPage.quickLinks, newTabPage.feed, and ads.newTabPage. The page is a website, with no
/// switch on Edge's settings pages, so while Edge syncs settings, which would undo an edit, they are left to the user.
/// </summary>
public class EdgeNewTabPageTests
{
    static readonly ChromiumTests.Browser Edge = ChromiumTests.Named("edge");

    static string Settings(string key, string value) =>
        key == "ads" ? $"\"ads\": {{ \"newTabPage\": {value} }}" : $"\"newTabPage\": {{ \"{key}\": {value} }}";

    static string Name(string key) => key == "ads" ? "ads.newTabPage" : $"newTabPage.{key}";

    static FakeEnvironment With(string key, string value, string preferences)
    {
        var env = ChromiumTests.With(Edge, "true", preferences);
        env.Files["b.json"] = $$"""{ "$schema": "{{Edge.Schema}}", "profile": {{{Settings(key, value)}}} }""";
        return env;
    }

    static string Ntp(string values) => $"{{\"ntp\":{{{values}}}}}";

    /// <summary>The feed counts only in the custom layout (3). The other layouts decide it themselves, whatever the feed's value says.</summary>
    [Theory]
    [InlineData("quickLinks", "\"oneRow\"", "")]
    [InlineData("quickLinks", "false", "\"quick_links_options\":0")]
    [InlineData("quickLinks", "\"oneRow\"", "\"quick_links_options\":1")]
    [InlineData("quickLinks", "\"twoRows\"", "\"quick_links_options\":2")]
    [InlineData("ads", "true", "")]
    [InlineData("ads", "true", "\"hide_default_top_sites\":false")]
    [InlineData("ads", "false", "\"hide_default_top_sites\":true")]
    [InlineData("feed", "\"compact\"", "")]
    [InlineData("feed", "\"compact\"", "\"news_feed_display\":\"off\"")]
    [InlineData("feed", "\"compact\"", "\"news_feed_display\":\"always\",\"layout_mode\":1")]
    [InlineData("feed", "false", "\"news_feed_display\":\"always\",\"layout_mode\":0")]
    [InlineData("feed", "\"expanded\"", "\"news_feed_display\":\"off\",\"layout_mode\":2")]
    [InlineData("feed", "false", "\"news_feed_display\":\"off\",\"layout_mode\":3")]
    [InlineData("feed", "\"compact\"", "\"news_feed_display\":\"peek\",\"layout_mode\":3")]
    [InlineData("feed", "\"expanded\"", "\"news_feed_display\":\"always\",\"layout_mode\":3")]
    public void Check_reads_what_the_page_shows(string key, string value, string stored)
    {
        var env = With(key, value, Ntp(stored));

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [InlineData("quickLinks", "false", "\"quick_links_options\":0")]
    [InlineData("quickLinks", "\"twoRows\"", "\"quick_links_options\":2")]
    [InlineData("ads", "false", "\"hide_default_top_sites\":true")]
    [InlineData("feed", "false", "\"news_feed_display\":\"off\",\"layout_mode\":3")]
    [InlineData("feed", "\"expanded\"", "\"news_feed_display\":\"always\",\"layout_mode\":3")]
    public void Apply_and_restore_round_trip_from_a_new_profile(string key, string value, string written)
    {
        var env = With(key, value, """{"a":1}""");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal($"{{\"ntp\":{{{written}}},\"a\":1}}", env.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"ntp":{},"a":1}""", env.Files[Edge.Preferences()]);
        Assert.False(env.Files.ContainsKey(Edge.State()));
    }

    [Fact]
    public void Restore_puts_back_a_feed_chosen_before()
    {
        var before = Ntp("\"news_feed_display\":\"peek\",\"layout_mode\":3");
        var env = With("feed", "false", before);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(Ntp("\"news_feed_display\":\"off\",\"layout_mode\":3"), env.Files[Edge.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(before, env.Files[Edge.Preferences()]);
    }

    [Theory]
    [InlineData("quickLinks", "\"quick_links_options\":3", "ntp.quick_links_options in {0} is 3; expected 0, 1, or 2.")]
    [InlineData("ads", "\"hide_default_top_sites\":1", "ntp.hide_default_top_sites in {0} is 1; expected true or false.")]
    [InlineData("feed", "\"layout_mode\":4", "ntp.layout_mode in {0} is 4; expected 0, 1, 2, or 3.")]
    [InlineData("feed", "\"layout_mode\":3", "ntp.news_feed_display in {0} is missing; expected \"off\", \"peek\", or \"always\".")]
    [InlineData("feed", "\"news_feed_display\":\"headings\",\"layout_mode\":3", "ntp.news_feed_display in {0} is \"headings\"; expected \"off\", \"peek\", or \"always\".")]
    public void Values_the_page_does_not_store_are_errors(string key, string stored, string message)
    {
        var env = With(key, "false", Ntp(stored));

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Equal(
            $"edge:profile.{Name(key)}: cannot tell the current value: {message.Replace("{0}", Edge.Preferences(), StringComparison.Ordinal)}",
            env.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData("quickLinks", "Quick links")]
    [InlineData("ads", "Show sponsored links")]
    [InlineData("feed", "Feed layout")]
    public void While_Edge_syncs_settings_they_are_manual(string key, string label)
    {
        const string preferences = """{"account_info":[{}],"a":1}""";
        var env = With(key, "false", preferences);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "--allow-sync", "b.json"));
        Assert.Equal(
            $"edge:profile.{Name(key)}: settle cannot change this to false, so do it by hand, in the profile \"Person 1\" (folder Default): "
            + $"New tab page > Page settings > {label} (edge://newtab).",
            env.Stderr.ToString().Trim());
        Assert.Equal(preferences, env.Files[Edge.Preferences()]);
        Assert.Empty(env.ChromiumUi.Switches);
    }

    /// <summary>The policies for the quick links and the feed only turn them off; the one for sponsored links says to hide them.</summary>
    [Theory]
    [InlineData("quickLinks", "\"twoRows\"", "NewTabPageQuickLinksEnabled", 0u, true)]
    [InlineData("quickLinks", "false", "NewTabPageQuickLinksEnabled", 1u, false)]
    [InlineData("feed", "\"expanded\"", "NewTabPageContentEnabled", 0u, true)]
    [InlineData("feed", "false", "NewTabPageContentEnabled", 1u, false)]
    [InlineData("ads", "true", "NewTabPageHideDefaultTopSites", 1u, true)]
    [InlineData("ads", "false", "NewTabPageHideDefaultTopSites", 0u, true)]
    internal void A_policy_conflicts_with_the_other_values(string key, string value, string name, uint number, bool conflicts)
    {
        var env = With(key, value, "{}");
        var policy = new RegistryValueName(RegistryRoot.LocalMachine, Edge.PolicyKey, name);
        env.Registry.Set(policy, new DwordData(number));

        Assert.Equal(conflicts ? ExitCodes.Incomplete : ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(
            conflicts ? $"edge:profile.{Name(key)}: a policy keeps {value} from taking effect ({policy} is {number})." : "",
            env.Stderr.ToString().Trim());
    }
}
