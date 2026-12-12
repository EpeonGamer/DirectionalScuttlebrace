# Builds the plugin and zips a Thunderstore-ready package into dist\.
# Extra arguments are passed to dotnet build, e.g. .\package.ps1 -p:GaleProfile=Tweaks
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$manifestPath = Join-Path $root 'thunderstore\manifest.json'
$iconPath     = Join-Path $root 'thunderstore\icon.png'
$sourcePath   = Join-Path $root 'src\DirectionalScuttlebrace.cs'

if (-not (Test-Path $iconPath)) {
    throw "Missing thunderstore\icon.png (Thunderstore needs a 256x256 PNG)."
}

# Keep the manifest version and the plugin version in step.
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
$pluginVersion = [regex]::Match((Get-Content $sourcePath -Raw), 'PluginVersion\s*=\s*"([^"]+)"').Groups[1].Value
if ($manifest.version_number -ne $pluginVersion) {
    throw "Version mismatch: manifest.json says $($manifest.version_number), PluginVersion says $pluginVersion."
}

dotnet build (Join-Path $root 'src') -c Release -nologo @args
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

$stage = Join-Path $root 'dist\stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

Copy-Item (Join-Path $root 'src\bin\Release\DirectionalScuttlebrace.dll') $stage
Copy-Item $manifestPath, $iconPath $stage
Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md') $stage

$zip = Join-Path $root "dist\$($manifest.name)-$($manifest.version_number).zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Remove-Item $stage -Recurse -Force

Write-Host "Package ready: $zip"
