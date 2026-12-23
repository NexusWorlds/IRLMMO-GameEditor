#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',[switch]$Apply,[switch]$RebuildApi)
$ErrorActionPreference='Stop'
& "$PSScriptRoot/Install-Kragthorn.ps1" -ServerRoot $ServerRoot -Apply:$Apply
if(!$Apply){return}
& "$PSScriptRoot/Verify-Kragthorn.ps1" -ServerRoot $ServerRoot
if(!$RebuildApi){return}
Push-Location -LiteralPath (Join-Path $ServerRoot 'deploy')
try{
    docker compose up -d --no-deps --build irlmmo-api
    if($LASTEXITCODE -ne 0){throw 'API deployment failed. Check Docker Compose output.'}
    docker compose ps irlmmo-api
    $address=docker compose port irlmmo-api 8080 | Select-Object -First 1
    if($address -notmatch ':(\d+)$'){
        Write-Warning 'API rebuilt. No published port found for the local readiness check. Verify startup in the API logs.'
        return
    }
    $uri="http://127.0.0.1:$($Matches[1])/health/ready"
    $deadline=[DateTime]::UtcNow.AddMinutes(2)
    do{
        try{
            $response=Invoke-WebRequest -UseBasicParsing -Uri $uri -TimeoutSec 3 -MaximumRedirection 0
            if($response.StatusCode -eq 200){
                Write-Host 'GameServer API is ready. Kragthorn 739 installed.'
                return
            }
        }catch{$reason=$_.Exception.Message}
        Start-Sleep -Seconds 2
    }while([DateTime]::UtcNow -lt $deadline)
    throw "API rebuilt but readiness unconfirmed at $uri. $reason Check docker compose logs --tail 60 irlmmo-api."
}finally{Pop-Location}
