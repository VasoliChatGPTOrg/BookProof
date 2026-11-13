param([string]$Runtime = 'win-x64')
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
dotnet publish src/BookProof.App -c Release -r $Runtime --self-contained true -p:PublishSingleFile=false -o "artifacts/$Runtime"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
