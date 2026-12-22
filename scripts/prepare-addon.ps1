# Builds the app and puts the result in addon/app, ready for Home Assistant to package.
# Home Assistant uses the addon folder as the Docker build context, so the app must sit inside it.
# The build is portable .NET, so the same files run on amd64 and aarch64. addon/app is gitignored.
# Run this again whenever src/ changes.

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$addon = Join-Path $root 'addon'
$app = Join-Path $addon 'app'

# A separate build folder, so a running copy of the app that locks src/Grubbling/bin cannot block this.
$buildFolder = Join-Path $root 'artifacts\addon-build\'

# The add-on version is written in addon/config.yaml only. The app shows it on the Settings page, so the build reads it from there.
# The value may be quoted or not, so both "0.13.2" and 0.13.2 work.
$versionLine = Select-String -Path (Join-Path $addon 'config.yaml') -Pattern '^version:\s*["'']?([^"''\s#]+)' | Select-Object -First 1
if (-not $versionLine) {
    throw "No version found in addon/config.yaml."
}

$version = $versionLine.Matches[0].Groups[1].Value

# Start clean so files deleted from src/ do not linger in the image.
if (Test-Path $app) {
    Remove-Item -Recurse -Force $app
}

dotnet publish (Join-Path $root 'src\Grubbling\Grubbling.csproj') -c Release -o $app "-p:BaseOutputPath=$buildFolder" "-p:Version=$version"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed (exit code $LASTEXITCODE)."
}

Write-Host "App built into $app"
