using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>optionalFeatures and windowsFeatures, which add and remove Windows components, against in-memory ones.</summary>
public class ComponentTests
{
    const string WorkFolders = "WorkFolders-Client";
    const string Ise = "Microsoft.Windows.PowerShell.ISE~~~~0.0.1.0";
    const string IseKey = "windows-machine:optionalFeatures.windowsPowerShellIse";
    const string WorkFoldersKey = "windows-machine:windowsFeatures.workFoldersClient";

    /// <summary>An elevated run on a PC with Work Folders on and the PowerShell ISE added, as on a clean install, and a file with these settings.</summary>
    static FakeEnvironment With(string settings)
    {
        var env = new FakeEnvironment { Elevated = true };
        env.Components.Features[WorkFolders] = ComponentState.Installed;
        env.Components.Features["Printing-Foundation-Features"] = ComponentState.Installed;
        env.Components.Features["Printing-Foundation-InternetPrinting-Client"] = ComponentState.Installed;
        env.Components.Parents["Printing-Foundation-InternetPrinting-Client"] = "Printing-Foundation-Features";
        env.Components.Capabilities[Ise] = ComponentState.Installed;
        env.Components.Capabilities["Hello.Face.20134~~~~0.0.1.0"] = ComponentState.Installed;
        env.Files["m.json"] = $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", {{settings}} }""";
        return env;
    }

    static FakeEnvironment WithIse(bool on) => With($"\"optionalFeatures\": {{ \"windowsPowerShellIse\": {(on ? "true" : "false")} }}");

    static FakeEnvironment WithWorkFolders(bool on) => With($"\"windowsFeatures\": {{ \"workFoldersClient\": {(on ? "true" : "false")} }}");

    [Fact]
    public void Check_reads_whether_a_component_is_there()
    {
        Assert.Equal(ExitCodes.Success, WithIse(true).Run("check", "m.json"));
        Assert.Equal(ExitCodes.Success, WithWorkFolders(true).Run("check", "m.json"));

        var env = WithIse(false);
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        Assert.Equal($"{IseKey}: is true; the file wants false.", env.Stderr.ToString().Trim());
        Assert.Empty(env.Components.Changes);
    }

    [Fact]
    public void Turning_a_feature_off_keeps_its_files_so_restore_needs_no_download()
    {
        var env = WithWorkFolders(false);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(["remove WorkFolders-Client"], env.Components.Changes);
        Assert.Equal(ComponentState.Staged, env.Components.Features[WorkFolders]);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Single(env.Components.Changes);

        env.Components.Offline = true;
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(ComponentState.Installed, env.Components.Features[WorkFolders]);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Restoring_a_removed_capability_downloads_it()
    {
        var env = WithIse(false);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(ComponentState.NotPresent, env.Components.Capabilities[Ise]);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(["remove " + Ise, "add " + Ise], env.Components.Changes);
        Assert.Equal(ComponentState.Installed, env.Components.Capabilities[Ise]);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    /// <summary>The original is still what the user wants, so the entry stays until the capability is back.</summary>
    [Fact]
    public void A_failed_download_lists_the_steps_and_keeps_the_original()
    {
        var env = WithIse(false);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        env.Components.Offline = true;
        env.ClearOutput();

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Equal(
            $"{IseKey}: settle could not change this to true, because DISM could not add {Ise} (0x800F0954): the source files could not be downloaded. "
            + "Do it by hand: Settings > System > Optional features > View features > Windows PowerShell ISE > Next > Add (ms-settings:optionalfeatures).",
            env.Stderr.ToString().Trim());
        Assert.True(env.Files.ContainsKey(FakeEnvironment.MachineState));

        env.Components.Offline = false;
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    [Fact]
    public void Adding_a_capability_downloads_it_and_a_failed_download_lists_the_steps()
    {
        var env = WithIse(true);
        env.Components.Capabilities[Ise] = ComponentState.NotPresent;
        env.Components.Offline = true;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Contains("Do it by hand: Settings > System > Optional features > View features", env.Stderr.ToString(), StringComparison.Ordinal);

        env.Components.Offline = false;
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(ComponentState.Installed, env.Components.Capabilities[Ise]);
    }

    /// <summary>Running settle again before the restart changes nothing, so the run succeeds, but says so each time.</summary>
    [Fact]
    public void A_change_that_needs_a_restart_counts_as_made_and_says_so()
    {
        var env = WithWorkFolders(false);
        env.Components.NeedRestart = true;
        var restart = $"{WorkFoldersKey}: restart Windows to finish changing this to false.";

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(restart, env.Stderr.ToString().Trim());
        Assert.Equal(ComponentState.UninstallPending, env.Components.Features[WorkFolders]);

        foreach (var command in (string[])["check", "apply"])
        {
            env.ClearOutput();
            Assert.Equal(ExitCodes.Success, env.Run(command, "m.json"));
            Assert.Equal(restart, env.Stderr.ToString().Trim());
        }
        Assert.Single(env.Components.Changes);

        env.Components.Restart();
        env.ClearOutput();
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>
    /// On build 26300, DISM reported a feature whose files were in use as off, with nothing pending, and only the registry showed
    /// that it waited for a restart. An update that waits for one lists the features in its packages too.
    /// </summary>
    [Theory]
    [InlineData("DISM Package Manager Provider", WorkFolders, true)]
    [InlineData("DISM Package Manager Provider", "MediaPlayback", false)]
    [InlineData("UpdateAgentLCU", WorkFolders, false)]
    public void A_change_that_only_the_registry_shows_as_waiting_needs_a_restart(string client, string feature, bool waits)
    {
        var env = WithWorkFolders(false);
        env.Components.Features[WorkFolders] = ComponentState.Staged;
        const string Package = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\PackagesPending\Some-Package~31bf3856ad364e35~amd64~~10.0.26100.1";
        env.Registry.Set(new(RegistryRoot.LocalMachine, Package, "PendingPackageClientID"), new StringData(client));
        env.Registry.Set(new(RegistryRoot.LocalMachine, Package, feature), new DwordData(112));

        foreach (var command in (string[])["check", "apply"])
        {
            env.ClearOutput();
            Assert.Equal(ExitCodes.Success, env.Run(command, "m.json"));
            Assert.Equal(waits ? $"{WorkFoldersKey}: restart Windows to finish changing this to false." : "", env.Stderr.ToString().Trim());
        }
        Assert.Empty(env.Components.Changes);
    }

    [Fact]
    public void Restore_before_the_restart_undoes_the_pending_change()
    {
        var env = WithWorkFolders(false);
        env.Components.NeedRestart = true;
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        env.ClearOutput();

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(ComponentState.Installed, env.Components.Features[WorkFolders]);
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Restore_that_needs_a_restart_says_so()
    {
        var env = WithIse(false);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        env.Components.NeedRestart = true;

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal($"{IseKey}: restart Windows to finish changing this to true.", env.Stderr.ToString().Trim());
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    /// <summary>A capability's name ends with a version, and facial recognition's has a build number, which settle does not pin.</summary>
    [Fact]
    public void A_capability_is_found_by_its_name_without_the_version()
    {
        var env = With("\"optionalFeatures\": { \"windowsPowerShellIse\": false, \"facialRecognition\": false }");
        env.Components.Capabilities.Remove(Ise);
        env.Components.Capabilities["Microsoft.Windows.PowerShell.ISE~~~~0.0.2.0"] = ComponentState.Installed;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(["remove Microsoft.Windows.PowerShell.ISE~~~~0.0.2.0", "remove Hello.Face.20134~~~~0.0.1.0"], env.Components.Changes);
    }

    /// <summary>Windows names VBScript's capability without a version, so the prefix must match the whole name too.</summary>
    [Theory]
    [InlineData("VBSCRIPT~~~~")]
    [InlineData("VBSCRIPT~~~~0.0.1.0")]
    public void VBScript_is_found_with_and_without_a_version(string name)
    {
        var env = With("\"optionalFeatures\": { \"vbscript\": false }");
        env.Components.Capabilities[name] = ComponentState.Installed;

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal([$"remove {name}"], env.Components.Changes);
    }

    [Fact]
    public void Several_capabilities_that_match_are_an_error()
    {
        var env = With("\"optionalFeatures\": { \"facialRecognition\": false }");
        env.Components.Capabilities["Hello.Face.18967~~~~0.0.1.0"] = ComponentState.NotPresent;

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Equal(
            "windows-machine:optionalFeatures.facialRecognition: cannot tell the current value: several capabilities match: Hello.Face.20134~~~~0.0.1.0, Hello.Face.18967~~~~0.0.1.0.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void A_component_this_PC_lacks_satisfies_only_false()
    {
        var env = WithIse(false);
        env.Components.Capabilities.Remove(Ise);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Empty(env.Stderr.ToString());

        var on = WithIse(true);
        on.Components.Capabilities.Remove(Ise);
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "m.json"));
        Assert.Equal($"{IseKey}: this PC does not have the feature, so true cannot take effect.", on.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData(nameof(ComponentState.Staged), false)]
    [InlineData(nameof(ComponentState.Removed), false)]
    [InlineData(nameof(ComponentState.NotPresent), false)]
    [InlineData(nameof(ComponentState.Installed), true)]
    public void Each_settled_state_is_a_value(string state, bool on)
    {
        var env = WithWorkFolders(on);
        env.Components.Features[WorkFolders] = Enum.Parse<ComponentState>(state);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
    }

    [Theory]
    [InlineData(nameof(ComponentState.Superseded))]
    [InlineData(nameof(ComponentState.PartiallyInstalled))]
    public void A_state_settle_does_not_understand_is_an_error(string state)
    {
        var env = WithWorkFolders(false);
        env.Components.Features[WorkFolders] = Enum.Parse<ComponentState>(state);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Equal($"{WorkFoldersKey}: cannot tell the current value: DISM reports {WorkFolders} as {state}.", env.Stderr.ToString().Trim());
        Assert.Empty(env.Components.Changes);
    }

    /// <summary>settle never turns on a feature the file does not name, so turning on a child of a feature that is off is left to the user.</summary>
    [Fact]
    public void A_feature_whose_parent_is_off_is_turned_on_by_hand()
    {
        var env = With("\"windowsFeatures\": { \"internetPrintingClient\": true }");
        env.Components.Features["Printing-Foundation-Features"] = ComponentState.Staged;
        env.Components.Features["Printing-Foundation-InternetPrinting-Client"] = ComponentState.Staged;

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "m.json"));
        Assert.Equal(
            "windows-machine:windowsFeatures.internetPrintingClient: settle cannot change this to true, so do it by hand: "
            + "Control Panel > Programs > Turn Windows features on or off > Print and Document Services > Internet Printing Client.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Components.Changes);
    }

    [Fact]
    public void A_failed_listing_is_an_error()
    {
        var env = WithIse(false);
        env.Components.FailReads = true;

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Equal($"{IseKey}: cannot tell the current value: DISM failed (0x80070005): Access is denied.", env.Stderr.ToString().Trim());
    }

    /// <summary>Windows took 9 seconds to list every feature on one PC, but a fifth of a second to read one.</summary>
    [Fact]
    public void Only_the_features_a_run_needs_are_read()
    {
        var env = With("\"windowsFeatures\": { \"workFoldersClient\": true, \"internetPrintingClient\": true }");
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
        Assert.Equal(["Printing-Foundation-InternetPrinting-Client", WorkFolders], env.Components.Reads.Order(StringComparer.Ordinal));

        env = WithIse(true);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
        Assert.Equal(["every capability"], env.Components.Reads);
    }

    /// <summary>Opening a session takes seconds, so a run keeps one open until it ends.</summary>
    [Theory]
    [InlineData("check", false)]
    [InlineData("apply", false)]
    [InlineData("check", true)]
    public void A_run_closes_its_session(string command, bool fail)
    {
        var env = WithWorkFolders(false);
        env.Components.FailReads = fail;
        env.Run(command, "m.json");
        Assert.NotEmpty(env.Components.Reads);
        Assert.False(env.Components.IsOpen);
    }

    [Fact]
    public void Every_drafted_component_is_a_key()
    {
        var env = With("""
            "optionalFeatures": {
              "extendedThemeContent": false, "facialRecognition": false, "internetExplorerMode": false, "mathRecognizer": false,
              "printManagement": false, "stepsRecorder": false, "vbscript": false, "windowsMediaPlayerLegacy": false, "windowsPowerShellIse": false
            },
            "windowsFeatures": { "netFramework4AdvancedServices": false, "mediaFeatures": false, "internetPrintingClient": false, "workFoldersClient": false }
            """);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
    }
}
