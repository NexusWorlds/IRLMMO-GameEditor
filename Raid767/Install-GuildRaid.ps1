#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',[switch]$Apply,[switch]$RebuildApi)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
function Get-SourceDigest([string]$source) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try{
        $data=[Text.Encoding]::UTF8.GetBytes($source.Replace([string][char]13,'').TrimStart([char]65279).TrimEnd())
        return [BitConverter]::ToString($sha.ComputeHash($data)).Replace('-','')
    }finally{$sha.Dispose()}
}
$raid='server/IRLMMO.Infrastructure/Gameplay/CombatSessionService.GuildRaid.cs'
if(!(Test-Path -LiteralPath (Join-Path $root $raid) -PathType Leaf)){throw 'Install Guild Raid 766 R3 first.'}
$guardian=[IO.File]::ReadAllText((Join-Path $root $raid))
if(!$guardian.Contains('public static bool Enter(') -or !$guardian.Contains('enemy_frostlight_bloom')){throw 'Expected Guild Raid 766. No files changed.'}

$changes=@()
$runner='server/IRLMMO.Infrastructure/Data/Migrations/DatabaseMigrationRunner.cs'
$source=[IO.File]::ReadAllText((Join-Path $root $runner))
$match=[regex]::Matches($source,'(?m)^([ \t]*)FrostlightMigration\.Definition(?=[ \t]*,?[ \t]*\r?$)')
if($match.Count -ne 1){throw 'Expected one Frostlight migration registration. No files changed.'}
$step='GuildRaid767Migration.Definition'
$found=[regex]::Matches($source,'(?m)^[ \t]*GuildRaid767Migration\.Definition(?=[ \t]*,?[ \t]*\r?$)')
if($found.Count -eq 0){
    if($source.Contains($step)){throw 'Unexpected existing migration registration. No files changed.'}
    $nl=if($source.Contains("`r`n")){"`r`n"}else{"`n"}
    $at=$match[0].Index+$match[0].Length
    $next=$source.Insert($at,','+$nl+$match[0].Groups[1].Value+$step)
    $changes+=[pscustomobject]@{Path=$runner;Next=$next;Before=(Get-SourceDigest $source);After=(Get-SourceDigest $next)}
    Write-Host "Prepared $runner"
}elseif($found.Count -ne 1 -or $found[0].Index -le $match[0].Index){throw 'Duplicate or out of order migration. No files changed.'}

$payload=[ordered]@{
    'server/IRLMMO.Infrastructure/Data/Migrations/GuildRaid767Migration.cs'='A05F92F71A6A438040A0305BBA572C7FDF72F858F77BFA214A6914BF56F24E82'
    'server/IRLMMO.Tests/GuildRaid767Tests.cs'='664772308FA88DD315039125D2F3AE61AAD0768513254230AA3A547DF1D5D06B'
}
foreach($relative in $payload.Keys){
    $next=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $relative))
    if((Get-SourceDigest $next) -ne $payload[$relative]){throw "Package check failed for $relative"}
    $path=Join-Path $root $relative
    if(Test-Path -LiteralPath $path){
        if((Get-SourceDigest ([IO.File]::ReadAllText($path))) -eq $payload[$relative]){continue}
        throw "Conflicting local file $relative. No files changed."
    }
    if(!(Test-Path -LiteralPath (Split-Path $path) -PathType Container)){throw "Missing project folder for $relative"}
    $changes+=[pscustomobject]@{Path=$relative;Next=$next;Before=$null;After=$payload[$relative]}
    Write-Host "Prepared $relative"
}
Write-Host "Verified Guild Raid 767 source files. $($changes.Count) changes."
if(!$Apply){Write-Host 'Read-only preview. Use -Apply -RebuildApi to install, test and deploy.';return}
$backup=Join-Path (Split-Path $root) ("GuildRaid767-Backup-"+[Guid]::NewGuid().ToString('N'))
if($changes.Count){
    [void][IO.Directory]::CreateDirectory($backup)
    foreach($item in $changes){
        if(!$item.Before){continue}
        $dest=Join-Path $backup $item.Path
        [void][IO.Directory]::CreateDirectory((Split-Path $dest))
        [IO.File]::Copy((Join-Path $root $item.Path),$dest)
    }
    $changes|Select-Object Path,Before,After|ConvertTo-Json|Set-Content -LiteralPath "$backup/Changes.json" -Encoding UTF8
    Write-Host "Backup at $backup"
}
$written=@()
Push-Location -LiteralPath $root
try{
    foreach($item in $changes){
        $file=Join-Path $root $item.Path
        if(!$item.Before){
            if(Test-Path -LiteralPath $file){throw "$file appeared during preflight."}
        }elseif((Get-SourceDigest ([IO.File]::ReadAllText($file))) -ne $item.Before){throw "$file changed during preflight."}
        $written+=$item
        [IO.File]::WriteAllText($file,$item.Next,(New-Object Text.UTF8Encoding($false)))
        if((Get-SourceDigest ([IO.File]::ReadAllText($file))) -ne $item.After){throw "Write check failed for $file"}
    }
    dotnet build server/IRLMMO.Api/IRLMMO.Api.csproj -c Release
    if($LASTEXITCODE){throw 'API build failed'}
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~GuildRaid767Tests' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE){throw 'Ability registration test failed'}
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~GuildRaid766Tests' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE){throw 'Guild combat and courtyard transition test failed'}
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~GuildRaid765Tests' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE){throw 'PostgreSQL raid query translation test failed'}
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~Season|FullyQualifiedName~Guild|FullyQualifiedName~HomeZone|FullyQualifiedName~HomeFurniture|FullyQualifiedName~CombatSession|FullyQualifiedName~WorldBoss|FullyQualifiedName~ResourceReward|FullyQualifiedName~EconomyOperation|FullyQualifiedName~InventoryItemMutation|FullyQualifiedName~TestDungeon|FullyQualifiedName~KragthornTests|FullyQualifiedName~Frostlight|FullyQualifiedName~Crafting|FullyQualifiedName~HomeRecipe|FullyQualifiedName~LifetimeProgression' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE){throw 'Server regression tests failed'}
}catch{
    foreach($item in $written){
        $file=Join-Path $root $item.Path
        if(!(Test-Path -LiteralPath $file -PathType Leaf)){continue}
        if((Get-SourceDigest ([IO.File]::ReadAllText($file))) -ne $item.After){Write-Warning "Changed during checks. Inspect $file and $backup.";continue}
        if($item.Before){[IO.File]::Copy((Join-Path $backup $item.Path),$file,$true)}
        else{Remove-Item -LiteralPath $file}
    }
    Write-Host 'Restored previous source files. Deployment was not started.'
    throw
}finally{Pop-Location}
Write-Host 'Guild Raid 767 checks passed.'
if(!$RebuildApi){return}
Push-Location -LiteralPath (Join-Path $root 'deploy')
try{
    docker compose up -d --no-deps --build irlmmo-api
    if($LASTEXITCODE){throw 'API deployment failed. Check Docker Compose output.'}
    $address=docker compose port irlmmo-api 8080 | Select-Object -First 1
    if($address -notmatch ':(\d+)$'){throw 'API rebuilt. No published port found for local readiness check.'}
    $uri="http://127.0.0.1:$($Matches[1])/health/ready"
    $deadline=[DateTime]::UtcNow.AddMinutes(2)
    do{
        try{
            $response=Invoke-WebRequest -UseBasicParsing -Uri $uri -TimeoutSec 3 -MaximumRedirection 0
            if($response.StatusCode -eq 200){Write-Host 'GameServer API is ready. Guild Raid 767 installed.';return}
        }catch{$reason=$_.Exception.Message}
        Start-Sleep -Seconds 2
    }while([DateTime]::UtcNow -lt $deadline)
    throw "API rebuilt but readiness unconfirmed at $uri. $reason"
}finally{Pop-Location}
