#Requires -Version 5.1
$ErrorActionPreference='Stop'
$homeDir=(Resolve-Path "$PSScriptRoot/..").Path
$docs=(Resolve-Path "$homeDir/../Docs").Path
$scratch=Join-Path $env:TEMP ('FrostlightPublication-'+[guid]::NewGuid().ToString('N'))
$pkg=Join-Path $scratch 'package'
Expand-Archive -LiteralPath "$docs/Frostlight/IRLMMO-Frostlight-Server-737.zip" -DestinationPath "$scratch/737"
$baseline="$scratch/737/Files"
$api='server/IRLMMO.Api/Endpoints/SeasonPublication.cs'
$service='server/IRLMMO.Infrastructure/Gameplay/WorldBossRitualSummonService.cs'
$test='server/IRLMMO.Tests/FrostlightPublicationTests.cs'
$utf8=New-Object Text.UTF8Encoding($false)
$sha=[Security.Cryptography.SHA256]::Create()
function Get-PublicationStamp([string]$path){
    if(!(Test-Path -LiteralPath $path)){return 'new'}
    $text=[IO.File]::ReadAllText($path).Replace([string][char]13,'').TrimEnd()
    [BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($text))).Replace('-','')
}
foreach($key in @($api,$service,$test)){
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent "$pkg/Files/$key"))
}
Copy-Item -LiteralPath "$homeDir/Source/$api" -Destination "$pkg/Files/$api"
Copy-Item -LiteralPath "$PSScriptRoot/FrostlightPublicationTests.cs" -Destination "$pkg/Files/$test"
$source=[IO.File]::ReadAllText("$baseline/$service").Replace([string][char]13,'')
$start=$source.IndexOf('if (itemKey == Frostlight.Idol',[StringComparison]::Ordinal)
$end=$source.IndexOf('WorldBossRitualCatalog.All.SingleOrDefault(row => row.ItemId == itemKey);',[StringComparison]::Ordinal)
if($start -lt 0 -or $end -lt $start){throw 'Unexpected ritual service source.'}
$new=(Get-Content "$homeDir/Edits.json" -Raw -Encoding UTF8|ConvertFrom-Json).$service[0][1]
if(!$new.Contains('staff preview')){throw 'Missing preview reason.'}
[IO.File]::WriteAllText("$pkg/Files/$service",$source.Substring(0,$start)+$new+$source.Substring($source.IndexOf(';',$end)+1),$utf8)
$manifest=foreach($key in @($api,$service,$test)){
    [pscustomobject]@{path=$key;before=@((Get-PublicationStamp "$baseline/$key"));after=(Get-PublicationStamp "$pkg/Files/$key")}
}
[IO.File]::WriteAllText("$pkg/Manifest.json",($manifest|ConvertTo-Json -Depth 4),$utf8)
$installer=[IO.File]::ReadAllText("$homeDir/Install-Frostlight.ps1").Replace('Frostlight 737','Frostlight publication 738.2').Replace('FrostlightBackup-','PublicationBackup-').Replace('Verify-Frostlight.ps1','Verify-FrostlightPublication.ps1')
$installer=$installer.Replace('^server/IRLMMO\.(Core|Infrastructure|Api|Tests)/([A-Za-z0-9]+/)*[A-Za-z0-9.]+\.cs$','^server/IRLMMO\.(Api/Endpoints/SeasonPublication|Infrastructure/Gameplay/WorldBossRitualSummonService|Tests/FrostlightPublicationTests)\.cs$')
[IO.File]::WriteAllText("$pkg/Install-FrostlightPublication.ps1",$installer,$utf8)
Copy-Item -LiteralPath "$PSScriptRoot/Update-FrostlightPublication.ps1","$PSScriptRoot/Verify-FrostlightPublication.ps1","$PSScriptRoot/README.md" -Destination $pkg
$zip="$docs/IRLMMO-Frostlight-Publication-738.2.zip"
Compress-Archive -Path "$pkg/*" -DestinationPath $zip -Force
Write-Host $zip
Write-Host $scratch
