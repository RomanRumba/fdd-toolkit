<#
.SYNOPSIS
    Adds an EF Core migration for every database provider after a change to the model.

.DESCRIPTION
    The toolkit's model is the same for SQLite, SQL Server and PostgreSQL, but EF Core writes provider-specific column
    types into migrations. So each provider keeps its own set:
      SQLite      src/Fdd.Core/Persistence/Migrations
      SQL Server  src/Fdd.Persistence.SqlServer/Migrations
      PostgreSQL  src/Fdd.Persistence.Postgres/Migrations
    Run this once per model change, with one name for all three.

.EXAMPLE
    ./scripts/add-migration.ps1 AttachmentTags
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z][A-Za-z0-9]*$')]
    [string] $Name
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$providers = @(
    @{ Label = 'SQLite';     Project = 'src/Fdd.Core';                    Output = 'Persistence/Migrations' },
    @{ Label = 'SQL Server'; Project = 'src/Fdd.Persistence.SqlServer';   Output = 'Migrations' },
    @{ Label = 'PostgreSQL'; Project = 'src/Fdd.Persistence.Postgres';    Output = 'Migrations' }
)

Push-Location $root
try {
    dotnet tool restore | Out-Null
    $added = @()
    foreach ($p in $providers) {
        Write-Host "$($p.Label): $Name"
        dotnet ef migrations add $Name --project $p.Project --startup-project $p.Project --output-dir $p.Output
        if ($LASTEXITCODE -ne 0) {
            $undo = $added | ForEach-Object { "  dotnet ef migrations remove --project $($_.Project) --startup-project $($_.Project)" }
            throw "The $($p.Label) migration failed. Already added for: $(($added | ForEach-Object Label) -join ', '). To undo them:`n$($undo -join "`n")"
        }
        $added += $p
    }
    Write-Host "Added $Name for SQLite, SQL Server and PostgreSQL. Run the tests on each: see README.md, Development."
}
finally {
    Pop-Location
}
