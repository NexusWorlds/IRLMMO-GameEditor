#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',
    [switch]$CheckOnly,
    [switch]$SourceOnly
)
$ErrorActionPreference='Stop'
Write-Host 'Editor Pass 1 server installer R2 (97f33ea)'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
$utf8=New-Object Text.UTF8Encoding($false)
function Get-SourceDigest([string]$source) {
    $hash=[Security.Cryptography.SHA256]::Create()
    try {
        $bytes=$utf8.GetBytes($source.Replace([string][char]13,'').TrimEnd())
        return [BitConverter]::ToString($hash.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()
    } finally { $hash.Dispose() }
}
$files=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
$plan=@()
foreach($item in $files) {
    $file=$item.file
    if($file -notmatch '^server/IRLMMO\.(Api|Core|Infrastructure|Tests)/[a-zA-Z0-9./_-]+$' -or $file.Contains('..')){throw "Bad relative path $file"}
    $target=Join-Path $root $file
    $payload=Join-Path $PSScriptRoot $file
    $exists=Test-Path -LiteralPath $target -PathType Leaf
    $text=[IO.File]::ReadAllText($payload)
    if((Get-SourceDigest $text) -cne $item.after){throw "Damaged installer file $file"}
    $old=if($exists){[IO.File]::ReadAllText($target)}else{''}
    if($exists -and (Get-SourceDigest $old) -ceq $item.after){continue}
    if($file.EndsWith('.csproj')){
        $resource=($text -split '\r?\n' | Where-Object { $_.Contains('Progression/Achievements.json') }).Trim()
        if($old.Contains($resource)){continue}
        if(!$old.Contains('Party/Mercenaries.json') -or !$old.Contains('Gameplay/NpcDiscoveries.json') -or
           $old.Contains('Achievements.json') -or ([regex]::Matches($old,'</Project>')).Count -ne 1){
            throw "Unexpected Core project. No changes made."
        }
        $text=$old.Replace('</Project>',("  <ItemGroup>"+[Environment]::NewLine+"    "+$resource+[Environment]::NewLine+"  </ItemGroup>"+[Environment]::NewLine+"</Project>"))
        [void]([xml]$text)
    } elseif(($exists -and (Get-SourceDigest $old) -cne $item.before) -or (!$exists -and $item.before)){
        throw "Unexpected source $file. No files changed. Keep the current source and report this filename."
    }
    $plan+=@([pscustomobject]@{relative=$file;path=$target;exists=$exists;content=$text})
}
$privacy=Join-Path $root 'server\IRLMMO.Api\Endpoints\DungeonPresentation.cs'
if(!(Test-Path -LiteralPath $privacy) -or ![IO.File]::ReadAllText($privacy).Contains('private static JsonObject Fields')){
    throw 'The dungeon privacy patch must be present. No files changed.'
}
Write-Host "Pass 1 preflight passed. $($plan.Count) files to update."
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
        $written+=$entry
        [IO.File]::WriteAllText($entry.path,$entry.content,$utf8)
    }
    if($written.Count){Write-Host "Source backup $backup"}
    if($SourceOnly){Write-Host 'Source staged only. Build and tests not run.';return}
    Push-Location $root
    try {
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
    throw "Pass 1 stopped. Changes from this run rolled back. Do not deploy. $($_.Exception.Message)"
}
Write-Host 'Pass 1 API build and tests passed. No services were restarted. Deploy separately.'
