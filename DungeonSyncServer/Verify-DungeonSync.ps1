#Requires -Version 5.1
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer')
$ErrorActionPreference='Stop'
foreach($row in (Get-Content "$PSScriptRoot/Manifest.json" -Raw|ConvertFrom-Json)){
    $source=Join-Path $PSScriptRoot ('Files/'+$row.path)
    $installed=Join-Path $ServerRoot $row.path
    if([IO.File]::ReadAllText($source) -cne [IO.File]::ReadAllText($installed)){throw "Mismatch in $installed"}
}
Push-Location $ServerRoot
try {
    foreach($project in @('IRLMMO.Api','IRLMMO.Admin')){
        dotnet build "server/$project/$project.csproj" -c Release
        if($LASTEXITCODE){throw "$project failed to build."}
    }
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~DungeonFinder' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE){throw "Dungeon tests failed."}
    Write-Host 'Verified the API, portal and dungeon test run. Rebuild both containers.'
}finally{Pop-Location}
