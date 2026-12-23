#Requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
$app=Join-Path $PSScriptRoot 'App'
$build=Join-Path $PSScriptRoot 'Source\bin\Release\net9.0-windows'
$prefix='IRLMMO.GameEditor'
$names=@('exe','dll','pdb','runtimeconfig.json','deps.json') | ForEach-Object {"$prefix.$_"}
if ((Get-Item -LiteralPath "$build\$prefix.dll").VersionInfo.FileVersion -ne '0.56.0.0') {throw 'Expected Editor 0.56.0 in the local Release build.'}
if ([version](Get-Item -LiteralPath "$app\$prefix.dll").VersionInfo.FileVersion -gt [version]'0.56.0.0') {throw 'This editor already has a newer update.'}
foreach ($name in $names) {
    if (!(Test-Path -LiteralPath "$build\$name" -PathType Leaf)) {throw "Missing $name"}
    if (!$CheckOnly) {
        try { [IO.File]::Open("$app\$name",'Open','ReadWrite','None').Dispose() }
        catch { throw "Save your work and close the Game Editor first. $name is in use or unavailable." }
    }
}
$draft=Join-Path $app 'drafts\Server sync 2026-12-16 093540.draft.json'
$update=$false
if (Test-Path -LiteralPath $draft) {
    $before=(Get-FileHash -LiteralPath $draft).Hash
    $raw=[IO.File]::ReadAllText($draft)
    # Only the original Test Dungeon chest. Retain the quest, discovery settings and every other byte of the draft.
    $pattern='("id"\s*:\s*"9dcd5efe78354fa48304539c4926df59"(?:(?!"id"\s*:)[\s\S]){0,2200}?"kind"\s*:\s*9\s*,(?:(?!"id"\s*:)[\s\S]){0,3500}?"quest"\s*:\s*"kill_bob"(?:(?!"id"\s*:)[\s\S]){0,300}?"hideUntilReady"\s*:\s*)true'
    if ([regex]::Matches($raw,$pattern).Count -eq 1) {
        $next=[regex]::Replace($raw,$pattern,'$1false')
        $update=$true
    }
}
Write-Host "Editor 0.56.0 is ready. Change the original Kill Bob chest to visible while locked = $update"
if ($CheckOnly) {return}
$backup=Join-Path $PSScriptRoot ("Backups\Editor056-"+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($backup)
foreach ($name in $names) {[IO.File]::Copy("$app\$name","$backup\$name")}
if($update){[IO.File]::Copy($draft,"$backup\TestDungeon.draft.json")}
$installed=@()
try {
    foreach ($name in $names) {
        $installed+=$name
        [IO.File]::Copy("$build\$name","$app\$name",$true)
        if ((Get-FileHash -LiteralPath "$build\$name").Hash -ne (Get-FileHash -LiteralPath "$app\$name").Hash) {throw "Failed to verify $name"}
    }
    if ($update) {
        $stage="$draft."+[guid]::NewGuid().ToString('N')+'.tmp'
        $hasBom=([IO.File]::ReadAllBytes($draft)[0] -eq 239)
        [IO.File]::WriteAllText($stage,$next,[Text.UTF8Encoding]::new($hasBom))
        if ((Get-FileHash -LiteralPath $draft).Hash -ne $before) {throw 'Draft changed during installation. Close the editor and try again.'}
        [IO.File]::Replace($stage,$draft,"$backup\Previous.draft.json")
    }
} catch {
    foreach ($name in $installed) {[IO.File]::Copy("$backup\$name","$app\$name",$true)}
    throw
}
Write-Host "Editor updated. Backup at $backup"
Write-Host 'Open Test Dungeon and use Send to Test. The receipt should show a new revision.'
