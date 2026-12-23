#Requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
$app=Join-Path $PSScriptRoot 'App'
$build=Join-Path $PSScriptRoot 'Source\bin\Release\net9.0-windows'
$prefix='IRLMMO.GameEditor'
$names=@('exe','dll','pdb','runtimeconfig.json','deps.json') | ForEach-Object {"$prefix.$_"}
$names+='Windows.editor.json'
$layout=Join-Path $app 'Windows.editor.json'
$installedLayout=(Get-FileHash -LiteralPath $layout).Hash
$nextLayout=(Get-FileHash -LiteralPath (Join-Path $build 'Windows.editor.json')).Hash
if($installedLayout -ne $nextLayout -and $installedLayout -ne '2698AC4008B3DE0AF3A7EE547AD33FE8145C7D374594777A5FDFC6D57B9ECBA3'){
    throw 'The local Windows editor layout has changed. Merge the Appearance studio scene before updating.'
}
if ((Get-Item -LiteralPath "$build\$prefix.dll").VersionInfo.FileVersion -ne '0.66.0.0') {throw 'Expected Editor 0.66.0 in the local Release build.'}
if ([version](Get-Item -LiteralPath "$app\$prefix.dll").VersionInfo.FileVersion -gt [version]'0.66.0.0') {throw 'This editor already has a newer update.'}
foreach ($name in $names) {
    if (!(Test-Path -LiteralPath "$build\$name" -PathType Leaf)) {throw "Missing $name"}
    if (!$CheckOnly) {
        try { [IO.File]::Open("$app\$name",'Open','ReadWrite','None').Dispose() }
        catch { throw "Save your work and close the Game Editor first. $name is in use or unavailable." }
    }
}
if ($CheckOnly) {Write-Host 'Game Editor 0.66.0 is ready to install.';return}
$different=$names | Where-Object {(Get-FileHash -LiteralPath "$build\$_").Hash -ne (Get-FileHash -LiteralPath "$app\$_").Hash}
if(!$different){Write-Host "Editor 0.66.0 is already installed.";return}
$backup=Join-Path $PSScriptRoot ("Backups\Editor0660-"+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($backup)
foreach ($name in $names) {[IO.File]::Copy("$app\$name","$backup\$name")}

$installed=@()
try {
    foreach ($name in $names) {
        if ($name -eq 'Windows.editor.json' -and (Get-FileHash -LiteralPath $layout).Hash -ne $installedLayout) {throw 'The Windows layout was edited during installation.'}
        $installed+=$name
        [IO.File]::Copy("$build\$name","$app\$name",$true)
        if ((Get-FileHash -LiteralPath "$build\$name").Hash -ne (Get-FileHash -LiteralPath "$app\$name").Hash) {throw "Failed to verify $name"}
    }
} catch {
    foreach ($name in $installed) {[IO.File]::Copy("$backup\$name","$app\$name",$true)}
    throw
}
Write-Host "Editor updated to 0.66.0. Backup at $backup"

