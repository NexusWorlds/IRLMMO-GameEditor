#Requires -Version 5.1
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer')
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
$rows=Get-Content (Join-Path $PSScriptRoot 'Manifest.json') -Raw|ConvertFrom-Json
foreach($row in $rows){
    $src=Join-Path $PSScriptRoot ('Files/'+$row.path)
    $dest=Join-Path $root $row.path
    if([IO.File]::ReadAllText($src).Replace("`r","").TrimEnd() -cne [IO.File]::ReadAllText($dest).Replace("`r","").TrimEnd()){
        throw "Unverified source $dest"
    }
}
Push-Location -LiteralPath $root
try{
    dotnet build server/IRLMMO.Api/IRLMMO.Api.csproj -c Release
    if($LASTEXITCODE -ne 0){throw 'Server build failed.'}
    & (Join-Path $PSScriptRoot 'Daily/Test-Daily.ps1') -ServerRoot $root
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~WorldBoss|FullyQualifiedName~Angel|FullyQualifiedName~DungeonFinder' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE -ne 0){throw 'World boss or finder regression tests failed.'}
    Write-Host 'Server build and focused tests passed. PostgreSQL migration and live gameplay still require staging verification.'
}finally{Pop-Location}
