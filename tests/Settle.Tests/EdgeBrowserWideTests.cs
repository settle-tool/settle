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
    ];

    static FakeEnvironment With(Pref p, string value, string localState)
    {
        var env = new FakeEnvironment();
        ChromiumTests.Install(env, Edge);
        env.Files[Edge.LocalState] = localState;
        env.Files[Edge.Preferences()] = "{}";
        env.Files["b.json"] = $$"""{ "$schema": "{{Edge.Schema}}", "browser": { "{{p.Key}}": {{value}} } }""";
        return env;
    }

    /// <summary>Both are on in a new profile, which stores nothing for them.</summary>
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
}
