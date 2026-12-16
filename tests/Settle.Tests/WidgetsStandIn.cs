using System.Diagnostics;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Makes Settings show the Widgets toggle where Widgets is missing, as in Windows Sandbox, by registering a package with
/// the name of the one that provides Widgets. It has no widget board, so only the toggle works.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class WidgetsStandIn : IDisposable
{
    readonly string folder;
    readonly bool registered;

    /// <param name="folder">A new folder for the package.</param>
    public WidgetsStandIn(string folder)
    {
        this.folder = Directory.CreateDirectory(folder).FullName;
        if (AppEnvironment.Real().PackageInstalled(UiaTests.Package))
            return;
        File.WriteAllText(Path.Combine(folder, "AppxManifest.xml"), Manifest);
        File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), Path.Combine(folder, "app.exe"));
        File.WriteAllBytes(Path.Combine(folder, "logo.png"), Convert.FromBase64String(Pixel));
        Microsoft.Win32.Registry.SetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowDevelopmentWithoutDevLicense", 1);
        PowerShell($"Add-AppxPackage -Register '{Path.Combine(folder, "AppxManifest.xml")}'");
        registered = true;
    }

    public override string ToString() => registered ? "a stand-in" : "the real package";

    public void Dispose()
    {
        if (registered)
            PowerShell("Get-AppxPackage MicrosoftWindows.Client.WebExperience | Remove-AppxPackage");
    }

    static void PowerShell(string command)
    {
        var start = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command", "$ErrorActionPreference = 'Stop'; " + command])
        {
            RedirectStandardError = true,
        };
        start.Environment.Remove("PSModulePath"); // PowerShell 7's modules, on CI, hide the ones this needs
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, errors);
    }

    const string Pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    static readonly string Manifest = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
                 xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
                 xmlns:uap3="http://schemas.microsoft.com/appx/manifest/uap/windows10/3"
                 xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
                 IgnorableNamespaces="uap uap3 rescap">
          <Identity Name="MicrosoftWindows.Client.WebExperience" Version="1.0.0.0"
                    Publisher="CN=Microsoft Windows, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"
                    ProcessorArchitecture="{(System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64")}" />
          <Properties>
            <DisplayName>Widgets stand-in</DisplayName>
            <PublisherDisplayName>settle tests</PublisherDisplayName>
            <Logo>logo.png</Logo>
          </Properties>
          <Dependencies>
            <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.20348.0" MaxVersionTested="10.0.26100.0" />
          </Dependencies>
          <Resources><Resource Language="en-us" /></Resources>
          <Applications>
            <Application Id="App" Executable="app.exe" EntryPoint="Windows.FullTrustApplication">
              <uap:VisualElements DisplayName="Widgets stand-in" Description="Widgets stand-in" BackgroundColor="transparent"
                                  Square150x150Logo="logo.png" Square44x44Logo="logo.png" AppListEntry="none" />
              <Extensions>
                <uap3:Extension Category="windows.appExtension">
                  <uap3:AppExtension Name="com.microsoft.windows.extension.widgetboard" Id="WidgetBoard" DisplayName="Widgets stand-in" />
                </uap3:Extension>
              </Extensions>
            </Application>
          </Applications>
          <Capabilities><rescap:Capability Name="runFullTrust" /></Capabilities>
        </Package>
        """;
}
