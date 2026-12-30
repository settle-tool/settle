<#
.SYNOPSIS
Shows which settings this PC's Windows adds or drops compared with registered-settings.txt.

.DESCRIPTION
Windows registers the settings of its Settings app under HKLM\SOFTWARE\Microsoft\SystemSettings\SettingId. Run this after a
Windows update. It reads the registry, the libraries that implement the settings, and Windows' own catalogue of settings, whose
labels it shows but never saves. It changes nothing on the PC and sends nothing anywhere. Safe to rerun; it takes a few seconds.

An update leaves the entries it drops in the registry, so a setting also counts as dropped when its library is gone or no longer
names it. That is a hint, not proof: some settings work although their library does not name them.

After reviewing the output, run it again with -Update, give the new lines worth a decision a status in the list, and commit it.

.PARAMETER Update
Writes the new and dropped settings to the list. Statuses and comments stay as they are. Refuses to on an older build than the
one that last updated the list.

.PARAMETER List
The list to compare with.

.PARAMETER Registered
A CSV file (Id, Type, Library) to use instead of this PC's registry, for tests. Library is named, unnamed, or missing.

.PARAMETER Build
The build the CSV file is from.

.EXAMPLE
tools\registered-settings\Compare-RegisteredSettings.ps1

.EXAMPLE
tools\registered-settings\Compare-RegisteredSettings.ps1 -Update
#>
param(
    [switch] $Update,
    [string] $List = (Join-Path $PSScriptRoot 'registered-settings.txt'),
    [string] $Registered,
    [string] $Build
)
$ErrorActionPreference = 'Stop'

function Stop-Script([string] $Message) {
    [Console]::Error.WriteLine($Message)
    exit 1
}

# Every registered setting, with whether its library names it. A library holds the IDs it knows as UTF-16 text, at even or odd
# offsets.
function Get-RegisteredSetting {
    $root = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE\Microsoft\SystemSettings\SettingId')
    if (-not $root) { Stop-Script 'This PC registers no settings under HKLM\SOFTWARE\Microsoft\SystemSettings\SettingId.' }
    $libraries = @{}
    foreach ($name in $root.GetSubKeyNames()) {
        $key = $root.OpenSubKey($name)
        $path = [string] $key.GetValue('DllPath')
        if (-not $libraries.ContainsKey($path)) {
            $names = $null
            if ($path -and (Test-Path -LiteralPath $path)) {
                $names = New-Object Collections.Generic.HashSet[string] ([StringComparer]::OrdinalIgnoreCase)
                $bytes = [IO.File]::ReadAllBytes($path)
                foreach ($offset in 0, 1) {
                    $text = [Text.Encoding]::Unicode.GetString($bytes, $offset, $bytes.Length - $offset)
                    foreach ($match in [regex]::Matches($text, '[A-Za-z0-9_]*Settings[A-Za-z0-9_]*')) { [void] $names.Add($match.Value) }
                }
            }
            $libraries[$path] = $names
        }
        $id = $name.Trim() # one ID ends in a space
        $library = if ($null -eq $libraries[$path]) { 'missing' } elseif ($libraries[$path].Contains($id)) { 'named' } else { 'unnamed' }
        [pscustomobject] @{ Id = $id; Type = $key.GetValue('Type'); Library = $library }
    }
}

# The label and page of each setting in Windows' catalogue. Its file name holds a GUID that nothing documents, and older catalogues
# lie beside it, so this goes by the contents: only the current one marks settings in its paths.
function Get-SettingLabel {
    Add-Type -Namespace Settle -Name Shell -MemberDefinition @'
[DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
public static extern int SHLoadIndirectString(string source, System.Text.StringBuilder text, int size, System.IntPtr reserved);
'@
    $labels = @{}
    foreach ($file in Get-ChildItem "$env:windir\ImmersiveControlPanel\Settings\*.xml" -ErrorAction SilentlyContinue) {
        $content = [IO.File]::ReadAllText($file.FullName)
        if (-not $content.Contains('<Node Type="Setting">')) { continue }
        foreach ($entry in ([xml] $content).SelectNodes('//SearchableContent')) {
            $text = New-Object Text.StringBuilder 1024
            foreach ($node in $entry.SelectNodes('.//Node[@Type="Setting"]')) {
                if ($labels.ContainsKey($node.InnerText)) { continue }
                if (-not $text.Length -and [Settle.Shell]::SHLoadIndirectString($entry.SettingInformation.Description, $text, $text.Capacity, [IntPtr]::Zero) -ne 0) { break }
                $page = $node.ParentNode.SelectSingleNode('Node[@Type="Page"]')
                $labels[$node.InnerText] = "`"$text`"" + $(if ($page) { " ($($page.InnerText -replace '^SettingsPage'))" })
            }
        }
    }
    $labels
}

if ($Registered) { $current = Import-Csv $Registered | ForEach-Object { $_.Id = $_.Id.Trim(); $_ } }
else {
    $current = Get-RegisteredSetting
    $version = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $Build = "$($version.CurrentBuild).$($version.UBR)"
}
$pc = @{}
foreach ($setting in $current) { $pc[$setting.Id] = $setting }

$lines = [IO.File]::ReadAllLines((Resolve-Path -LiteralPath $List).ProviderPath)
$listed = @{}
$listBuild = $null
for ($i = 0; $i -lt $lines.Length; $i++) {
    if ($lines[$i] -match '^# Last updated on build (?<build>\d+\.\d+)$') { $listBuild = [version] $Matches.build }
    if ($lines[$i] -match '^(#|$)') { continue }
    if ($lines[$i] -notmatch '^(?<id>\S+)(?: \((?<mark>gone|unnamed)\))?(?: = (?<status>\S.*))?$') {
        Stop-Script "$List, line $($i + 1): cannot read '$($lines[$i])'. A line is an ID, optionally ' (gone)' or ' (unnamed)', and optionally ' = ' and a status."
    }
    if ($listed.ContainsKey($Matches.id)) { Stop-Script "$List, line $($i + 1): $($Matches.id) is listed twice." }
    $listed[$Matches.id] = [pscustomobject] @{ Id = $Matches.id; Mark = $Matches.mark; Status = $Matches.status }
}
if (-not $listBuild) { Stop-Script "$List does not say which build it was last updated on." }
$older = [version] $Build -lt $listBuild
if ($Update -and $older) { Stop-Script "This PC's build, $Build, is older than the list's, $listBuild, so it may not update the list." }

$new = @()
$dropped = @()
foreach ($setting in $current) {
    $entry = $listed[$setting.Id]
    $mark = switch ($setting.Library) { 'named' { $null } 'unnamed' { 'unnamed' } 'missing' { 'gone' } }
    if (-not $entry) {
        $hint = switch ($setting.Library) {
            'unnamed' { 'its library does not name it, so perhaps a leftover' }
            'missing' { 'its library is missing, so perhaps a leftover' }
        }
        $new += [pscustomobject] @{ Id = $setting.Id; Type = $setting.Type; Hint = $hint }
        $listed[$setting.Id] = [pscustomobject] @{ Id = $setting.Id; Mark = $mark; Status = $null }
        continue
    }
    if ($entry.Mark -eq 'gone') {
        if ($mark) { continue }
        $new += [pscustomobject] @{ Id = $setting.Id; Type = $setting.Type; Hint = 'back again' }
    } elseif ($mark -and $mark -ne $entry.Mark) {
        $why = if ($mark -eq 'gone') { 'its library is missing' } else { 'its library no longer names it' }
        $dropped += [pscustomobject] @{ Id = $entry.Id; Status = $entry.Status; Why = $why }
    }
    $entry.Mark = $mark
}
foreach ($entry in $listed.Values) {
    if ($pc.ContainsKey($entry.Id) -or $entry.Mark -eq 'gone') { continue }
    $dropped += [pscustomobject] @{ Id = $entry.Id; Status = $entry.Status; Why = 'no longer registered' }
    $entry.Mark = 'gone'
}
$new = @($new | Sort-Object Id)
$dropped = @($dropped | Sort-Object Id)

if ($older) { "This PC's build is older than the list's, $listBuild, so a setting may look dropped because it came later." }
if (-not $new -and -not $dropped) { "Build ${Build}: nothing new, nothing dropped" }
else { "Build ${Build}: $($new.Count) new, $($dropped.Count) dropped" }

# Only known kinds of buttons and text are kept short, and even those are named, so nothing is hidden by its type.
$minorTypes = 'Action', 'Custom', 'DisplayString', 'LabeledString', 'String'
$minor = @($new | Where-Object Type -In $minorTypes)
$major = @($new | Where-Object Type -NotIn $minorTypes)
if ($major) {
    "New switches, choices, sliders, and lists ($($major.Count))"
    $labels = if ($Registered) { @{} } else { Get-SettingLabel }
    foreach ($setting in $major) {
        $type = $setting.Type -replace '^SettingCollection$', 'Collection'
        (@("  $($type.PadRight(10)) $($setting.Id)", $labels[$setting.Id], $setting.Hint) | Where-Object { $_ }) -join '  '
    }
}
if ($minor) {
    "New buttons, links, and text ($($minor.Count))"
    foreach ($area in $minor | Group-Object { ($_.Id -replace '^SystemSettings_').Split('_')[0] }) {
        "  $($area.Name) ($($area.Count)): $(($area.Group | ForEach-Object { $_.Id -replace "^(SystemSettings_)?$($area.Name)_" }) -join ', ')"
    }
}
if ($dropped) {
    "Dropped ($($dropped.Count))"
    foreach ($setting in $dropped) { "  $($setting.Id)  $(if ($setting.Status) { $setting.Status } else { 'not yet reviewed' }); $($setting.Why)" }
}

if ($Update) {
    $ids = [string[]] $listed.Keys
    [Array]::Sort($ids, [StringComparer]::Ordinal)
    $header = $lines | Where-Object { $_ -match '^(#|$)' } | ForEach-Object { $_ -replace '^(# Last updated on build ).*', "`${1}$Build" }
    $body = foreach ($id in $ids) {
        $entry = $listed[$id]
        $entry.Id + $(if ($entry.Mark) { " ($($entry.Mark))" }) + $(if ($entry.Status) { " = $($entry.Status)" })
    }
    [IO.File]::WriteAllLines((Resolve-Path -LiteralPath $List).ProviderPath, [string[]] (@($header) + @($body)))
}
