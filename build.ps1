# OpenStalk Bridge - build everything into .\dist
#   Requirements: Visual Studio 2022 (Desktop C++ workload) or Build Tools, CMake, .NET 8 SDK,
#                 SCS SDK extracted to .\plugin\sdk (so that plugin\sdk\include\scssdk_input.h exists)
#   Usage:  powershell -ExecutionPolicy Bypass -File .\build.ps1   [-SdkDir C:\path\to\scs_sdk]
param([string]$SdkDir = "$PSScriptRoot\plugin\sdk")
$ErrorActionPreference = "Stop"

function Run($exe, [string[]]$argList) {
    & $exe @argList
    if ($LASTEXITCODE -ne 0) { throw "$exe failed with exit code $LASTEXITCODE" }
}

$dist = Join-Path $PSScriptRoot "dist"
$build = Join-Path $PSScriptRoot "build\plugin"
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
if (Test-Path "$PSScriptRoot\dist-installer") { Remove-Item "$PSScriptRoot\dist-installer" -Recurse -Force }

# one version number for everything: the <Version> in the app's .csproj
[xml]$proj = Get-Content "$PSScriptRoot\app\OpenStalkBridge.csproj"
$version = ($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
Write-Host "Version $version"

Write-Host "== Plugin (C++) ==" -ForegroundColor Cyan
Run cmake @("-S", "$PSScriptRoot\plugin", "-B", $build, "-A", "x64", "-DSCS_SDK_DIR=$SdkDir", "-DOSB_VERSION=$version")
Run cmake @("--build", $build, "--config", "Release")

Write-Host "== OMSI 2 plugin (C++, 32-bit) ==" -ForegroundColor Cyan
$buildOmsi = Join-Path $PSScriptRoot "build\plugin_omsi"
Run cmake @("-S", "$PSScriptRoot\plugin_omsi", "-B", $buildOmsi, "-A", "Win32", "-DOSB_VERSION=$version")
Run cmake @("--build", $buildOmsi, "--config", "Release")

Write-Host "== App (C#) ==" -ForegroundColor Cyan
Run dotnet @("publish", "$PSScriptRoot\app\OpenStalkBridge.csproj", "-c", "Release", "-r", "win-x64",
             "--self-contained", "true", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
             "-o", $dist)

New-Item -ItemType Directory -Force (Join-Path $dist "plugin") | Out-Null
Copy-Item (Join-Path $build "Release\openstalk_plugin.dll") (Join-Path $dist "plugin\")
Copy-Item "$PSScriptRoot\plugin\openstalk_inputs.txt" (Join-Path $dist "plugin\")
# OMSI 2: the app copies both files into OMSI 2\plugins
New-Item -ItemType Directory -Force (Join-Path $dist "plugin\omsi") | Out-Null
Copy-Item (Join-Path $buildOmsi "Release\openstalk_omsi.dll") (Join-Path $dist "plugin\omsi\")
Copy-Item "$PSScriptRoot\plugin_omsi\openstalk_omsi.opl" (Join-Path $dist "plugin\omsi\")
Copy-Item "$PSScriptRoot\plugin_omsi\omsi_test.ps1" (Join-Path $dist "plugin\omsi\")
Copy-Item "$PSScriptRoot\plugin_omsi\omsi_test.bat" (Join-Path $dist "plugin\omsi\")
# BeamNG.drive mod: the app copies this zip into BeamNG's mods folder (lua\ at the top of the zip)
# .NET ZipFile writes "/" in the paths (Compress-Archive in Windows PowerShell writes "\", which BeamNG cannot read)
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory("$PSScriptRoot\beamng", (Join-Path $dist "plugin\OpenStalkBridge_BeamNG.zip"))
Copy-Item "$PSScriptRoot\README.md" $dist

# ---- installer (Inno Setup 6) ----
$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
    Write-Host "== Installer ==" -ForegroundColor Cyan
    Run $iscc @("/DMyAppVersion=$version", "$PSScriptRoot\installer\OpenStalkBridge.iss")
    Write-Host "Installer -> $PSScriptRoot\dist-installer" -ForegroundColor Green
} else {
    Write-Host "Inno Setup 6 not found - skipping the installer (https://jrsoftware.org/isdl.php)" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "Done -> $dist" -ForegroundColor Green
Write-Host "Run dist\OpenStalkBridge.exe, then Settings > Install plugin."
