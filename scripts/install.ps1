<#
.SYNOPSIS
    Installs or updates the FDD Toolkit (fdd and fdd-mcp) on Windows from a GitHub release. No .NET is needed.

.DESCRIPTION
    Downloads the ready-to-run build for this computer, checks it against the release's SHA256SUMS, and puts fdd.exe
    and fdd-mcp.exe in a folder on your PATH (default: %LOCALAPPDATA%\fdd\bin).
    Run it again to update, or with -Version to install another version (for a downgrade, see fdd downgrade first).
    After an update or a downgrade, run fdd update in each project.

.EXAMPLE
    irm https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts/install.ps1 | iex
.EXAMPLE
    ./install.ps1 -Version 0.16.0
#>
param(
    [string] $Version = 'latest',
    [string] $InstallDir = (Join-Path $env:LOCALAPPDATA 'fdd\bin'),
    [string] $Repository = 'RomanRumba/fdd-toolkit'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$rid = switch ($env:PROCESSOR_ARCHITECTURE) {
    'AMD64' { 'win-x64' }
    'ARM64' { 'win-arm64' }
    default { throw "FDD Toolkit has no build for $($env:PROCESSOR_ARCHITECTURE) Windows." }
}

$api = if ($Version -eq 'latest') { "https://api.github.com/repos/$Repository/releases/latest" }
       else { "https://api.github.com/repos/$Repository/releases/tags/v$($Version.TrimStart('v'))" }
$release = Invoke-RestMethod -Uri $api -Headers @{ 'User-Agent' = 'fdd-install' }
$tag = $release.tag_name
$name = "fdd-$($tag.TrimStart('v'))-$rid.zip"
$asset = $release.assets | Where-Object name -eq $name
$sums = $release.assets | Where-Object name -eq 'SHA256SUMS'
if (-not $asset) { throw "Release $tag has no $name." }

$temp = Join-Path ([IO.Path]::GetTempPath()) "fdd-install-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    Write-Host "Downloading FDD Toolkit $tag ($rid)"
    $zip = Join-Path $temp $name
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $zip -Headers @{ 'User-Agent' = 'fdd-install' }

    if ($sums) {
        $expected = ((Invoke-RestMethod -Uri $sums.browser_download_url -Headers @{ 'User-Agent' = 'fdd-install' }) -split "`n" |
            Where-Object { $_ -match "\s\*?$([regex]::Escape($name))$" } | Select-Object -First 1) -replace '\s.*$', ''
        $actual = (Get-FileHash $zip -Algorithm SHA256).Hash
        if (-not $expected -or $expected -ne $actual.ToLowerInvariant()) { throw "The checksum of $name does not agree with SHA256SUMS. Nothing was installed." }
    }

    $unpacked = Join-Path $temp 'files'
    Expand-Archive -Path $zip -DestinationPath $unpacked
    New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
    try {
        Copy-Item -Path (Join-Path $unpacked '*') -Destination $InstallDir -Recurse -Force
    }
    catch {
        throw "Could not write to $InstallDir ($($_.Exception.Message)). A session that was set up before 0.16.0 may run fdd-mcp from there: close it, then try again."
    }
}
finally {
    Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
}

$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
if (-not (($userPath -split ';') -contains $InstallDir)) {
    [Environment]::SetEnvironmentVariable('Path', (@($userPath, $InstallDir) | Where-Object { $_ }) -join ';', 'User')
    Write-Host "Added $InstallDir to your PATH. Open a new terminal to use fdd."
}
$env:Path = "$env:Path;$InstallDir"

Write-Host "Installed FDD Toolkit $tag in $InstallDir."
Write-Host 'New project: fdd init.   Existing project: fdd update (in the project folder).'
