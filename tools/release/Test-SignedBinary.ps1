<#
.SYNOPSIS
Checks that a signed binary is the one CI built, plus a valid and timestamped signature, and nothing else.

.DESCRIPTION
Signing changes three things in an EXE: it appends the signature, and it fills in two header fields, the checksum and the place of
the signature. This compares everything else byte by byte. The release workflow runs it before publishing, and it works on a PC too.

.EXAMPLE
tools\release\Test-SignedBinary.ps1 -Unsigned unsigned\settle-win-x64.exe -Signed signed\settle-win-x64.exe
#>
param(
    [Parameter(Mandatory)] [string] $Unsigned,
    [Parameter(Mandatory)] [string] $Signed
)

$ErrorActionPreference = 'Stop'

$unsignedPath = (Resolve-Path -LiteralPath $Unsigned).ProviderPath
$signedPath = (Resolve-Path -LiteralPath $Signed).ProviderPath
$before = [IO.File]::ReadAllBytes($unsignedPath)
$after = [IO.File]::ReadAllBytes($signedPath)

# Offsets from the PE format: the PE header's own offset is at 0x3C, and the optional header follows 24 bytes of it.
$pe = [BitConverter]::ToInt32($before, 0x3C)
if ([BitConverter]::ToUInt16($before, $pe + 24) -ne 0x20B) { throw "$Unsigned is not a 64-bit EXE." }
$checksum = $pe + 24 + 64
$signatureEntry = $pe + 24 + 112 + 4 * 8

if ([BitConverter]::ToUInt64($before, $signatureEntry) -ne 0) { throw "$Unsigned already has a signature." }
if ($after.Length -le $before.Length) { throw "$Signed has no signature: it is not longer than $Unsigned." }

# The signature starts at the next multiple of 8 and runs to the end of the file.
$signatureStart = [BitConverter]::ToUInt32($after, $signatureEntry)
$signatureLength = [BitConverter]::ToUInt32($after, $signatureEntry + 4)
$expectedStart = [long][Math]::Ceiling($before.Length / 8) * 8
if ($signatureStart -ne $expectedStart -or $signatureStart + $signatureLength -ne $after.Length) {
    throw "$Signed is not $Unsigned plus a signature: something else was added."
}

$beforeContent = New-Object byte[] $expectedStart
$afterContent = New-Object byte[] $expectedStart
[Array]::Copy($before, $beforeContent, $before.Length)
[Array]::Copy($after, $afterContent, $expectedStart)
foreach ($content in $beforeContent, $afterContent) {
    [Array]::Clear($content, $checksum, 4)
    [Array]::Clear($content, $signatureEntry, 8)
}
if (-not [Linq.Enumerable]::SequenceEqual($beforeContent, $afterContent)) {
    throw "$Signed is not $Unsigned plus a signature: the program itself differs."
}

$signature = Get-AuthenticodeSignature -LiteralPath $signedPath
if ($signature.Status -ne 'Valid') { throw "The signature of $Signed is not valid: $($signature.StatusMessage)" }
# Without a timestamp, the signature stops being valid when the certificate expires.
if (-not $signature.TimeStamperCertificate) { throw "The signature of $Signed has no timestamp." }

"$Signed is $Unsigned plus a valid, timestamped signature."
