#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',
    [switch]$CheckOnly
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
Write-Host 'IRLMMO World Publishing R2 | requires Dungeon Releases R3 and Portal Sessions R2'
function Get-SourceDigest([string]$path) {
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){return ''}
    $text=[IO.File]::ReadAllText($path).Replace([string][char]13,'').TrimEnd()
    $digest=[Security.Cryptography.SHA256]::Create()
    try {
        $bytes=[Text.Encoding]::UTF8.GetBytes($text)
        return [BitConverter]::ToString($digest.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()
    } finally {$digest.Dispose()}
}
$prereq=Join-Path $root 'server/IRLMMO.Core/Security/StaffPortalPermissions.cs'
if(!(Test-Path -LiteralPath $prereq) -or ![IO.File]::ReadAllText($prereq).Contains('bool CanTestDungeons')){
    throw 'Install Dungeon Releases R3 first. No source files changed.'
}
$conflicts=@()
$plan=@()
$items=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'manifest.json'))|ConvertFrom-Json
foreach($item in $items){
    $file=$item.file
    if($file -cnotmatch '^server/IRLMMO\.(Api|Admin|Core|Infrastructure|Tests)/[a-zA-Z0-9_./-]+$' -or $file.Contains('..')){throw "Invalid path $file"}
    $target=Join-Path $root $file
    $payload=Join-Path $PSScriptRoot $file
    if(!$item.after -or (Get-SourceDigest $payload) -cne $item.after){throw "Missing or damaged payload $file"}
    $current=Get-SourceDigest $target
    if($item.alternate -and $item.alternate -ceq $current){$item.before=$current}
    if($current -ceq $item.after){continue}
    if($current -cne $item.before){$conflicts+=$file;continue}
    $plan+=[pscustomobject]@{File=$file;Source=$payload;Target=$target;Before=$current;After=$item.after}
}
if($conflicts.Count){throw "Unexpected source in $($conflicts -join ', '). No files changed. Keep your source and report the listed paths."}
Write-Host "Preflight passed. $($plan.Count) source files to update."
if($CheckOnly){return}
Push-Location $root
try {
    $sdk=(& dotnet --version | Select-Object -Last 1)
    if($LASTEXITCODE -ne 0 -or [int]($sdk.Split('.')[0]) -lt 10){throw 'The server needs .NET SDK 10 or later. No source files changed.'}
    $backup=Join-Path $PSScriptRoot ('Backup-'+[Guid]::NewGuid().ToString('N'))
    foreach($change in $plan){
        $dest=Join-Path $backup $change.File
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
        if($change.Before){[IO.File]::Copy($change.Target,$dest)}
        else{[IO.File]::WriteAllText($dest+'.new','')}
    }
    if($plan.Count){Write-Host "Source backup $backup"}
    $written=@()
    try {
        foreach($change in $plan){
            if((Get-SourceDigest $change.Target) -cne $change.Before){throw "Changed after preflight $($change.File)"}
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($change.Target))
            $written+=$change
            [IO.File]::Copy($change.Source,$change.Target,$true)
            if((Get-SourceDigest $change.Target) -cne $change.After){throw "Copy failed $($change.File)"}
        }
        & dotnet build 'server/IRLMMO.Api/IRLMMO.Api.csproj' -c Release
        if($LASTEXITCODE -ne 0){throw 'GameServer API build failed.'}
        & dotnet build 'server\IRLMMO.Admin\IRLMMO.Admin.csproj' -c Release
        if($LASTEXITCODE -ne 0){throw 'Staff portal build failed.'}
        & dotnet test 'server\IRLMMO.Tests\IRLMMO.Tests.csproj' -c Release
        if($LASTEXITCODE -ne 0){throw 'Server regression tests failed.'}
    } catch {
        $failure=$_.Exception.Message
        $failed=@()
        foreach($change in $written){
            try {
                if($change.Before){[IO.File]::Copy((Join-Path $backup $change.File),$change.Target,$true)}
                elseif(Test-Path -LiteralPath $change.Target){Remove-Item -LiteralPath $change.Target -Force}
            } catch {$failed+=$change.File}
        }
        if($failed.Count){throw "$failure Rollback incomplete for $($failed -join ', '). Restore from $backup. Do not deploy."}
        throw "$failure Changes from this run rolled back. Do not deploy."
    }
} finally {Pop-Location}
Write-Host 'API, portal and server tests passed. Deploy the API. Only deploy Admin if upgrading from before World Publishing.'
