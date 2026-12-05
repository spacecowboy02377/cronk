# Builds Cronk for Windows into windows/artifacts/Cronk: a self-contained Cronk.exe with his art and fonts
# beside it. With -Zip it also makes windows/artifacts/Cronk-Windows.zip to hand out.
#
#   powershell -ExecutionPolicy Bypass -File windows/publish.ps1 [-Zip]

[CmdletBinding()]
param(
    [switch]$Zip
)

$ErrorActionPreference = 'Stop'
$windows = $PSScriptRoot
$repo = Split-Path $windows -Parent
$out = Join-Path $windows 'artifacts\Cronk'

# The first dotnet that has a .NET 10 SDK: the one on PATH may be an older machine-wide install.
function Find-Dotnet {
    $candidates = @(
        (Get-Command dotnet -ErrorAction SilentlyContinue | ForEach-Object Source),
        (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'),
        (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe')
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -Unique
    foreach ($dotnet in $candidates) {
        if (& $dotnet --list-sdks 2>$null | Where-Object { $_ -match '^10\.' }) { return $dotnet }
    }
    throw 'The .NET 10 SDK is missing: install it from https://dotnet.microsoft.com/download/dotnet/10.0'
}

function Invoke-Checked([string]$what, [scriptblock]$command) {
    Write-Host "== $what"
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit $LASTEXITCODE)" }
}

$dotnet = Find-Dotnet

Invoke-Checked 'Publishing Cronk.exe' {
    & $dotnet publish (Join-Path $windows 'src\Cronk.App') -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $out -nologo
}

Invoke-Checked 'Packing his art' {
    & $dotnet run --project (Join-Path $windows 'src\Cronk.Pack') -c Release -- `
        (Join-Path $repo 'art') (Join-Path $out 'art')
}

Get-ChildItem $out -Filter *.pdb | Remove-Item -Confirm:$false

if ($Zip) {
    $zipPath = Join-Path $windows 'artifacts\Cronk-Windows.zip'
    if (Test-Path $zipPath) { Remove-Item $zipPath -Confirm:$false }
    Write-Host "== Zipping $zipPath"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($out, $zipPath,
        [System.IO.Compression.CompressionLevel]::Optimal, $true)
}

Write-Host "Done: $(Join-Path $out 'Cronk.exe')"
