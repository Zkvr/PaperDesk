#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory)][string]$Notes,
    [string]$KeyName = 'Zkvr.PaperDesk.Release.v1'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$folder = (Resolve-Path -LiteralPath $Release).Path
$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'PaperDesk.Desktop\PaperDesk.Desktop.csproj') -Raw)).Project.PropertyGroup.Version
$info = Get-Content -LiteralPath (Join-Path $folder 'release.json') -Raw | ConvertFrom-Json
if ($info.tag -cne "v$version" -or $info.version -cne $version) { throw 'Release metadata must match this checkout.' }
$copy = (Get-Content -LiteralPath $Notes -Raw -Encoding utf8).Trim().ReplaceLineEndings([string][char]10)
if ($copy.Length -lt 1 -or $copy.Length -gt 12000 -or $copy -match '[\x00-\x08\x0B\x0C\x0E-\x1F]') { throw 'Invalid release notes.' }

$files = foreach ($name in @('PaperDesk-Setup-win-x64.exe', 'PaperDesk-Portable-win-x64.zip')) {
    $file = Get-Item -LiteralPath (Join-Path $folder $name)
    if ($file.Length -le 0 -or $file.Length -gt 512MB -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected asset: $name"
    }
    if ($file.Extension -eq '.exe' -and $file.VersionInfo.ProductVersion.Trim() -cne $version) { throw 'Setup version mismatch.' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    [ordered]@{ name = $name; size = $file.Length; sha256 = $hash }
}
$text = [ordered]@{schema = 1; tag = "v$version"; notes = $copy; assets = @($files)} | ConvertTo-Json -Compress -Depth 4
$bytes = [Text.Encoding]::UTF8.GetBytes($text)
if ($bytes.Length -gt 64KB) { throw 'The update metadata exceeds the verification limit.' }
$key = [System.Security.Cryptography.CngKey]::Open($KeyName, [System.Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider)
try {
    $signer = [System.Security.Cryptography.ECDsaCng]::new($key)
    try {
        $pin = [IO.File]::ReadAllText((Join-Path $root 'PaperDesk.Desktop\Assets\update-public.pem'))
        if ($signer.ExportSubjectPublicKeyInfoPem().ReplaceLineEndings().Trim() -cne $pin.ReplaceLineEndings().Trim()) {
            throw 'The release key does not match the key embedded in PaperDesk.'
        }
        $signature = $signer.SignData($bytes, [System.Security.Cryptography.HashAlgorithmName]::SHA256,
            [System.Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)
    } finally { $signer.Dispose() }
} finally { $key.Dispose() }
foreach ($sidecar in @('PaperDesk-Update.json','PaperDesk-Update.sig')) {
    if (Test-Path -LiteralPath (Join-Path $folder $sidecar)) { throw "A signed asset already exists. Use a fresh release folder: $sidecar" }
}
[IO.File]::WriteAllBytes((Join-Path $folder 'PaperDesk-Update.json'), $bytes)
[IO.File]::WriteAllBytes((Join-Path $folder 'PaperDesk-Update.sig'), $signature)
$extras = @('PaperDesk-Update.json', 'PaperDesk-Update.sig', 'release.json')
$series = ([version]($version.Split('-')[0])).ToString(2)
foreach ($video in @("PaperDesk-$series.mp4", "PaperDesk-$series-Short-Stack.mp4")) {
    if (Test-Path -LiteralPath (Join-Path $folder $video) -PathType Leaf) { $extras += $video }
}
$lines = foreach ($name in @($files.name) + $extras) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $folder $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name"
}
[IO.File]::WriteAllLines((Join-Path $folder 'SHA256SUMS.txt'), [string[]]$lines, [Text.Encoding]::ASCII)
& "$PSScriptRoot\verify-update.ps1" -Release $folder -Tag "v$version"
