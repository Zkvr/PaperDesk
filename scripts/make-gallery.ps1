#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Photo,
    [Parameter(Mandatory)][string]$Output,
    [ValidateSet('gallery','hero','clip','trace','stack','projects')]
    [string[]]$Scene = @('gallery','hero','clip','trace','stack','projects')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$photoPath = (Resolve-Path -LiteralPath $Photo).Path
if (Test-Path -LiteralPath $Output) { throw 'Choose a new directory for the stills, frames and test profiles.' }
$destination = (New-Item -ItemType Directory -Path $Output).FullName
$codec = (Get-Command ffmpeg.exe -CommandType Application).Source

# Use an original, non-private square PNG. This operates actual WPF windows in
# fresh, local test profiles on a 100% DPI display with animations enabled.
$animations = @{
    hero     = @('hero',1120,256,3)
    clip     = @('capture',864,192,4)
    trace    = @('tracing',960,256,3)
    stack    = @('stacks',864,144,4)
    projects = @('projects',1040,256,3)
}
Push-Location $root
try {
    dotnet build PaperDesk.Desktop.Tests -c Release
    if ($LASTEXITCODE) { throw 'Build failed.' }
    $test = 'PaperDesk.Desktop.Tests\bin\Release\net10.0-windows10.0.17763.0\PaperDesk.Desktop.Tests.dll'
    foreach ($id in $Scene) {
        $frames = Join-Path $destination $id
        dotnet $test --story $frames $photoPath $id
        if ($LASTEXITCODE) { throw "Scene failed: $id" }
        if ($id -eq 'gallery') { continue }
        $file,$width,$colors,$scale = $animations[$id]
        $source = Join-Path $frames 'frame-%04d.png'
        $filters = "[0:v]fps=25,scale=$($width):-2:flags=lanczos,split[a][b];[a]palettegen=max_colors=$($colors):stats_mode=full:reserve_transparent=1[p];[b][p]paletteuse=dither=bayer:bayer_scale=$($scale):diff_mode=rectangle"
        & $codec -nostdin -loglevel error -n -framerate 25 -i $source -filter_complex $filters -gifflags +transdiff+offsetting -loop 0 -f gif (Join-Path $destination "$file.gif")
        if ($LASTEXITCODE) { throw "GIF encoding failed: $file" }
    }
} finally { Pop-Location }
