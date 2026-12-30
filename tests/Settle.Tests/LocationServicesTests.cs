using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>windows-machine locationServices, which settle reads from the registry but cannot change, against an in-memory registry.</summary>
public class LocationServicesTests
{
    internal static readonly RegistryValueName Consent = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value");

    static FakeEnvironment With(string value, string? stored, string? policy = null, uint data = 0)
    {
        var env = new FakeEnvironment { Elevated = true };
        if (stored is not null)
            env.Registry.Set(Consent, new StringData(stored));
        if (policy is not null)
            env.Registry.Set(RegistrySettingTests.Parse($@"HKLM\SOFTWARE\Policies\Microsoft\Windows\{policy}=-").Single().Name, new DwordData(data));
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "locationServices": {{value}} }
            """;
        return env;
    }

    [Theory]
    [InlineData("Allow", "true")]
    [InlineData("Deny", "false")]
    public void Check_reads_the_registry(string stored, string value)
    {
        Assert.Equal(ExitCodes.Success, With(value, stored).Run("check", "m.json"));
        Assert.Equal(ExitCodes.Incomplete, With(value == "true" ? "false" : "true", stored).Run("check", "m.json"));
    }

    /// <summary>Windows ignores the value when another program writes it, so settle leaves it alone.</summary>
    [Theory]
    [InlineData("Allow", "false")]
    [InlineData("Deny", "true")]
    public void Apply_lists_the_steps_and_changes_nothing(string stored, string value)
    {
        var env = With(value, stored);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "m.json"));
        Assert.Contains($"settle cannot change this to {value}, so do it by hand", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains("Location services", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.SettingsApp.Flips);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    /// <summary>Every PC at hand stores one of the two, so settle does not guess what anything else means.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("Prompt")]
    public void Anything_else_is_an_error(string? stored)
    {
        var env = With("false", stored);

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Contains("windows-machine:locationServices: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_policy_can_force_location_off()
    {
        Assert.Equal(ExitCodes.Success, With("false", "Allow", "LocationAndSensors DisableLocation", 1).Run("check", "m.json"));
        var on = With("true", "Allow", "LocationAndSensors DisableLocation", 1);
        Assert.Equal(ExitCodes.Incomplete, on.Run("check", "m.json"));
        Assert.Contains("a policy keeps true from taking effect", on.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, With("true", "Allow", "LocationAndSensors DisableLocation", 0).Run("check", "m.json"));
    }

    /// <summary>The policy is about apps, but it also greys the switch out, so the steps would lead nowhere.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_policy_about_apps_locks_the_switch_as_it_is(uint data)
    {
        Assert.Equal(ExitCodes.Success, With("true", "Allow", "AppPrivacy LetAppsAccessLocation", data).Run("check", "m.json"));
        var off = With("false", "Allow", "AppPrivacy LetAppsAccessLocation", data);
        Assert.Equal(ExitCodes.Incomplete, off.Run("check", "m.json"));
        Assert.Contains("a policy keeps false from taking effect", off.Stderr.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("policy", RunCheck(With("false", "Allow", "AppPrivacy LetAppsAccessLocation", 0)), StringComparison.Ordinal);
    }

    static string RunCheck(FakeEnvironment env)
    {
        env.Run("check", "m.json");
        return env.Stderr.ToString();
    }
}
