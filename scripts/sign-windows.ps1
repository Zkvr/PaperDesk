#requires -Version 7.4
[CmdletBinding(DefaultParameterSetName='Sign')]
param(
    [Parameter(Mandatory)][string]$Configuration,
    [Parameter(Mandatory, ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(Mandatory, ParameterSetName='Sign')][string]$File,
    [Parameter(ParameterSetName='Sign')][switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
$config = Get-Content -LiteralPath $Configuration -Raw -Encoding utf8 | ConvertFrom-Json
function Get-MicrosoftTool([string]$Path) {
    $tool = (Resolve-Path -LiteralPath $Path).Path
    $signature = Get-AuthenticodeSignature -LiteralPath $tool
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(^|, )O=Microsoft Corporation(,|$)') {
        throw 'Only use Microsoft-signed signing tools.'
    }
    return $tool
}
$signTool = Get-MicrosoftTool $config.signTool
if ([IO.Path]::GetFileName($signTool) -ine 'signtool.exe' -or [string]::IsNullOrWhiteSpace($config.subject)) {
    throw 'Set the path to SignTool and the exact expected publisher subject.'
}
$arguments = @('sign', '/fd', 'SHA256', '/d', 'PaperDesk', '/du', 'https://github.com/Zkvr/PaperDesk')
if ($config.provider -ceq 'ArtifactSigning') {
    $dlib = Get-MicrosoftTool $config.dlib
    $metadata = (Resolve-Path -LiteralPath $config.metadata).Path
    $details = Get-Content -LiteralPath $metadata -Raw -Encoding utf8 | ConvertFrom-Json
    if ($details.Endpoint -notmatch '^https://[a-z0-9-]+\.codesigning\.azure\.net/?$' -or
        !$details.CodeSigningAccountName -or !$details.CertificateProfileName) {
        throw 'Expected an Azure public cloud signing profile.'
    }
    $arguments += @('/tr', 'https://timestamp.acs.microsoft.com', '/td', 'SHA256', '/dlib', $dlib, '/dmdf', $metadata)
} elseif ($config.provider -ceq 'Certificate') {
    if ($config.thumbprint -notmatch '^[A-Fa-f0-9]{40}$' -or $config.timestamp -notmatch '^https?://[A-Za-z0-9.-]+(/[^ ]*)?$') {
        throw 'Specify a certificate thumbprint and an RFC 3161 timestamp service.'
    }
    $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$($config.thumbprint)"
    if (!$cert.HasPrivateKey -or $cert.Subject -cne $config.subject -or $cert.Subject -eq $cert.Issuer -or
        $cert.EnhancedKeyUsageList.ObjectId -notcontains '1.3.6.1.5.5.7.3.3' -or !$cert.Verify()) {
        throw 'Expected a trusted code signing certificate for the selected publisher.'
    }
    $arguments += @('/sha1', $config.thumbprint, '/tr', $config.timestamp, '/td', 'SHA256')
} else {
    throw 'Specify ArtifactSigning or Certificate explicitly.'
}
if ($CheckOnly) { return }
$path = (Resolve-Path -LiteralPath $File).Path
$item = Get-Item -LiteralPath $path
if ($item.Extension -notin @('.exe','.dll','.tmp') -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Expected a regular Windows binary.'
}
if (!$VerifyOnly) {
    & $signTool @arguments $path
    if ($LASTEXITCODE) { throw "Windows signing failed for $path" }
}
& $signTool verify /pa /all /tw $path
if ($LASTEXITCODE) { throw "Windows trust or timestamp verification failed for $path" }
$signature = Get-AuthenticodeSignature -LiteralPath $path
if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or $signature.SignerCertificate.Subject -cne $config.subject -or
    ($config.provider -eq 'Certificate' -and $signature.SignerCertificate.Thumbprint -ne $config.thumbprint)) {
    throw "Invalid publisher or missing timestamp for $path"
}
