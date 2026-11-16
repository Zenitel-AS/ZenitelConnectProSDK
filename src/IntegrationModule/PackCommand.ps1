<#
.SYNOPSIS
    Builds the Zenitel.ConnectPro.SDK NuGet package into ./nupkgs and verifies its assembly versions.

.EXAMPLE
    .\PackCommand.ps1                      # release build, version taken from <Version> in the csproj
.EXAMPLE
    .\PackCommand.ps1 -Version 1.2.8-test1 # local test build; always use a prerelease suffix for tests

.NOTES
    AssemblyVersion must stay 1.1.0.0 (see Properties/AssemblyInfo.cs). The script fails if it doesn't.
    For a release, also bump AssemblyFileVersion / AssemblyInformationalVersion in AssemblyInfo.cs.
#>
param(
    [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$project = Join-Path $PSScriptRoot 'IntegrationModule.csproj'
$outDir  = Join-Path $PSScriptRoot 'nupkgs'

if (-not $Version) {
    $Version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
    if (-not $Version) { throw "No <Version> found in $project" }
}

Write-Host "Packing Zenitel.ConnectPro.SDK $Version" -ForegroundColor Cyan

# Remove only this version from the global NuGet cache, so consumers restore the new build instead of a stale one.
$cached = Join-Path $env:USERPROFILE ".nuget\packages\zenitel.connectpro.sdk\$($Version.ToLowerInvariant())"
if (Test-Path $cached) {
    Remove-Item -Recurse -Force $cached
    Write-Host "Removed cached $cached"
}

# Clean, build, then pack the already-built output.
# - Don't pass /t:Rebuild to dotnet pack: it replaces the Pack target and no package is produced.
# - Don't let pack build: GeneratePackageOnBuild in the csproj then races the net48 build (NU5026).
dotnet clean $project -c Release -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet clean failed ($LASTEXITCODE)" }

dotnet build $project -c Release "/p:Version=$Version" /p:GeneratePackageOnBuild=false
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }

dotnet pack $project -c Release -o $outDir --no-build "/p:Version=$Version"
if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed ($LASTEXITCODE)" }

# Verify the assembly versions inside the package.
$nupkg = Join-Path $outDir "Zenitel.ConnectPro.SDK.$Version.nupkg"
$check = Join-Path ([IO.Path]::GetTempPath()) ("sdkcheck_" + [guid]::NewGuid())
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($nupkg, $check)
try {
    foreach ($dll in Get-ChildItem $check -Recurse -Filter 'Zenitel.ConnectPro.SDK.dll') {
        $asmVersion  = [Reflection.AssemblyName]::GetAssemblyName($dll.FullName).Version.ToString()
        $fileVersion = $dll.VersionInfo.FileVersion
        Write-Host ("{0,-15} AssemblyVersion={1}  FileVersion={2}" -f $dll.Directory.Name, $asmVersion, $fileVersion)
        if ($asmVersion -ne '1.1.0.0') {
            throw "AssemblyVersion is $asmVersion, expected 1.1.0.0. Do not publish this package."
        }
    }
}
finally {
    Remove-Item -Recurse -Force $check
}

Write-Host "OK: $nupkg" -ForegroundColor Green
