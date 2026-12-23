param([switch]$Demo)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if ($Demo) { dotnet run --project src/BookProof.App -- --demo }
else { dotnet run --project src/BookProof.App }
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
