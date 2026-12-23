#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',
    [switch]$CheckOnly,
    [switch]$SourceOnly
)
$ErrorActionPreference='Stop'
Write-Host 'Dungeon Releases R3 server installer (requires Dungeon Gathering)'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
$utf8=New-Object Text.UTF8Encoding($false)
function Get-SourceDigest([string]$source) {
    $hash=[Security.Cryptography.SHA256]::Create()
    try {
        $bytes=$utf8.GetBytes($source.Replace([string][char]13,'').TrimEnd())
        return [BitConverter]::ToString($hash.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()
    } finally { $hash.Dispose() }
}
function Get-PayloadDigest([string]$path) {
    if($path.EndsWith('.zip')){return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
    return Get-SourceDigest ([IO.File]::ReadAllText($path))
}
$files=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
function Test-SingleMatch([string]$source,[string]$needle) {
    if(!$needle){return $false}
    $start=$source.IndexOf($needle,[StringComparison]::Ordinal)
    return $start -ge 0 -and $start -eq $source.LastIndexOf($needle,[StringComparison]::Ordinal)
}
$strictUtf8=[Text.UTF8Encoding]::new($false,$true)
$conflicts=@()
$plan=@()
foreach($item in $files) {
    $file=$item.file
    if($file -notmatch '^server/IRLMMO\.(Api|Admin|Core|Infrastructure|Tests)/[a-zA-Z0-9./_-]+$' -or $file.Contains('..')){throw "Bad relative path $file"}
    $target=Join-Path $root $file
    $payload=Join-Path $PSScriptRoot $file
    $exists=Test-Path -LiteralPath $target -PathType Leaf
    if($item.edit){
        $editPath=$payload+'.edit.json'
        if((Get-PayloadDigest $editPath) -cne $item.after){throw "Damaged installer edit $file"}
        if(!$exists){$conflicts+=$file;continue}
        $edit=[IO.File]::ReadAllText($editPath) | ConvertFrom-Json
        # Preserve the original BOM, whitespace and all text outside the matched block.
        $hash=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
        $source=$strictUtf8.GetString([IO.File]::ReadAllBytes($target))
        $lf=[string][char]10
        $crlf=[string][char]13+$lf
        $newline=if($source.Contains($crlf)){$crlf}else{$lf}
        $find=$edit.find.Replace($lf,$newline)
        $replacement=$edit.replace.Replace($lf,$newline)
        if(!(Test-SingleMatch $source $edit.context)){$conflicts+=$file;continue}
        if($source.Contains($edit.marker)){
            if(!(Test-SingleMatch $source $replacement) -or !(Test-SingleMatch $source $edit.marker) -or
                $source.IndexOf($replacement,[StringComparison]::Ordinal) -lt $source.IndexOf($edit.context,[StringComparison]::Ordinal)){
                $conflicts+=$file
            }
            continue
        }
        if(!(Test-SingleMatch $source $find) -or $source.Contains('CanTestDungeons') -or
            $source.IndexOf($find,[StringComparison]::Ordinal) -lt $source.IndexOf($edit.context,[StringComparison]::Ordinal)){
            $conflicts+=$file
            continue
        }
        $plan+=[pscustomobject]@{relative=$file;path=$target;exists=$true;text=$source.Replace($find,$replacement);hash=$hash}
        continue
    }
    if((Get-PayloadDigest $payload) -cne $item.after){throw "Damaged installer file $file"}
    $old=if($exists){Get-PayloadDigest $target}else{''}
    if($exists -and $old -ceq $item.after){continue}
    if(($exists -and @($item.before) -cnotcontains $old) -or (!$exists -and $item.before.Count -and !$item.optional)){
        $conflicts+=$file
        continue
    }
    $plan+=@([pscustomobject]@{relative=$file;path=$target;exists=$exists;content=$payload})
}
if($conflicts.Count){
    throw "Unexpected source in $($conflicts -join ', '). No files changed. Keep the current source and report all listed files."
}
$privacy=Join-Path $root 'server\IRLMMO.Api\Endpoints\DungeonPresentation.cs'
if(!(Test-Path -LiteralPath $privacy) -or ![IO.File]::ReadAllText($privacy).Contains('private static JsonObject Fields')){
    throw 'The dungeon privacy patch must be present. No files changed.'
}
Write-Host "Dungeon Releases preflight passed. $($plan.Count) files to update."
if($CheckOnly){return}
if(!$SourceOnly){
    Push-Location $root
    try {
        $sdk=(& dotnet --version | Select-Object -Last 1)
        if($LASTEXITCODE -ne 0 -or [int]($sdk.Split('.')[0]) -lt 10){throw 'The server needs the .NET 10 SDK. No changes made.'}
    } finally {Pop-Location}
}
$backup=Join-Path $PSScriptRoot ('Backup-'+[Guid]::NewGuid().ToString('N'))
foreach($entry in $plan){
    $copy=Join-Path $backup $entry.relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($copy))
    if($entry.exists){[IO.File]::Copy($entry.path,$copy)}else{[IO.File]::WriteAllText($copy+'.new','')}
}
$written=@()
try {
    foreach($entry in $plan){
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($entry.path))
        if($entry.hash -and (Get-FileHash -LiteralPath $entry.path -Algorithm SHA256).Hash -cne $entry.hash){
            throw "File changed after preflight $($entry.relative)"
        }
        $written+=$entry
        if($null -ne $entry.text){
            [IO.File]::WriteAllText($entry.path,$entry.text,$strictUtf8)
            if(!$strictUtf8.GetString([IO.File]::ReadAllBytes($entry.path)).Equals($entry.text,[StringComparison]::Ordinal)){
                throw "Edit failed for $($entry.relative)"
            }
            continue
        }
        [IO.File]::Copy($entry.content,$entry.path,$true)
        if((Get-PayloadDigest $entry.path) -cne (Get-PayloadDigest $entry.content)){throw "Copy failed for $($entry.relative)"}
    }
    if($written.Count){Write-Host "Source backup $backup"}
    if($SourceOnly){Write-Host 'Source staged only. Build and tests not run.';return}
    Push-Location $root
    try {
        & dotnet build 'server\IRLMMO.Admin\IRLMMO.Admin.csproj' -c Release
        if($LASTEXITCODE -ne 0){throw 'Staff portal build failed.'}
        & dotnet build 'server\IRLMMO.Api\IRLMMO.Api.csproj' -c Release
        if($LASTEXITCODE -ne 0){throw 'API build failed.'}
        & dotnet test 'server\IRLMMO.Tests\IRLMMO.Tests.csproj' -c Release
        if($LASTEXITCODE -ne 0){throw 'Server tests failed.'}
    } finally {Pop-Location}
} catch {
    foreach($entry in $written){
        if($entry.exists){[IO.File]::Copy((Join-Path $backup $entry.relative),$entry.path,$true)}
        elseif(Test-Path -LiteralPath $entry.path){Remove-Item -LiteralPath $entry.path -Force}
    }
    throw "Dungeon Releases stopped. Changes from this run rolled back. Do not deploy. $($_.Exception.Message)"
}
Write-Host 'Dungeon Releases API and staff portal builds and server tests passed. Deploy both services separately.'
