param([switch]$Package)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'ArcaneVaultRazer.csproj'
dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { throw 'Plugin compilation failed.' }
if ($Package) {
    if (-not (Get-Command logiplugintool -ErrorAction SilentlyContinue)) {
        throw 'Install the current SDK packaging tool: dotnet tool install -g LogiPluginTool'
    }
    $output = Join-Path $root 'bin\Release'
    $stage = Join-Path $root 'plugin-stage'
    New-Item -ItemType Directory -Force -Path (Join-Path $stage 'metadata'), (Join-Path $stage 'bin') | Out-Null
    Copy-Item (Join-Path $root 'package\metadata\LoupedeckPackage.yaml') (Join-Path $stage 'metadata\LoupedeckPackage.yaml') -Force
    Get-ChildItem $output -File | Copy-Item -Destination (Join-Path $stage 'bin') -Force
    if (-not (Test-Path (Join-Path $stage 'bin\ArcaneVaultRazerPlugin.dll'))) { throw 'Compiled plugin DLL missing.' }
    $file = Join-Path $root 'ArcaneVaultRazer_0_2_0.lplug4'
    logiplugintool pack $stage $file
    if ($LASTEXITCODE -ne 0) { throw 'Plugin packaging failed.' }
    logiplugintool verify $file
    if ($LASTEXITCODE -ne 0) { throw 'Package verification failed.' }
    Write-Host "Package ready: $file"
}
