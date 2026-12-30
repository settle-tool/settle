using System.Diagnostics;
using System.Runtime.InteropServices;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Stands in for a package that Windows Sandbox lacks, by registering one with its name and publisher, which give it the same
/// package family. Where the real package is installed, nothing is registered, and the real one is used.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class StandInPackage : IDisposable
{
    readonly string name;
    readonly bool registered;

    /// <summary>Whether this is the real package. Where only another account had it, this account has it until the test ends.</summary>
    public bool IsReal { get; }

    /// <summary>Far longer than a step takes, which is seconds.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    /// <summary>Makes Settings show the Widgets toggle. The stand-in has no widget board, so only the toggle works.</summary>
    /// <param name="folder">A new folder for the package.</param>
    public static StandInPackage Widgets(string folder) => new(
        folder,
        "MicrosoftWindows.Client.WebExperience",
        "CN=Microsoft Windows, O=Microsoft Corporation, L=Redmond, S=Washington, C=US",
        UiaTests.Package,
        "Widgets stand-in",
        """AppListEntry="none" """,
        """
        <Extensions>
          <uap3:Extension Category="windows.appExtension">
            <uap3:AppExtension Name="com.microsoft.windows.extension.widgetboard" Id="WidgetBoard" DisplayName="Widgets stand-in" />
          </uap3:Extension>
        </Extensions>
        """);

    /// <summary>An app in Start's list with Calculator's ID, which Start pins and unpins like the real one.</summary>
    /// <inheritdoc cref="Widgets"/>
    public static StandInPackage Calculator(string folder) => new(
        folder,
        "Microsoft.WindowsCalculator",
        "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US",
        "Microsoft.WindowsCalculator_8wekyb3d8bbwe",
        "Calculator stand-in",
        "",
        "");

    /// <summary>An app with Microsoft Store's ID, which the taskbar pins and unpins like the real one.</summary>
    /// <inheritdoc cref="Widgets"/>
    public static StandInPackage MicrosoftStore(string folder) => new(
        folder,
        "Microsoft.WindowsStore",
        "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US",
        "Microsoft.WindowsStore_8wekyb3d8bbwe",
        "Microsoft Store stand-in",
        "",
        "");

    /// <summary>Makes Game Bar count as installed. The stand-in opens nothing.</summary>
    /// <inheritdoc cref="Widgets"/>
    public static StandInPackage GameBar(string folder) => new(
        folder,
        "Microsoft.XboxGamingOverlay",
        "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US",
        RegistrySettingTests.GameBar,
        "Game Bar stand-in",
        """AppListEntry="none" """,
        "");

    /// <summary>Makes one of Windows' own apps count as installed. The stand-in does nothing.</summary>
    /// <param name="startupTask">The ID of its startup task, or null if it has none.</param>
    /// <inheritdoc cref="Widgets"/>
    public static StandInPackage Named(string folder, string family, string? startupTask = null)
    {
        var name = family[..family.IndexOf('_', StringComparison.Ordinal)];
        var publisher = name.StartsWith("MicrosoftWindows.", StringComparison.Ordinal) ? "Microsoft Windows" : "Microsoft Corporation";
        return new(
            folder,
            name,
            $"CN={publisher}, O=Microsoft Corporation, L=Redmond, S=Washington, C=US",
            family,
            $"{name} stand-in",
            "",
            startupTask is null ? "" : $"""
            <Extensions>
              <desktop:Extension Category="windows.startupTask" Executable="app.exe" EntryPoint="Windows.FullTrustApplication">
                <desktop:StartupTask TaskId="{startupTask}" Enabled="true" DisplayName="{name} stand-in" />
              </desktop:Extension>
            </Extensions>
            """);
    }

    /// <summary>A made-up app for Start to pin, so that a test can uninstall it and leave its pin behind.</summary>
    /// <inheritdoc cref="Widgets"/>
    public static StandInPackage Promoted(string folder) => new(
        folder,
        "Contoso.PromotedApp",
        "CN=Contoso",
        PromotedFamily,
        "Promoted app stand-in",
        "",
        "");

    public const string PromotedFamily = "Contoso.PromotedApp_h91ms92gdsmmt";

    StandInPackage(string folder, string name, string publisher, string family, string displayName, string visualElements, string extensions)
    {
        this.name = name;
        folder = Directory.CreateDirectory(folder).FullName;
        if (AppEnvironment.Real().PackageInstalled(family))
        {
            IsReal = true;
            return;
        }
        File.WriteAllText(Path.Combine(folder, "AppxManifest.xml"), Manifest(name, publisher, displayName, visualElements, extensions));
        File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), Path.Combine(folder, "app.exe"));
        File.WriteAllBytes(Path.Combine(folder, "logo.png"), Convert.FromBase64String(Pixel));
        Microsoft.Win32.Registry.SetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowDevelopmentWithoutDevLicense", 1);
        // Windows refuses a stand-in for a package that another account has (0x80073CFB), as on one of CI's runners.
        var real = Path.Combine(folder, "real");
        PowerShell(
            $$"""
            try { Add-AppxPackage -Register '{{Path.Combine(folder, "AppxManifest.xml")}}' }
            catch {
                if ("$_" -notmatch '0x80073CFB') { throw }
                Add-AppxPackage -RegisterByFamilyName -MainPackage '{{family}}'
                New-Item '{{real}}' | Out-Null
            }
            """,
            Limit);
        registered = true;
        IsReal = File.Exists(real);
    }

    public override string ToString() => IsReal ? "the real package" : "a stand-in";

    public void Dispose()
    {
        if (registered)
            PowerShell($"Get-AppxPackage {name} | Remove-AppxPackage", Limit);
    }

    public static void PowerShell(string command, TimeSpan limit)
    {
        var start = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command", "$ErrorActionPreference = 'Stop'; " + command])
        {
            RedirectStandardError = true,
        };
        start.Environment.Remove("PSModulePath"); // PowerShell 7's modules, on CI, hide the ones this needs
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(limit))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"PowerShell did not finish in {limit}: {command}");
        }
        Assert.True(process.ExitCode == 0, errors.GetAwaiter().GetResult());
    }

    const string Pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    static string Manifest(string name, string publisher, string displayName, string visualElements, string extensions) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
                 xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
                 xmlns:desktop="http://schemas.microsoft.com/appx/manifest/desktop/windows10"
                 xmlns:uap3="http://schemas.microsoft.com/appx/manifest/uap/windows10/3"
                 xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
                 IgnorableNamespaces="uap uap3 desktop rescap">
          <Identity Name="{name}" Version="1.0.0.0" Publisher="{publisher}"
                    ProcessorArchitecture="{(RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64")}" />
          <Properties>
            <DisplayName>{displayName}</DisplayName>
            <PublisherDisplayName>settle tests</PublisherDisplayName>
            <Logo>logo.png</Logo>
          </Properties>
          <Dependencies>
            <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.20348.0" MaxVersionTested="10.0.26100.0" />
          </Dependencies>
          <Resources><Resource Language="en-us" /></Resources>
          <Applications>
            <Application Id="App" Executable="app.exe" EntryPoint="Windows.FullTrustApplication">
              <uap:VisualElements DisplayName="{displayName}" Description="{displayName}" BackgroundColor="transparent"
                                  Square150x150Logo="logo.png" Square44x44Logo="logo.png" {visualElements}/>
              {extensions}
            </Application>
          </Applications>
          <Capabilities><rescap:Capability Name="runFullTrust" /></Capabilities>
        </Package>
        """;
}
