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
Push-Location -LiteralPath $root
try {
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~KragthornTests|FullyQualifiedName~AngelTests|FullyQualifiedName~WorldBossLobbyTests|FullyQualifiedName~WorldBossIsolationTests|FullyQualifiedName~RaidCombatReportingTests' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE -ne 0){throw 'Server checks failed. The API has not been restarted.'}
    Write-Host 'Kragthorn 739 server checks passed.'
} finally {Pop-Location}
