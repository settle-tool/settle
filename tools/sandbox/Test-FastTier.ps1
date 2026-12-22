<#
.SYNOPSIS
Runs the fast tier (tests that change real settings) in Windows Sandbox.

.DESCRIPTION
Publishes the test project self-contained for this PC's architecture, because the sandbox has neither the .NET SDK
nor a network. Then it starts a sandbox that runs only the tests marked Disposable, with SETTLE_DISPOSABLE_ENVIRONMENT=1
set inside the sandbox and nowhere else, and shuts it down when they finish. The results come back through a mapped
folder; the script prints them and exits with the tests' exit code.

The sandbox has Edge but not Chrome. If this PC has Chrome, its program files are shared with the sandbox read-only and
installed there by copying them, so the sandbox tests this PC's version. Otherwise the Chrome tests are left out.

Nothing runs on this PC except the build. Safe to rerun: each run starts from an empty work folder.

.PARAMETER Method
Runs only the tests with these method names, which may start or end with a wildcard (*). The whole fast tier takes about 20
minutes in the sandbox, so run what a change needs.

.PARAMETER Property
MSBuild properties for dotnet publish, for example WarningsNotAsErrors=NU1903.

.EXAMPLE
tools\sandbox\Test-FastTier.ps1 -Method Chrome_*, Edge_doNotTrack

.EXAMPLE
tools\sandbox\Test-FastTier.ps1 -Property WarningsNotAsErrors=NU1903
#>
param(
    [string[]] $Method = @(),
    [string[]] $Property = @()
)
$ErrorActionPreference = 'Stop'

$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$work = Join-Path ([IO.Path]::GetTempPath()) 'settle-fast-tier'
$tests = Join-Path $work 'tests'
$results = Join-Path $work 'results'
$sandboxFolder = 'C:\FastTier'
$timeout = [TimeSpan]::FromMinutes(30)

if (Get-Process WindowsSandbox, WindowsSandboxClient, WindowsSandboxRemoteSession -ErrorAction SilentlyContinue) {
    throw 'Windows Sandbox is already running, and only one can run at a time. Close it, then run this again.'
}
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force $tests, $results | Out-Null

$runtime = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }
Write-Host "Publishing the tests for $runtime..."
dotnet publish (Join-Path $repo 'tests\Settle.Tests\Settle.Tests.csproj') -c Release -r $runtime --self-contained -o $tests @($Property | ForEach-Object { "-p:$_" })
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

$chrome = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe' -ErrorAction SilentlyContinue).'(default)'
if ($chrome) {
    $chromeVersion = (Get-Item $chrome).VersionInfo.ProductVersion
    $installChrome = @"
robocopy $sandboxFolder\chrome "C:\Program Files\Google\Chrome\Application" /E > nul
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe" /ve /d "C:\Program Files\Google\Chrome\Application\chrome.exe" /f > nul
reg add "HKLM\SOFTWARE\WOW6432Node\Google\Update\Clients\{8A69D345-D564-463c-AFF1-A69D9E530F96}" /v pv /d $chromeVersion /f > nul
"@
    $chromeFolder = @"
    <MappedFolder>
      <HostFolder>$(Split-Path $chrome)</HostFolder>
      <SandboxFolder>$sandboxFolder\chrome</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
"@
    $filter = ''
} else {
    Write-Warning 'This PC does not have Chrome, so the Chrome tests are left out.'
    $installChrome = $chromeFolder = ''
    $filter = '-trait- "Browser=Chrome"'
}
foreach ($name in $Method) { $filter += " -method `"*.$name`"" }

# The marker is set only inside the sandbox. The sandbox shuts itself down when the tests finish.
Set-Content -Encoding ascii (Join-Path $results 'run.cmd') @"
@echo off
set SETTLE_DISPOSABLE_ENVIRONMENT=1
$installChrome
$sandboxFolder\tests\Settle.Tests.exe -trait "Category=Disposable" $filter -failSkips > $sandboxFolder\results\output.txt 2>&1
(echo %ERRORLEVEL%)> $sandboxFolder\results\exit-code.txt
shutdown /s /t 0
"@

$wsb = Join-Path $work 'fast-tier.wsb'
Set-Content -Encoding utf8 $wsb @"
<Configuration>
  <Networking>Disable</Networking>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>$tests</HostFolder>
      <SandboxFolder>$sandboxFolder\tests</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>$results</HostFolder>
      <SandboxFolder>$sandboxFolder\results</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
$chromeFolder
  </MappedFolders>
  <LogonCommand>
    <Command>cmd.exe /c $sandboxFolder\results\run.cmd</Command>
  </LogonCommand>
</Configuration>
"@

Write-Host 'Starting Windows Sandbox. It closes by itself when the tests finish.'
$launched = Get-Date
Start-Process $wsb
$exitCodeFile = Join-Path $results 'exit-code.txt'
function Get-ExitCode { if (Test-Path $exitCodeFile) { "$(Get-Content $exitCodeFile -Raw)".Trim() } else { '' } }
$deadline = (Get-Date) + $timeout
while (-not (Get-ExitCode) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
if (-not (Get-ExitCode)) {
    throw "The tests did not finish within $($timeout.TotalMinutes) minutes. Look at the sandbox window, and at $results."
}
Get-Content (Join-Path $results 'output.txt')
$exitCode = [int] (Get-ExitCode)

# The sandbox shuts down, but its window stays open; close the one this run opened.
Start-Sleep -Seconds 5
Get-Process WindowsSandboxRemoteSession, WindowsSandboxClient -ErrorAction SilentlyContinue |
    Where-Object StartTime -GE $launched | Stop-Process -ErrorAction SilentlyContinue
Write-Host ''
if ($exitCode -eq 0) { Write-Host 'Fast tier passed.' -ForegroundColor Green }
else { Write-Host "Fast tier failed (exit code $exitCode)." -ForegroundColor Red }
exit $exitCode
