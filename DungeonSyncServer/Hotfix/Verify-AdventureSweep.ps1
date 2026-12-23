#Requires -Version 5.1
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer')
$ErrorActionPreference='Stop'
foreach($row in (Get-Content "$PSScriptRoot/Manifest.json" -Raw | ConvertFrom-Json)){
    $expected=[IO.File]::ReadAllText((Join-Path "$PSScriptRoot/Files" $row.path)).Replace([string][char]13,'').TrimEnd()
    $actual=[IO.File]::ReadAllText((Join-Path $ServerRoot $row.path)).Replace([string][char]13,'').TrimEnd()
    if($actual -cne $expected){throw "Unverified source $($row.path)"}
}
Push-Location -LiteralPath $ServerRoot
try {
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~AdventureEnemySweepTests' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE -ne 0){throw 'API build or adventure sweep checks failed. Do not restart the API.'}
    Write-Host '738.1 verification passed. Rebuild irlmmo-api only.'
} finally { Pop-Location }
