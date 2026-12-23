#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',[switch]$Apply,[switch]$RebuildApi)
$ErrorActionPreference='Stop'
& "$PSScriptRoot/Install-FrostlightPublication.ps1" -ServerRoot $ServerRoot -Apply:$Apply
if(!$Apply){return}
& "$PSScriptRoot/Verify-FrostlightPublication.ps1" -ServerRoot $ServerRoot
if(!$RebuildApi){return}
Push-Location -LiteralPath (Join-Path $ServerRoot 'deploy')
try{
    docker compose up -d --no-deps --build irlmmo-api
    if($LASTEXITCODE -ne 0){throw 'API deployment failed. Check Docker Compose output.'}
    docker compose ps irlmmo-api
    Write-Host 'API rebuild requested. Wait for API startup, then use a fresh dungeon code to publish the schedule in the editor.'
}finally{Pop-Location}
