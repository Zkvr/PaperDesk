param([Parameter(Mandatory)][string]$Publish)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$terms = Join-Path $Publish 'licenses'
$dependencies = Get-Content -LiteralPath (Join-Path $Publish 'PaperDesk.deps.json') -Raw -Encoding utf8 | ConvertFrom-Json
$reviewed = Get-Content -LiteralPath (Join-Path $terms 'components.json') -Raw -Encoding utf8 | ConvertFrom-Json
$external = @($dependencies.libraries.PSObject.Properties.Name | Where-Object { $_ -cnotmatch '^PaperDesk(\.Core|\.Storage)?/' })
$change = Compare-Object -ReferenceObject $reviewed.PSObject.Properties.Name -DifferenceObject $external -CaseSensitive
if ($change) {
    throw "Check licenses/components.json and the corresponding upstream notices for: $($change.InputObject -join ', ')"
}
$required = @('Onest-OFL.txt', 'Caveat-OFL.txt', 'InnoSetup-LICENSE.txt', 'README.md')
foreach ($entry in $reviewed.PSObject.Properties) { $required += @($entry.Value) }
foreach ($name in ($required | Sort-Object -Unique)) {
    if ($name -notmatch '^[A-Za-z0-9._-]+\.(txt|md)$' -or (Get-Item -LiteralPath (Join-Path $terms $name)).Length -lt 100) {
        throw "Missing third-party terms: $name"
    }
}

$editor = Join-Path $root 'PaperDesk.Desktop\WebEditor'
$notices = Get-Content -LiteralPath (Join-Path $Publish 'WebEditor\THIRD-PARTY-NOTICES.txt') -Raw -Encoding utf8
$npm = Get-Content -LiteralPath (Join-Path $editor 'package-lock.json') -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
$count = 0
foreach ($key in $npm.packages.Keys) {
    $package = $npm.packages[$key]
    if (!$key -or $package.dev) { continue }
    $name = ($key -split 'node_modules/')[-1]
    if ($package.license -cne 'MIT' -or !$notices.Contains("$name $($package.version) " + [char]0x2014 + " MIT")) {
        throw "Review license and notices for $name $($package.version)"
    }
    $count++
}
if (!$count) { throw 'No editor dependencies were checked.' }
Write-Host "Checked notices for $($external.Count) runtime entries and $count editor packages."
