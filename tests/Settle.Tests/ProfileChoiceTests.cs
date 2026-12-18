using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>Chrome's profile preferences stored as numbers that stand for choices: siteSettings.location and preloadPages.</summary>
public class ProfileChoiceTests
{
    static readonly ChromiumTests.Browser Chrome = ChromiumTests.Named("chrome");

    static FakeEnvironment With(string settings, string preferences)
    {
        var env = ChromiumTests.With(Chrome, "true", preferences);
        env.Files["b.json"] = $$"""{ "$schema": "{{Chrome.Schema}}", "profile": {{{settings}}} }""";
        return env;
    }

    const string Location = "profile.default_content_setting_values.geolocation";

    static string Geolocation(int value) => "{\"profile\":{\"default_content_setting_values\":{\"geolocation\":" + value + "}}}";

    static string Prediction(int value) => "{\"net\":{\"network_prediction_options\":" + value + "}}";

    [Theory]
    [InlineData("\"ask\"", null)]
    [InlineData("\"ask\"", 3)]
    [InlineData("\"block\"", 2)]
    public void Location_reads_what_Chrome_stores(string value, int? stored)
    {
        var env = With($"\"siteSettings\": {{ \"location\": {value} }}", stored is { } s ? Geolocation(s) : "{}");

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
    }

    [Fact]
    public void Location_applies_and_restores()
    {
        var env = With("\"siteSettings\": { \"location\": \"block\" }", "{}");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "b.json"));
        Assert.Equal("chrome:profile.siteSettings.location: is \"ask\"; the file wants \"block\".", env.Stderr.ToString().Trim());
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(Geolocation(2), env.Files[Chrome.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"profile":{"default_content_setting_values":{}}}""", env.Files[Chrome.Preferences()]);

        env.Files["b.json"] = env.Files["b.json"].Replace("block", "ask", StringComparison.Ordinal);
        env.Files[Chrome.Preferences()] = Geolocation(2);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(Geolocation(3), env.Files[Chrome.Preferences()]);
    }

    /// <summary>Chrome's page offers only asking and blocking; allowing every site is for policies.</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("\"2\"")]
    public void Location_values_Chromes_page_cannot_set_are_errors(string stored)
    {
        var env = With("\"siteSettings\": { \"location\": \"block\" }", "{\"profile\":{\"default_content_setting_values\":{\"geolocation\":" + stored + "}}}");

        Assert.Equal(ExitCodes.Error, env.Run("apply", "b.json"));
        Assert.Equal(
            $"chrome:profile.siteSettings.location: cannot tell the current value: {Location} in {Chrome.Preferences()} is {stored}; expected 2 or 3.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Location_does_not_sync()
    {
        var preferences = $$"""{"account_values":{{Geolocation(3)}},"account_info":[{}]}""";
        var env = With("\"siteSettings\": { \"location\": \"block\" }", preferences);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("{\"profile\":{\"default_content_setting_values\":{\"geolocation\":2}},\"account_values\":" + Geolocation(3) + ",\"account_info\":[{}]}", env.Files[Chrome.Preferences()]);
    }

    [Theory]
    [InlineData(1u, "\"allow\"", "\"block\"")]
    [InlineData(1u, "\"allow\"", "\"ask\"")]
    [InlineData(2u, "\"block\"", "\"ask\"")]
    [InlineData(3u, "\"ask\"", "\"block\"")]
    internal void A_location_policy_conflicts_with_every_other_value(uint policy, string forced, string value)
    {
        var env = With($"\"siteSettings\": {{ \"location\": {value} }}", "{}");
        var name = new RegistryValueName(RegistryRoot.CurrentUser, Chrome.PolicyKey, "DefaultGeolocationSetting");
        env.Registry.Set(name, new DwordData(policy));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal($"chrome:profile.siteSettings.location: a policy keeps {value} from taking effect ({name} is {policy}).", env.Stderr.ToString().Trim());
        Assert.NotEqual(forced, value);
    }

    [Theory]
    [InlineData("\"standard\"", null)]
    [InlineData("\"standard\"", 0)]
    [InlineData("\"standard\"", 1)]
    [InlineData("false", 2)]
    [InlineData("\"extended\"", 3)]
    public void Preloading_reads_what_Chrome_stores(string value, int? stored)
    {
        var env = With($"\"preloadPages\": {value}", stored is { } s ? Prediction(s) : "{}");

        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
    }

    [Theory]
    [InlineData("false", 2)]
    [InlineData("\"extended\"", 3)]
    [InlineData("\"standard\"", 0)]
    public void Preloading_applies_the_number_Chromes_page_writes(string value, int written)
    {
        var env = With($"\"preloadPages\": {value}", Prediction(written == 2 ? 3 : 2));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal(Prediction(written), env.Files[Chrome.Preferences()]);
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(Prediction(written == 2 ? 3 : 2), env.Files[Chrome.Preferences()]);
    }

    [Fact]
    public void Preloading_syncs()
    {
        var preferences = $$"""{"account_values":{{Prediction(0)}},"account_info":[{}]}""";
        var env = With("\"preloadPages\": false", preferences);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Contains("--allow-sync", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--allow-sync", "b.json"));
        Assert.Equal($$"""{"account_values":{{Prediction(2)}},"account_info":[{}]}""", env.Files[Chrome.Preferences()]);
    }

    [Fact]
    public void An_unknown_preloading_number_is_an_error()
    {
        var env = With("\"preloadPages\": false", Prediction(4));

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Equal(
            $"chrome:profile.preloadPages: cannot tell the current value: net.network_prediction_options in {Chrome.Preferences()} is 4; expected 0, 1, 2, or 3.",
            env.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData(0u, "false")]
    [InlineData(1u, "\"extended\"")]
    [InlineData(2u, "\"standard\"")]
    internal void A_preloading_policy_conflicts_with_the_other_values(uint policy, string value)
    {
        var env = With($"\"preloadPages\": {value}", "{}");
        var name = new RegistryValueName(RegistryRoot.LocalMachine, Chrome.PolicyKey, "NetworkPredictionOptions");
        env.Registry.Set(name, new DwordData(policy));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal($"chrome:profile.preloadPages: a policy keeps {value} from taking effect ({name} is {policy}).", env.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData("true", "must be false or one of \"standard\", \"extended\"")]
    [InlineData("\"allow\"", "must be one of \"ask\", \"block\"")]
    public void Files_name_the_choices(string value, string message)
    {
        var key = value == "true" ? "\"preloadPages\": true" : $"\"siteSettings\": {{ \"location\": {value} }}";
        var env = With(key, "{}");

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Contains(message, env.Stderr.ToString(), StringComparison.Ordinal);
    }
}
