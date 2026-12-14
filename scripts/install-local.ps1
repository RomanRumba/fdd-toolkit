<#
.SYNOPSIS
    Builds the toolkit from this repository and installs it as the global fdd and fdd-mcp tools.

.DESCRIPTION
    Each run gets its own version (for example 0.16.0-dev.20261214153000), so dotnet never installs an old build
    from its cache. The tools can be installed while Claude Code sessions run, because the sessions start a copy of
    fdd-mcp (see fdd update), not the installed tool.

    With -Project, it also runs fdd update in that project folder.

.EXAMPLE
    ./scripts/install-local.ps1
.EXAMPLE
    ./scripts/install-local.ps1 -Project C:\Repos\MyApp
#>
param(
    [string] $Project
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$suffix = "dev." + (Get-Date).ToUniversalTime().ToString('yyyyMMddHHmmss')
$artifacts = Join-Path $root 'artifacts'

Push-Location $root
try {
    Write-Host "Building FDD Toolkit ($suffix)"
    dotnet pack Fdd.sln -c Release -o $artifacts -p:VersionSuffix=$suffix --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'dotnet pack failed.' }

    $version = (Get-ChildItem $artifacts -Filter "Fdd.Toolkit.Server.*-$suffix.nupkg" | Select-Object -First 1).Name `
        -replace '^Fdd\.Toolkit\.Server\.', '' -replace '\.nupkg$', ''
    if (-not $version) { throw "No package for $suffix in $artifacts." }

    foreach ($tool in 'Fdd.Toolkit', 'Fdd.Toolkit.Server') {
        # update installs a tool that is missing too (.NET 8 SDK and later); --allow-downgrade covers an older build.
        dotnet tool update -g $tool --add-source $artifacts --version $version --allow-downgrade
        if ($LASTEXITCODE -ne 0) { throw "Could not install $tool $version. If a session still runs the tool itself (set up before 0.16.0), close it, then try again." }
    }
    Write-Host "Installed fdd and fdd-mcp $version."

    # Old dev packages are not needed again: each run has its own version.
    Get-ChildItem $artifacts -Filter '*-dev.*.nupkg' | Where-Object { $_.Name -notlike "*-$suffix.nupkg" } | Remove-Item

    if ($Project) {
        fdd update --dir $Project
        if ($LASTEXITCODE -ne 0) { throw 'fdd update failed.' }
    }
    else {
        Write-Host 'In each project: fdd update'
    }
}
finally {
    Pop-Location
}
