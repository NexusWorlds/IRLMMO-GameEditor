#Requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ServerRoot)
$ErrorActionPreference='Stop'
$homeDir=(Resolve-Path "$PSScriptRoot/..").Path
$docs=(Resolve-Path "$homeDir/../Docs").Path
$scratch=Join-Path $env:TEMP ('Kragthorn-'+[guid]::NewGuid().ToString('N'))
$pkg=Join-Path $scratch 'package'
Expand-Archive -LiteralPath "$docs/Frostlight/IRLMMO-Frostlight-Server-737.zip" -DestinationPath "$scratch/737"
$utf8=New-Object Text.UTF8Encoding($false)
$sha=[Security.Cryptography.SHA256]::Create()
$manifest=New-Object System.Collections.ArrayList
function Get-SourceStamp([string]$body){
    [BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($body.TrimEnd()))).Replace('-','')
}
function Read-SourceText([string]$file){
    [IO.File]::ReadAllText($file).Replace([string][char]13,'')
}
function Add-KragthornFile([string]$key,[string]$oldBody,[string]$body){
    $path="$pkg/Files/$key"
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $path))
    [IO.File]::WriteAllText($path,$body.TrimEnd()+[char]10,$utf8)
    $before=if($oldBody){Get-SourceStamp $oldBody}else{'new'}
    [void]$manifest.Add([pscustomobject]@{path=$key;before=@($before);after=(Get-SourceStamp $body)})
}
foreach($file in (Get-Content "$PSScriptRoot/Edits.json" -Raw -Encoding UTF8 | ConvertFrom-Json).psobject.Properties){
    $original=Read-SourceText (Join-Path $ServerRoot $file.Name)
    $next=$original
    foreach($edit in $file.Value){
        $needle=$edit[0]
        if($next.IndexOf($needle,[StringComparison]::Ordinal) -lt 0 -or
            $next.IndexOf($needle,[StringComparison]::Ordinal) -ne $next.LastIndexOf($needle,[StringComparison]::Ordinal)){
            throw "Unexpected source $($file.Name) at $needle"
        }
        $next=$next.Replace($needle,$edit[1])
    }
    Add-KragthornFile $file.Name $original $next
}
$profile='server/IRLMMO.Core/Gameplay/WorldBossCombatProfiles.cs'
$old=Read-SourceText "$scratch/737/Files/$profile"
$next=$old.Replace('20000, 15500, 1m','24000, 20000, 1m')
if($next -ceq $old){throw 'Unexpected 737 Kragthorn health.'}
Add-KragthornFile $profile $old $next
$combat='server/IRLMMO.Infrastructure/Gameplay/CombatSessionService.Frostlight.cs'
Add-KragthornFile $combat (Read-SourceText "$scratch/737/Files/$combat") (Read-SourceText "$homeDir/Source/$combat")
Add-KragthornFile 'server/IRLMMO.Tests/KragthornTests.cs' '' (Read-SourceText "$PSScriptRoot/KragthornTests.cs")
[IO.File]::WriteAllText("$pkg/Manifest.json",($manifest|ConvertTo-Json -Depth 4),$utf8)
$installer=(Read-SourceText "$homeDir/Install-Frostlight.ps1").Replace('Frostlight 737','Kragthorn 739').Replace('FrostlightBackup-','KragthornBackup-').Replace('Verify-Frostlight.ps1','Verify-Kragthorn.ps1')
[IO.File]::WriteAllText("$pkg/Install-Kragthorn.ps1",$installer,$utf8)
Copy-Item -LiteralPath "$PSScriptRoot/Update-Kragthorn.ps1","$PSScriptRoot/Verify-Kragthorn.ps1","$PSScriptRoot/README.md" -Destination $pkg
$zip="$docs/IRLMMO-Kragthorn-739.zip"
Compress-Archive -Path "$pkg/*" -DestinationPath $zip -Force
Write-Host $zip
