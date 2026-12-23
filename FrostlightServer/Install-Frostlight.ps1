#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',[switch]$Apply)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
$utf8=New-Object Text.UTF8Encoding($false)
$sha=[Security.Cryptography.SHA256]::Create()
function Read-Stamp([string]$File) {
    if(!(Test-Path -LiteralPath $File -PathType Leaf)){return 'new'}
    $body=[IO.File]::ReadAllText($File).Replace("`r","").TrimEnd()
    return [BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($body))).Replace('-','')
}
$manifest=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Manifest.json') -Encoding UTF8 -Raw|ConvertFrom-Json
$plan=@()
$conflicts=@()
foreach($entry in $manifest){
    $key=$entry.path
    if($key -notmatch '^server/IRLMMO\.(Core|Infrastructure|Api|Tests)/([A-Za-z0-9]+/)*[A-Za-z0-9.]+\.cs$'){throw "Invalid path $key"}
    $file=Join-Path $root $key
    $src=Join-Path $PSScriptRoot "Files/$key"
    if((Read-Stamp $src) -ne $entry.after){throw "Damaged package file $key"}
    $actual=Read-Stamp $file
    if($actual -eq $entry.after){continue}
    if($actual -notin $entry.before){$conflicts+="$key ($actual)";continue}
    if(!(Test-Path -LiteralPath (Split-Path -Parent $file) -PathType Container)){throw "Missing server folder for $key"}
    $plan+=[pscustomobject]@{File=$file;Source=$src;Key=$key;Before=$actual;After=$entry.after}
}
if($conflicts.Count){throw ("Source differs. No files changed. Review these local changes before merging.`n"+($conflicts -join "`n"))}
if(!$plan.Count){Write-Host 'Frostlight 737 source is already present. No files changed.';return}
Write-Host "Preflight passed. $($plan.Count) files to install."
if(!$Apply){Write-Host 'Preview only. Run again with -Apply to install the source.';return}
$backup=Join-Path (Split-Path -Parent $root) ('FrostlightBackup-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($backup)
$plan|Select-Object Key,Before,After|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $backup 'Changes.json') -Encoding UTF8
foreach($row in $plan){
    if($row.Before -eq 'new'){continue}
    $b=Join-Path $backup $row.Key
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $b))
    [IO.File]::Copy($row.File,$b,$false)
    if((Read-Stamp $b) -ne $row.Before){throw "Backup check failed for $($row.Key)"}
}
$written=@()
try{
    foreach($row in $plan){
        if((Read-Stamp $row.File) -ne $row.Before){throw "File changed during installation $($row.Key)"}
        [IO.File]::Copy($row.Source,$row.File,($row.Before -ne 'new'))
        $written+=$row
        if((Read-Stamp $row.File) -ne $row.After){throw "Copy failed $($row.Key)"}
    }
}catch{
    foreach($row in $written){
        if($row.Before -eq 'new'){
            if((Read-Stamp $row.File) -eq $row.After){Remove-Item -LiteralPath $row.File}
        }else{[IO.File]::Copy((Join-Path $backup $row.Key),$row.File,$true)}
    }
    throw
}
Write-Host "Installed Frostlight 737 source. Backup in $backup"
Write-Host 'Run Verify-Frostlight.ps1 before deployment. The installer did not change a database or restart services.'
