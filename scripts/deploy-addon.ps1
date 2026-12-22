# Copies the add-on to Home Assistant's addons share, so Home Assistant can build it as a local add-on. Windows only,
# because it uses robocopy. On macOS or Linux, run prepare-addon.ps1 and copy addon/ with rsync (see the README).
# Example: pwsh scripts/deploy-addon.ps1 -Share \\192.168.1.10\addons\local
# Point -Share at the folder that already holds the installed add-on, so Home Assistant never sees two copies.
# Home Assistant only offers a rebuild when the version in addon/config.yaml changes, so bump it before you deploy.

param(
    [Parameter(Mandatory = $true)]
    [string]$Share,

    [string]$Folder = 'grubbling'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $Share)) {
    throw "Cannot reach $Share. Open it once in Explorer so Windows connects, then run this again."
}

$root = Split-Path -Parent $PSScriptRoot
$addon = Join-Path $root 'addon'
$target = Join-Path $Share $Folder

& (Join-Path $PSScriptRoot 'prepare-addon.ps1')

# Mirror, so files removed here are removed there too. Robocopy exit codes below 8 mean success.
robocopy $addon $target /MIR /R:2 /W:2 /NFL /NDL /NP | Out-Null
if ($LASTEXITCODE -ge 8) {
    throw "Copying to $target failed (robocopy exit code $LASTEXITCODE)."
}

# A local copy is built by Home Assistant from the files copied here. An image line would make it pull the published
# release instead, so the copy never has one.
$config = Join-Path $target 'config.yaml'
(Get-Content $config) | Where-Object { $_ -notmatch '^image:' } | Set-Content $config

Write-Host "Add-on copied to $target"
Write-Host "In Home Assistant: Add-on store, menu, Check for updates. Then install or update Grubbling."
