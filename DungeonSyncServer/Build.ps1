# Build an incremental update against the verified 737 source. No editor credentials are packaged.
param([Parameter(Mandatory=$true)][string]$Source737)
$ErrorActionPreference="Stop"
$Source737=(Resolve-Path $Source737).Path
$base=Join-Path $PSScriptRoot '../Docs/Frostlight/IRLMMO-Frostlight-Server-737.zip'
$path=Join-Path $PSScriptRoot '../Docs/IRLMMO-Dungeon-Sync-738.zip'
$temp=Join-Path ([IO.Path]::GetTempPath()) ('DungeonSync-'+[guid]::NewGuid().ToString('N'))
$pkg=Join-Path $temp "package"
Expand-Archive $base "$temp/base"
$api='server/IRLMMO.Api/Endpoints'
$admin='server/IRLMMO.Admin/Pages'
[void][IO.Directory]::CreateDirectory("$pkg/Files/$api")
[void][IO.Directory]::CreateDirectory("$pkg/Files/$admin")
$utf8=New-Object Text.UTF8Encoding($false)
$sha=[Security.Cryptography.SHA256]::Create()
function Write-Source([string]$file,[string]$source){[IO.File]::WriteAllText($file,$source,$utf8)}
function Get-Stamp([string]$file){
    if(!(Test-Path -LiteralPath $file)){return 'new'}
    $body=[IO.File]::ReadAllText($file).Replace([string][char]13,'').TrimEnd()
    return [BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($body))).Replace('-','')
}
$old=[IO.File]::ReadAllText("$temp/base/Files/$api/DungeonReleases.cs")
$new=$old.Replace('internal static class DungeonReleases','internal static partial class DungeonReleases').Replace('admin.MapPost("/key",Issue);',('admin.MapPost("/key",Issue);'+[Environment]::NewLine+'        endpoints.MapGet("/api/editor/dungeons",Download).AllowAnonymous();'))
if(!$new.Contains('partial class DungeonReleases') -or !$new.Contains('dungeons",Download)')){throw "Unexpected 737 source"}
Write-Source "$pkg/Files/$api/DungeonReleases.cs" $new
Copy-Item "$PSScriptRoot/DungeonDownloads.cs" "$pkg/Files/$api"
Copy-Item "$PSScriptRoot/DungeonDownload.cshtml*" "$pkg/Files/$admin"
Copy-Item "$PSScriptRoot/AdventureEnemies.cs" "$pkg/Files/$api"
$changes=Get-Content "$PSScriptRoot/AdventureChanges.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$affected=@("$api/DungeonReleases.cs","$api/DungeonDownloads.cs","$admin/DungeonDownload.cshtml","$admin/DungeonDownload.cshtml.cs","$api/AdventureEnemies.cs")
foreach($row in $changes.psobject.Properties){
    $key="server/IRLMMO."+$row.Name+".cs"
    $before="$temp/base/Files/$key"
    if(!(Test-Path -LiteralPath $before)){
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $before))
        Copy-Item -LiteralPath "$Source737/$key" -Destination $before
    }
    $body=[IO.File]::ReadAllText($before).Replace([string][char]13,'')
    foreach($change in $row.Value){
        if($body.IndexOf($change[0],[StringComparison]::Ordinal) -lt 0 -or $body.IndexOf($change[0],[StringComparison]::Ordinal) -ne $body.LastIndexOf($change[0],[StringComparison]::Ordinal)){throw "Unexpected $key near $($change[0])"}
        $body=$body.Replace($change[0],$change[1])
    }
    $out="$pkg/Files/$key"
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $out))
    Write-Source $out $body
    $affected+=$key
}
$rows=foreach($name in $affected){
    [pscustomobject]@{path=$name;before=@((Get-Stamp "$temp/base/Files/$name"));after=(Get-Stamp "$pkg/Files/$name")}
}
Write-Source "$pkg/Manifest.json" ($rows|ConvertTo-Json)
$installer=[IO.File]::ReadAllText("$temp/base/Install-Frostlight.ps1").Replace('Frostlight 737','Dungeon Sync 738').Replace('FrostlightBackup-','DungeonSyncBackup-').Replace('Verify-Frostlight','Verify-DungeonSync')
$installer=$installer.Replace('^server/IRLMMO\.(Core|Infrastructure|Api|Tests)/([A-Za-z0-9]+/)*[A-Za-z0-9.]+\.cs$','^server/IRLMMO\.(Api/Endpoints/(Dungeon(Releases|Downloads)|Adventure(Seats|Travel|Enemies)|TestDungeon(Run|Endpoints|CombatBridge))\.cs|Infrastructure/Gameplay/CombatSessionService\.(SessionJoin|TestDungeonRewards|VictoryRewards)\.cs|Core/Dungeons/TestDungeonCombat\.cs|Admin/Pages/DungeonDownload\.cshtml(\.cs)?)$')
Write-Source "$pkg/Install-DungeonSync.ps1" $installer
Copy-Item "$PSScriptRoot/Verify-DungeonSync.ps1","$PSScriptRoot/README.md" $pkg
Compress-Archive -Path "$pkg/*" -DestinationPath $path -Force
Write-Host "Built $path"
