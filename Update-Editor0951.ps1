#Requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
$app=Join-Path $PSScriptRoot 'App'
$build=Join-Path $PSScriptRoot 'Source\bin\Release\net9.0-windows'
$prefix='IRLMMO.GameEditor'
$names=@('exe','dll','pdb','runtimeconfig.json','deps.json') | ForEach-Object {"$prefix.$_"}
$names += 'Projects.editor.json','Build-ContentFeed.ps1'
if((Get-FileHash "$app/Build-ContentFeed.ps1").Hash -notin @('EC0C0304F8851333FF54C65D389D51C74A5A9C58F6E8834363BAF077DA31854B',(Get-FileHash "$build/Build-ContentFeed.ps1").Hash)){throw 'Local pack builder has changed. Review before updating.'}
$current=(Get-FileHash -LiteralPath "$app\Projects.editor.json").Hash
if ($current -notin @('BF9029B0128ED84FF930F9FFD8B19336DCCCF46850FC3311C0FEBB5445434AC8','0C344536F7819B778BD2579DB0359DBA83C87B43533412DECB4C4535B1948069','9E785CD320885C0AE3E8A859340E54F6BD5322DDA039E3786C3C6B2F2DB6642D','92502019D1BA0BADC0C75E22175E8AFD334282397E167A0767CA1EC5B2A4EA10',(Get-FileHash -LiteralPath "$build\Projects.editor.json").Hash)) {throw 'Projects layout has local changes. Review before updating.'}



if ((Get-Item -LiteralPath "$build\$prefix.dll").VersionInfo.FileVersion -ne '0.95.1.0') {throw 'Expected Editor 0.95.1 in the local Release build.'}
if ([version](Get-Item -LiteralPath "$app\$prefix.dll").VersionInfo.FileVersion -gt [version]'0.95.1.0') {throw 'This editor already has a newer update.'}
foreach ($name in $names) {
    if (!(Test-Path -LiteralPath "$build\$name" -PathType Leaf)) {throw "Missing $name"}
    if (!$CheckOnly) {
        try { [IO.File]::Open("$app\$name",'Open','ReadWrite','None').Dispose() }
        catch { throw "Save your work and close the Game Editor first. $name is in use or unavailable." }
    }
}
if ($CheckOnly) {Write-Host 'Game Editor 0.95.1 is ready to install.';return}
$different=$names | Where-Object {(Get-FileHash -LiteralPath "$build\$_").Hash -ne (Get-FileHash -LiteralPath "$app\$_").Hash}
if(!$different){Write-Host "Editor 0.95.1 is already installed.";return}
$backup=Join-Path $PSScriptRoot ("Backups\Editor0951-"+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($backup)
foreach ($name in $names) {[IO.File]::Copy("$app\$name","$backup\$name")}

$installed=@()
try {
    foreach ($name in $names) {
        $installed+=$name
        [IO.File]::Copy("$build\$name","$app\$name",$true)
        if ((Get-FileHash -LiteralPath "$build\$name").Hash -ne (Get-FileHash -LiteralPath "$app\$name").Hash) {throw "Failed to verify $name"}
    }
} catch {
    foreach ($name in $installed) {[IO.File]::Copy("$backup\$name","$app\$name",$true)}
    throw
}
Write-Host "Editor updated to 0.95.1. Backup at $backup"


