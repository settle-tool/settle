using Settle.Results;

namespace Settle.Tests;

/// <summary>
/// profile.search.engines: the built-in engines a profile has, rows of the keywords table in its Web Data database. settle
/// deletes an engine's rows for false, and for true has the browser add its missing built-in engines again at its next launch.
/// </summary>
public class SearchEngineTests
{
    static string WebData(ChromiumTests.Browser browser) => $@"{browser.UserData}\Default\Web Data";

    static string SecurePreferences(ChromiumTests.Browser browser) => $@"{browser.UserData}\Default\Secure Preferences";

    static string Chosen(int prepopulateId) =>
        $$$$"""{"default_search_provider_data":{"template_url_data":{"keyword":"e.com","prepopulate_id":{{{{prepopulateId}}}},"short_name":"Engine"}}}""";

    /// <summary>The engines each browser lists in Windows Sandbox, by the ID each has in its built-in list.</summary>
    static int[] Stock(string type) => type == "edge" ? [1, 2, 3] : [1, 3, 2];

    /// <summary>An installed browser whose last-used profile has these built-in engines, and a file asking for these engines.</summary>
    static FakeEnvironment With(string type, string engines, int[] rows, string preferences = "{}")
    {
        var b = ChromiumTests.Named(type);
        var env = ChromiumTests.With(b, "true", preferences);
        env.Files[WebData(b)] = "(SQLite)";
        env.SearchEngines.Rows[WebData(b)] = [.. rows];
        env.SearchEngines.Versions[WebData(b)] = 216;
        env.Files["b.json"] = $$"""{ "$schema": "{{b.Schema}}", "profile": { "search": { "engines": { {{engines}} } } } }""";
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
    public void An_engine_is_true_while_a_row_has_its_ID(string type, string id, int prepopulateId)
    {
        Assert.Equal(ExitCodes.Success, With(type, $"\"{id}\": true", [prepopulateId, 0]).Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, With(type, $"\"{id}\": false", [0, 4]).Run("check", "b.json"));

        var missing = With(type, $"\"{id}\": true", [0]);
        Assert.Equal(ExitCodes.Incomplete, missing.Run("check", "b.json"));
        Assert.Equal($"{type}:profile.search.engines.{id}: is false; the file wants true.", missing.Stderr.ToString().Trim());
    }

    [Theory]
    [MemberData(nameof(ChromiumTests.Browsers), MemberType = typeof(ChromiumTests))]
    public void False_deletes_the_engines_rows_and_restore_has_the_browser_add_it_again(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = With(type, "\"yahoo\": false", Stock(type));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(Stock(type).Where(id => id != 2), env.SearchEngines.Rows[WebData(b)]);
        Assert.Equal(["delete 2"], env.SearchEngines.Changes);
        Assert.True(env.Files.ContainsKey(b.State()));
        Assert.Empty(env.Held);
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Single(env.SearchEngines.Changes);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(["delete 2", "add missing at next launch"], env.SearchEngines.Changes);
        Assert.Equal(215, env.SearchEngines.Versions[WebData(b)]);
        Assert.False(env.Files.ContainsKey(b.State()));
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>The browser adds every missing built-in engine at its next launch, so check sees the engine missing until then.</summary>
    [Theory]
    [MemberData(nameof(ChromiumTests.Browsers), MemberType = typeof(ChromiumTests))]
    public void True_has_the_browser_add_its_missing_engines_at_its_next_launch(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = With(type, "\"yahoo\": true", [1, 3]);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "b.json"));
        Assert.Contains($"{type}:profile.search.engines.yahoo: false -> true", env.Stdout.ToString(), StringComparison.Ordinal);
        Assert.Equal(["add missing at next launch"], env.SearchEngines.Changes);
        Assert.Equal(215, env.SearchEngines.Versions[WebData(b)]);
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));

        env.SearchEngines.Rows[WebData(b)].Add(2); // the browser's next launch
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(["add missing at next launch", "delete 2"], env.SearchEngines.Changes);
        Assert.False(env.Files.ContainsKey(b.State()));
    }

    /// <summary>The browser adds the default engine's row again at once, so settle never deletes it.</summary>
    [Theory]
    [InlineData("chrome", "google", null)]
    [InlineData("edge", "bing", null)]
    [InlineData("chrome", "yahoo", 2)]
    [InlineData("edge", "google", 3)]
    public void False_cannot_take_effect_for_the_default_engine(string type, string id, int? chosen)
    {
        var b = ChromiumTests.Named(type);
        var env = With(type, $"\"{id}\": false", Stock(type));
        if (chosen is { } prepopulateId)
            env.Files[SecurePreferences(b)] = Chosen(prepopulateId);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            $"{type}:profile.search.engines.{id}: \"{id}\" is the default search engine, so false cannot take effect. "
                + $"Choose another default search engine in {b.Name}, then run settle again.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.SearchEngines.Changes);
        Assert.False(env.Files.ContainsKey(b.State()));

        env.ClearOutput();
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Contains("is the default search engine, so false cannot take effect", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("chrome", "google", 3)]
    [InlineData("edge", "bing", 3)]
    [InlineData("chrome", "google", 0)]
    public void Another_default_lets_settle_delete_the_engine(string type, string id, int chosen)
    {
        var b = ChromiumTests.Named(type);
        var env = With(type, $"\"{id}\": false", Stock(type));
        env.Files[SecurePreferences(b)] = Chosen(chosen);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Single(env.SearchEngines.Changes);
    }

    /// <summary>Restoring false would delete the engine, which settle never does while it is the default, so restore keeps the original, as apply does.</summary>
    [Fact]
    public void Restoring_false_for_the_default_engine_says_to_choose_another()
    {
        var b = ChromiumTests.Named("chrome");
        var env = With("chrome", "\"bing\": true", [1, 2]);
        env.Files[SecurePreferences(b)] = Chosen(1);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        env.SearchEngines.Rows[WebData(b)].Add(3);
        env.Files[SecurePreferences(b)] = Chosen(3);

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Equal(
            "chrome:profile.search.engines.bing: \"bing\" is the default search engine, so false cannot take effect. "
                + "Choose another default search engine in Chrome, then run settle again.",
            env.Stderr.ToString().Trim());
        Assert.Equal(["add missing at next launch"], env.SearchEngines.Changes);
    }

    [Theory]
    [MemberData(nameof(ChromiumTests.Browsers), MemberType = typeof(ChromiumTests))]
    public void Settle_changes_nothing_while_the_browser_runs(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = With(type, "\"yahoo\": false", Stock(type));
        env.HeldElsewhere.Add(b.Lockfile);

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json")); // reads what the browser last saved
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Contains($"{b.Name} is running, so settle changed nothing.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.SearchEngines.Changes);
    }

    /// <summary>Search engines sync with the browser's settings, so a signed-in profile needs --allow-sync.</summary>
    [Theory]
    [MemberData(nameof(ChromiumTests.Browsers), MemberType = typeof(ChromiumTests))]
    public void A_signed_in_profile_needs_allow_sync(string type)
    {
        var env = With(type, "\"yahoo\": false", Stock(type), """{"account_info":[{}]}""");

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            $"{type}:profile.search.engines.yahoo: this setting syncs, so changing it may change it on your other devices too. Add --allow-sync to allow that.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.SearchEngines.Changes);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-sync", "b.json"));
        Assert.Single(env.SearchEngines.Changes);
    }

    [Theory]
    [MemberData(nameof(ChromiumTests.Browsers), MemberType = typeof(ChromiumTests))]
    public void A_profile_without_Web_Data_needs_the_browser_to_run_once(string type)
    {
        var b = ChromiumTests.Named(type);
        var env = With(type, "\"yahoo\": false", Stock(type));
        env.Files.Remove(WebData(b));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal($"{b.Name} has no profile on this account yet. Open and close {b.Name} once, then run settle again.", env.Stderr.ToString().Trim());
    }

    [Fact]
    public void A_database_settle_cannot_read_is_an_error()
    {
        var b = ChromiumTests.Named("edge");
        var env = With("edge", "\"yahoo\": false", Stock("edge"));
        env.SearchEngines.FailReads = true;

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Equal(
            $"edge:profile.search.engines.yahoo: cannot tell the current value: SQLite error 11 (database disk image is malformed) in {WebData(b)}.",
            env.Stderr.ToString().Trim());
    }
}
