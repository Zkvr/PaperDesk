#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory)][string]$Tag
)
$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path -LiteralPath $Release).Path
$doc = [IO.File]::ReadAllBytes((Join-Path $folder 'PaperDesk-Update.json'))
$sig = [IO.File]::ReadAllBytes((Join-Path $folder 'PaperDesk-Update.sig'))
$verifier = [System.Security.Cryptography.ECDsa]::Create()
try {
    $root = Split-Path -Parent $PSScriptRoot
    $verifier.ImportFromPem([IO.File]::ReadAllText((Join-Path $root 'PaperDesk.Desktop\Assets\update-public.pem')))
    if ($doc.Length -gt 64KB -or $sig.Length -ne 64 -or !$verifier.VerifyData($doc, $sig,
        [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)) {
        throw 'Invalid PaperDesk release signature.'
    }
} finally { $verifier.Dispose() }
$manifest = [Text.Encoding]::UTF8.GetString($doc) | ConvertFrom-Json
if ($manifest.schema -ne 1 -or $manifest.tag -cne $Tag -or $manifest.assets.Count -ne 2) { throw 'Invalid release metadata.' }
$count = 0
foreach ($name in @('PaperDesk-Setup-win-x64.exe', 'PaperDesk-Portable-win-x64.zip')) {
    $expected = @($manifest.assets | Where-Object { $_.name -ceq $name })
    if ($expected.Count -ne 1) { throw "Missing or duplicate entry: $name" }
    if (!(Test-Path -LiteralPath (Join-Path $folder $name))) { continue }
    $file = Get-Item -LiteralPath (Join-Path $folder $name)
    if ($file.Length -ne $expected[0].size -or (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne $expected[0].sha256) {
        throw "Invalid package: $name"
    }
    Write-Output "Verified $name for $Tag"
    $count++
}
if (!$count) { throw 'Supply at least one package to verify.' }
