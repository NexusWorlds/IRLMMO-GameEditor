#Requires -Version 5.1
$ErrorActionPreference='Stop'
$editor=(Resolve-Path "$PSScriptRoot/../..").Path
$pkg=Join-Path $env:TEMP ('AdventureSweep-'+[guid]::NewGuid().ToString('N'))
$api='server/IRLMMO.Api/Endpoints/AdventureEnemies.cs'
$test='server/IRLMMO.Tests/AdventureEnemySweepTests.cs'
$before='A0DF42F74395A38B281DF9214FF98F5BA46DAC1A85F08A1FA6F2135D10CCC800'
$utf8=New-Object Text.UTF8Encoding($false)
$sha=[Security.Cryptography.SHA256]::Create()
function Get-SourceStamp([string]$file){
    $body=[IO.File]::ReadAllText($file).Replace([string][char]13,'').TrimEnd()
    return [BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($body))).Replace('-','')
}
foreach($name in @($api,$test)){
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent "$pkg/Files/$name"))
}
Copy-Item -LiteralPath "$PSScriptRoot/../AdventureEnemies.cs" -Destination "$pkg/Files/$api"
Copy-Item -LiteralPath "$PSScriptRoot/AdventureEnemySweepTests.cs" -Destination "$pkg/Files/$test"
$manifest=@(
    [pscustomobject]@{path=$api;before=@($before);after=(Get-SourceStamp "$pkg/Files/$api")}
    [pscustomobject]@{path=$test;before=@('new');after=(Get-SourceStamp "$pkg/Files/$test")}
)
if($manifest[0].after -eq $before){throw 'Unpatched zone code.'}
[IO.File]::WriteAllText("$pkg/Manifest.json",($manifest|ConvertTo-Json -Depth 4),$utf8)
$install=[IO.File]::ReadAllText("$editor/FrostlightServer/Install-Frostlight.ps1").Replace('Frostlight 737','Adventure sweep 738.1').Replace('FrostlightBackup-','AdventureBackup-').Replace('Verify-Frostlight.ps1','Verify-AdventureSweep.ps1')
$install=$install.Replace('^server/IRLMMO\.(Core|Infrastructure|Api|Tests)/([A-Za-z0-9]+/)*[A-Za-z0-9.]+\.cs$','^server/IRLMMO\.(Api/Endpoints/AdventureEnemies|Tests/AdventureEnemySweepTests)\.cs$')
[IO.File]::WriteAllText("$pkg/Install-AdventureSweep.ps1",$install,$utf8)
Copy-Item -LiteralPath "$PSScriptRoot/Verify-AdventureSweep.ps1","$PSScriptRoot/README.md" -Destination $pkg
$path=Join-Path $editor 'Docs/IRLMMO-Adventure-Sweep-738.1.zip'
Compress-Archive -Path "$pkg/*" -DestinationPath $path -Force
Write-Host "Built $path"
