<#
    Builds TaskbarSpeedo into a single portable exe using the Roslyn compiler that ships
    with VS2019 Build Tools, targeting the .NET Framework 4.x that is built into Windows 11.
    No .NET SDK required.

    Usage:  pwsh -File build.ps1            # build to .\dist\TaskbarSpeedo.exe
            pwsh -File build.ps1 -Run       # build then launch
#>
param([switch]$Run)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src  = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

# --- locate the Roslyn C# compiler ---
$cscCandidates = @(
    'C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe',
    'C:\Program Files\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe',
    'C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw "Roslyn csc.exe not found. Install VS Build Tools (C# workload)." }

# --- locate the .NET Framework reference assemblies ---
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path $fw)) { throw ".NET Framework 4.x not found at $fw" }

$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll') |
        ForEach-Object { "-reference:$(Join-Path $fw $_)" }

$sources  = Get-ChildItem -Path $src -Filter *.cs | ForEach-Object { $_.FullName }
$manifest = Join-Path $src 'app.manifest'
$icon     = Join-Path $src 'TaskbarSpeedo.ico'
$out      = Join-Path $dist 'TaskbarSpeedo.exe'

$args = @(
    '-nologo','-langversion:7.3','-optimize+','-target:winexe',
    "-out:$out","-win32manifest:$manifest"
)
if (Test-Path $icon) { $args += "-win32icon:$icon" }
$args += $refs
$args += $sources

Write-Host "Compiling with: $csc" -ForegroundColor Cyan
& $csc @args
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }

$size = [math]::Round((Get-Item $out).Length / 1KB, 1)
Write-Host "Built $out ($size KB)" -ForegroundColor Green

if ($Run) { Start-Process $out }
