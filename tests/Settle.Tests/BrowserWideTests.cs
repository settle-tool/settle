using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>Browser-wide settings, which the browser keeps in Local State, through browser.backgroundApps.</summary>
public class BrowserWideTests
{
    static readonly ChromiumTests.Browser Chrome = ChromiumTests.Named("chrome");

    static string State => $@"{FakeEnvironment.UserStateFolder}\chrome.state.json";

    /// <summary>An installed Chrome with this Local State and a profile, and a file asking for backgroundApps.</summary>
    static FakeEnvironment With(string value, string? localState)
    {
        var env = new FakeEnvironment();
        ChromiumTests.Install(env, Chrome);
        if (localState is not null)
            env.Files[Chrome.LocalState] = localState;
        env.Files[Chrome.Preferences()] = "{}";
        env.Files["b.json"] = $$$"""{ "$schema": "{{{Chrome.Schema}}}", "browser": { "backgroundApps": {{{value}}} } }""";
        return env;
    }

    [Fact]
    public void Apply_changes_one_preference_and_nothing_else()
    {
        var env = With("false", """{"a":1.0,"background_mode":{"enabled":true},"z":"\u003C"}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"a":1.0,"background_mode":{"enabled":false},"z":"\u003C"}""", env.Files[Chrome.LocalState]);
        Assert.Equal("{}", env.Files[Chrome.Preferences()]);
        Assert.Empty(env.Stdout.ToString());
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>Chrome runs background apps unless told otherwise.</summary>
    [Fact]
    public void An_absent_preference_is_on()
    {
        var on = With("true", """{"profile":{}}""");
        Assert.Equal(ExitCodes.Success, on.Run("apply", "b.json"));
        Assert.Equal("""{"profile":{}}""", on.Files[Chrome.LocalState]);

        var off = With("false", """{"profile":{}}""");
        Assert.Equal(ExitCodes.Incomplete, off.Run("check", "b.json"));
        Assert.Equal("chrome:browser.backgroundApps: is true; the file wants false.", off.Stderr.ToString().Trim());
    }

    [Fact]
    public void Apply_adds_the_objects_a_preference_is_in_and_restore_removes_the_preference()
    {
        var env = With("false", """{"profile":{}}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("""{"background_mode":{"enabled":false},"profile":{}}""", env.Files[Chrome.LocalState]);
        Assert.Equal(ExitCodes.Success, env.Run("check", "b.json"));
        Assert.Equal(
            $$"""
            {
              "original": {
                "$schema": "{{Chrome.Schema}}"
              },
              "applied": {
                "$schema": "{{Chrome.Schema}}",
                "browser": {
                  "backgroundApps": false
                }
              }
            }

            """.ReplaceLineEndings("\n"),
            env.Files[State]);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("""{"background_mode":{},"profile":{}}""", env.Files[Chrome.LocalState]);
        Assert.False(env.Files.ContainsKey(State));
    }

    /// <summary>Browser-wide settings belong to no profile, so output names none.</summary>
    [Fact]
    public void Verbose_names_no_profile()
    {
        var env = With("false", "{}");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "b.json"));
        Assert.Equal("chrome:browser.backgroundApps: true -> false", env.Stdout.ToString().Trim());
    }

    [Theory]
    [InlineData("""{"background_mode":{"enabled":0}}""", "background_mode.enabled in {0} is 0; expected true or false.")]
    [InlineData("""{"background_mode":true}""", "background_mode in {0} is true; expected an object.")]
    public void A_preference_settle_does_not_understand_is_an_error(string localState, string message)
    {
        var env = With("false", localState);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "b.json"));
        Assert.Equal(
            $"chrome:browser.backgroundApps: cannot tell the current value: {string.Format(null, message, Chrome.LocalState)}",
            env.Stderr.ToString().Trim());
        Assert.Equal(localState, env.Files[Chrome.LocalState]);
    }

    [Fact]
    public void A_running_browser_stops_the_run_before_any_write()
    {
        var env = With("false", "{}");
        env.HeldElsewhere.Add(Chrome.Lockfile);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.StartsWith("Chrome is running, so settle changed nothing.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal("{}", env.Files[Chrome.LocalState]);
        Assert.False(env.Files.ContainsKey(State));
    }

    [Fact]
    public void A_browser_that_never_ran_must_be_opened_once()
    {
        var env = With("false", null);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            "Chrome has no profile on this account yet. Open and close Chrome once, then run settle again.",
            env.Stderr.ToString().Trim());
        Assert.False(env.Files.ContainsKey(Chrome.LocalState));
    }

    [Fact]
    public void Without_the_browser_only_off_is_satisfied()
    {
        var env = new FakeEnvironment();
        env.Files["b.json"] = $$"""{ "$schema": "{{Chrome.Schema}}", "browser": { "backgroundApps": false } }""";
        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));

        env.Files["b.json"] = env.Files["b.json"].Replace("false", "true", StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Contains("does not have the feature", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_profile_does_not_matter()
    {
        var env = With("false", """{"profile":{"last_used":"Profile 2"}}""");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Contains("\"background_mode\":{\"enabled\":false}", env.Files[Chrome.LocalState], StringComparison.Ordinal);
    }

    [Fact]
    public void Both_sections_in_one_file_keep_separate_state()
    {
        var env = With("false", "{}");
        env.Files["b.json"] = $$"""{ "$schema": "{{Chrome.Schema}}", "browser": { "backgroundApps": false }, "profile": { "doNotTrack": true } }""";

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.True(env.Files.ContainsKey(State));
        Assert.True(env.Files.ContainsKey(Chrome.State()));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal("{\"background_mode\":{}}", env.Files[Chrome.LocalState]);
        Assert.Equal("{}", env.Files[Chrome.Preferences()]);
    }

    // The policy that controls it; the machine's wins over the user's.

    static readonly RegistryValueName MachinePolicy = new(RegistryRoot.LocalMachine, Chrome.PolicyKey, "BackgroundModeEnabled");
    static readonly RegistryValueName UserPolicy = new(RegistryRoot.CurrentUser, Chrome.PolicyKey, "BackgroundModeEnabled");

    [Fact]
    public void A_policy_conflicts_with_the_other_value()
    {
        var env = With("false", "{}");
        env.Registry.Set(UserPolicy, new DwordData(1));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "b.json"));
        Assert.Equal(
            $"chrome:browser.backgroundApps: a policy keeps false from taking effect ({UserPolicy} is 1).",
            env.Stderr.ToString().Trim());
        Assert.Equal("{}", env.Files[Chrome.LocalState]);
    }

    [Fact]
    public void The_machines_policy_wins()
    {
        var env = With("false", "{}");
        env.Registry.Set(MachinePolicy, new DwordData(0));
        env.Registry.Set(UserPolicy, new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "b.json"));
        Assert.Equal("{}", env.Files[Chrome.LocalState]);
    }

    [Fact]
    public void An_unknown_policy_value_is_an_error()
    {
        var env = With("false", "{}");
        env.Registry.Set(MachinePolicy, new StringData("0"));

        Assert.Equal(ExitCodes.Error, env.Run("check", "b.json"));
        Assert.Contains($"{MachinePolicy} holds ", env.Stderr.ToString(), StringComparison.Ordinal);
    }
}
