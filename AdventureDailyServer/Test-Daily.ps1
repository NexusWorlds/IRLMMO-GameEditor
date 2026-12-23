#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer')
$ErrorActionPreference='Stop'
$tests=Join-Path (Resolve-Path -LiteralPath $ServerRoot).Path 'server\IRLMMO.Tests'
$project=(Resolve-Path (Join-Path $tests 'IRLMMO.Tests.csproj')).Path
$fixture=(Resolve-Path (Join-Path $PSScriptRoot '..\Maps\frostlight_bellrunner.zip')).Path
$source=Join-Path $PSScriptRoot 'FrostlightClaimCheck.cs'
$target=Join-Path $tests ('FrostlightClaimCheck'+[guid]::NewGuid().ToString('N')+'.cs')
$hash=(Get-FileHash -LiteralPath $source).Hash
$old=$env:IRLMMO_DAILY_FIXTURE
[IO.File]::Copy($source,$target,$false)
try{
    $env:IRLMMO_DAILY_FIXTURE=$fixture
    dotnet test $project -c Release --filter 'FullyQualifiedName~FrostlightVillageDailyUsesInventoryAndResets' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE -ne 0){throw 'Daily integration test failed.'}
}finally{
    $env:IRLMMO_DAILY_FIXTURE=$old
    if((Get-FileHash -LiteralPath $target).Hash -eq $hash){Remove-Item -LiteralPath $target}
}
