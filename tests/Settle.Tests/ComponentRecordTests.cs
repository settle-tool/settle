using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Reading components from the records that Windows' servicing keeps in the registry, which takes milliseconds where DISM takes
/// seconds. DISM fails every read here unless a test lets it answer, so a pass proves that it was not asked.
/// </summary>
public class ComponentRecordTests
{
    const string Servicing = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing";
    const string WorkFolders = "WorkFolders-Client";
    const string InternetPrinting = "Printing-Foundation-InternetPrinting-Client";
    const string Printing = "Printing-Foundation-Features";
    const string Ise = "Microsoft.Windows.PowerShell.ISE";
    const string IseKey = "windows-machine:optionalFeatures.windowsPowerShellIse";
    const uint Resolved = 32, Staged = 64, Superseded = 80, InstallPending = 96, Installed = 112;

    static FakeEnvironment With(string group, string key, bool wanted)
    {
        var env = new FakeEnvironment { Elevated = true };
        env.Components.FailReads = true;
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "{{group}}": { "{{key}}": {{(wanted ? "true" : "false")}} } }
            """;
        Capability(env, "OpenSSH.Client", ("OpenSSH-Client-Package~31bf3856ad364e35~amd64~~10.0.26100.1", Installed));
        return env;
    }

    static FakeEnvironment WithIse(bool wanted) => With("optionalFeatures", "windowsPowerShellIse", wanted);
    static FakeEnvironment WithWorkFolders(bool wanted) => With("windowsFeatures", "workFoldersClient", wanted);

    /// <summary>Records that a feature was turned on or off, as Windows does once anything has changed it.</summary>
    static void Select(FakeEnvironment env, string feature, uint selection) =>
        env.Registry.Set(new(RegistryRoot.LocalMachine, $@"{Servicing}\Notifications\OptionalFeatures\{feature}", "Selection"), new DwordData(selection));

    /// <summary>Records a capability's packages, each with its state.</summary>
    static void Capability(FakeEnvironment env, string name, params (string Package, uint State)[] packages)
    {
        env.Registry.AddKey(RegistryRoot.LocalMachine, $@"{Servicing}\CapabilityIndex\{name}");
        foreach (var (package, state) in packages)
        {
            env.Registry.Set(new(RegistryRoot.LocalMachine, $@"{Servicing}\CapabilityIndex\{name}", package), new DwordData(0));
            env.Registry.Set(new(RegistryRoot.LocalMachine, $@"{Servicing}\Packages\{package}", "CurrentState"), new DwordData(state));
        }
    }

    static string IsePackage(string version, string language = "") => $"PowerShell-ISE-FOD-Package~31bf3856ad364e35~amd64~{language}~{version}";

    static void AssertReads(bool value, Func<bool, FakeEnvironment> with)
    {
        var env = with(value);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
        Assert.Empty(env.Components.Reads);
        Assert.False(env.Components.IsOpen);
    }

    static void AssertAsksDism(FakeEnvironment env)
    {
        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Contains("DISM failed", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void A_feature_that_was_ever_changed_is_read_from_its_record(uint selection, bool on) => AssertReads(on, wanted =>
    {
        var env = WithWorkFolders(wanted);
        Select(env, WorkFolders, selection);
        return env;
    });

    /// <summary>A feature nobody changed has its package's default, which the registry does not say.</summary>
    [Fact]
    public void A_feature_without_a_record_is_read_through_DISM() => AssertAsksDism(WithWorkFolders(false));

    [Fact]
    public void A_record_settle_does_not_understand_is_not_trusted()
    {
        var env = WithWorkFolders(false);
        Select(env, WorkFolders, 2);
        AssertAsksDism(env);
    }

    /// <summary>A feature is on only while its parent is, and what the child's record says then was not observed.</summary>
    [Fact]
    public void A_feature_recorded_as_on_under_a_parent_recorded_as_off_is_read_through_DISM()
    {
        var env = With("windowsFeatures", "internetPrintingClient", true);
        Select(env, InternetPrinting, 1);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));

        Select(env, Printing, 0);
        AssertAsksDism(env);
    }

    /// <summary>An update leaves the packages it replaced behind, as superseded or staged.</summary>
    [Fact]
    public void A_capability_is_there_when_a_package_of_it_is_installed() => AssertReads(true, wanted =>
    {
        var env = WithIse(wanted);
        Capability(env, Ise, (IsePackage("10.0.26100.1"), Superseded), (IsePackage("10.0.26100.2"), Installed), (IsePackage("10.0.26100.2", "en-US"), Installed));
        return env;
    });

    [Fact]
    public void A_capability_with_no_installed_package_is_not_there() => AssertReads(false, wanted =>
    {
        var env = WithIse(wanted);
        Capability(env, Ise, (IsePackage("10.0.26100.1"), Superseded), (IsePackage("10.0.26100.2"), Staged));
        return env;
    });

    [Fact]
    public void A_capability_that_is_not_listed_is_not_there() => AssertReads(false, WithIse);

    /// <summary>The list has names without the version, so only a whole name may match, except where the name has a build number.</summary>
    [Fact]
    public void A_capability_is_found_by_its_whole_name()
    {
        AssertReads(false, wanted =>
        {
            var env = WithIse(wanted);
            Capability(env, Ise + "Extra", (IsePackage("10.0.26100.1"), Installed));
            return env;
        });
        AssertReads(true, wanted =>
        {
            var env = With("optionalFeatures", "facialRecognition", wanted);
            Capability(env, "Hello.Face.20134", ("Hello-Face-Package~31bf3856ad364e35~amd64~~10.0.26100.1", Installed));
            return env;
        });
    }

    [Theory]
    [InlineData(Resolved)]
    [InlineData(InstallPending)]
    public void A_package_in_a_state_settle_does_not_know_is_read_through_DISM(uint state)
    {
        var env = WithIse(false);
        Capability(env, Ise, (IsePackage("10.0.26100.1"), state));
        AssertAsksDism(env);
    }

    [Fact]
    public void A_capability_with_only_a_language_installed_is_read_through_DISM()
    {
        var env = WithIse(false);
        Capability(env, Ise, (IsePackage("10.0.26100.1"), Staged), (IsePackage("10.0.26100.1", "en-US"), Installed));
        AssertAsksDism(env);
    }

    [Fact]
    public void Several_installed_capabilities_that_match_are_read_through_DISM()
    {
        var env = With("optionalFeatures", "facialRecognition", false);
        Capability(env, "Hello.Face.20134", ("Hello-Face-Package~31bf3856ad364e35~amd64~~10.0.26100.1", Installed));
        Capability(env, "Hello.Face.18967", ("Hello-Face-Old-Package~31bf3856ad364e35~amd64~~10.0.26100.1", Installed));
        AssertAsksDism(env);
    }

    /// <summary>A build that keeps no such list would otherwise look as if it had no capabilities.</summary>
    [Fact]
    public void Without_a_list_of_capabilities_DISM_is_asked()
    {
        var env = WithIse(false);
        env.Registry.DeleteKey(RegistryRoot.LocalMachine, $@"{Servicing}\CapabilityIndex");
        AssertAsksDism(env);
    }

    /// <summary>DISM tells a change that waits for a restart from a settled one.</summary>
    [Fact]
    public void While_any_change_waits_for_a_restart_DISM_is_asked()
    {
        foreach (var env in (FakeEnvironment[])[WithWorkFolders(false), WithIse(false)])
        {
            Select(env, WorkFolders, 0);
            env.Registry.AddKey(RegistryRoot.LocalMachine, $@"{Servicing}\PackagesPending\Some-Package~31bf3856ad364e35~amd64~~10.0.26100.1");
            AssertAsksDism(env);
        }
    }

    /// <summary>The registry does not list what could be added, so only DISM knows whether this PC offers a capability.</summary>
    [Fact]
    public void A_capability_that_is_wanted_but_not_there_is_looked_up_through_DISM()
    {
        var env = WithIse(true);
        env.Components.FailReads = false;
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        Assert.Equal($"{IseKey}: this PC does not have the feature, so true cannot take effect.", env.Stderr.ToString().Trim());

        env.Components.Capabilities[Ise + "~~~~0.0.1.0"] = ComponentState.NotPresent;
        env.ClearOutput();
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        Assert.Equal($"{IseKey}: is false; the file wants true.", env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Apply_changes_through_DISM_what_the_registry_shows()
    {
        var env = WithIse(false);
        env.Components.FailReads = false;
        env.Components.Capabilities[Ise + "~~~~0.0.1.0"] = ComponentState.Installed;
        Capability(env, Ise, (IsePackage("10.0.26100.1"), Installed));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal([$"remove {Ise}~~~~0.0.1.0"], env.Components.Changes);
    }

    [Fact]
    public void Restore_reports_that_DISM_failed_and_keeps_the_original()
    {
        var env = WithIse(false);
        env.Components.FailReads = false;
        env.Components.Capabilities[Ise + "~~~~0.0.1.0"] = ComponentState.Installed;
        Capability(env, Ise, (IsePackage("10.0.26100.1"), Installed));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));

        Capability(env, Ise, (IsePackage("10.0.26100.1"), Staged));
        env.Components.FailReads = true;
        env.ClearOutput();
        Assert.Equal(ExitCodes.Error, env.Run("restore"));
        Assert.Contains($"{IseKey}: cannot tell the current value: DISM failed", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }
}
