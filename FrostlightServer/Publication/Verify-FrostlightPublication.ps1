#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer')
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
foreach($row in (Get-Content "$PSScriptRoot/Manifest.json" -Raw | ConvertFrom-Json)){
    $expected=[IO.File]::ReadAllText((Join-Path "$PSScriptRoot/Files" $row.path)).Replace([string][char]13,'').TrimEnd()
    $actual=[IO.File]::ReadAllText((Join-Path $root $row.path)).Replace([string][char]13,'').TrimEnd()
    if($actual -cne $expected){throw "Unverified source $($row.path)"}
}
$file=[IO.Path]::GetTempFileName()
$prior=$env:IRLMMO_FROSTLIGHT_RELEASES
Push-Location -LiteralPath (Join-Path $root 'deploy')
try{
    $sql="SELECT id,stage,revision,replace(encode(archive,'base64'),chr(10),'') FROM authored_dungeon_current WHERE id IN ('frostlight_bellrunner','frostlight_forest','frostlight_market_preview') ORDER BY id;"
    $records=@($sql | docker compose exec -T postgres-postgis sh -c 'psql -XAtq -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "${POSTGRES_DB:-$POSTGRES_USER}"')
    if($LASTEXITCODE -ne 0){throw 'Could not read current map releases. No deployment performed.'}
    foreach($line in $records){
        $parts=$line.Split('|',4)
        if($parts.Count -ne 4 -or $parts[2] -notmatch '^[0-9a-f]{64}$'){throw 'Unexpected database output.'}
        Write-Host "$($parts[0]) $($parts[1]) $($parts[2].Substring(0,8))"
    }
    if($records.Count -ne 3){throw "Expected three saved Frostlight releases, found $($records.Count)."}
    [IO.File]::WriteAllLines($file,[string[]]$records,[Text.Encoding]::ASCII)
    $env:IRLMMO_FROSTLIGHT_RELEASES=$file
    Set-Location -LiteralPath $root
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~FrostlightPublicationTests|FullyQualifiedName~WorldBossLobbyTests' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE -ne 0){throw 'Release validation failed. Keep the current API running and review the error above.'}
    Write-Host 'Frostlight publication checks passed. The audience is unchanged.'
}finally{
    $env:IRLMMO_FROSTLIGHT_RELEASES=$prior
    Pop-Location
    Remove-Item -LiteralPath $file
}
