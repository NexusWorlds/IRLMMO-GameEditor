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
$manifest=Get-Content -LiteralPath "$PSScriptRoot/Manifest.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$changes=@()
if (@($manifest).Count -ne 31) {throw 'Incomplete Frostlight 789 manifest.'}
$seen=@{}
foreach($row in $manifest){
    $relative=$row.path
    if($relative -cnotin @('server/IRLMMO.Api/Endpoints/AdventureHarvestStore.cs','server/IRLMMO.Api/Endpoints/ArenaHub.cs','server/IRLMMO.Api/Endpoints/DungeonDelivery.cs','server/IRLMMO.Api/Endpoints/FestivalBoard.cs','server/IRLMMO.Api/Endpoints/FestivalStock.cs','server/IRLMMO.Api/Endpoints/FrostlightShop.cs','server/IRLMMO.Api/Endpoints/GuildSite.cs','server/IRLMMO.Api/Endpoints/NpcEndpoints.TalkSelection.cs','server/IRLMMO.Api/Endpoints/ProjectEconomy.cs','server/IRLMMO.Api/Endpoints/SeasonPublication.cs','server/IRLMMO.Api/Endpoints/ServerBuild.cs','server/IRLMMO.Api/Endpoints/TestDungeonEndpoints.cs','server/IRLMMO.Core/Gameplay/ClassQuestNpcDialoguePolicy.cs','server/IRLMMO.Core/Gameplay/LayerLabPetPacks.cs','server/IRLMMO.Core/Gameplay/WorldObjectiveCatalog.cs','server/IRLMMO.Core/Progression/AuthoringRules.cs','server/IRLMMO.Core/Progression/FestivalDefaults.resx','server/IRLMMO.Core/Progression/FestivalDialogue.cs','server/IRLMMO.Core/Progression/FestivalRules.cs','server/IRLMMO.Infrastructure/Chat/PublicChatService.cs','server/IRLMMO.Infrastructure/Gameplay/FestivalInvitation.cs','server/IRLMMO.Infrastructure/Gameplay/FestivalJournal.cs','server/IRLMMO.Infrastructure/Gameplay/FrostlightWallet.cs','server/IRLMMO.Infrastructure/Gameplay/ObjectiveClaimService.Claim.cs','server/IRLMMO.Infrastructure/Gameplay/ObjectiveClaimService.cs','server/IRLMMO.Infrastructure/Gameplay/ObjectiveProgressService.cs','server/IRLMMO.Infrastructure/Gameplay/ObjectiveProgressService.Grants.cs','server/IRLMMO.Infrastructure/Gameplay/ObjectiveProgressService.Schedules.cs','server/IRLMMO.Infrastructure/Progression/LifetimeProgressionService.Achievements.cs','server/IRLMMO.Infrastructure/Progression/LifetimeProgressionService.Catalogue.cs','server/IRLMMO.Tests/Festival788Tests.cs') -or $seen.ContainsKey($relative)){throw "Invalid source path $relative"}
    $seen[$relative]=$true
    $next=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $relative))
    if((Get-SourceDigest $next) -ne $row.after){throw "Package check failed for $relative"}
    $path=Join-Path $root $relative
    $digest=$null
    if(Test-Path -LiteralPath $path -PathType Leaf){
        $digest=Get-SourceDigest ([IO.File]::ReadAllText($path))
        if($digest -eq $row.after){continue}
    }
    if(($digest -ne $row.before -and (!$row.revision2 -or $digest -ne $row.revision2) -and (!$row.first789 -or $digest -ne $row.first789) -and (!$row.balanced788 -or $digest -ne $row.balanced788) -and (!$row.previous788 -or $digest -ne $row.previous788)) -or !(Test-Path -LiteralPath (Split-Path $path) -PathType Container)){
        throw "Unexpected version of $relative. Expected GameServer with 787, either 788, original 789 or 789 R2 installed. No files changed."
    }
    $changes+=[pscustomobject]@{Path=$relative;Next=$next;Before=$digest;After=$row.after}
    Write-Host "Prepared $relative"
}
Write-Host "Verified Frostlight 789 source files. $($changes.Count) changes."
if(!$Apply){Write-Host 'Read-only preview. Use -Apply -RebuildApi to install, test and deploy.';return}
$backup=Join-Path (Split-Path $root) ("Festival789-Backup-"+[Guid]::NewGuid().ToString('N'))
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
    dotnet build server/IRLMMO.Admin/IRLMMO.Admin.csproj -c Release
    if($LASTEXITCODE){throw 'Portal build failed'}
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~Festival788Tests|FullyQualifiedName~WorldObjective|FullyQualifiedName~ObjectiveProgress|FullyQualifiedName~ObjectiveClaim|FullyQualifiedName~NpcQuest|FullyQualifiedName~PublicChat|FullyQualifiedName~LayerLab|FullyQualifiedName~Factory779Tests|FullyQualifiedName~Companion|FullyQualifiedName~CombatStat|FullyQualifiedName~AdventureJournalTests|FullyQualifiedName~DungeonFinder|FullyQualifiedName~Adventure|FullyQualifiedName~DungeonClaims|FullyQualifiedName~DungeonGathering|FullyQualifiedName~DungeonHarvest|FullyQualifiedName~WorldEvent|FullyQualifiedName~MinorWorld|FullyQualifiedName~Arena|FullyQualifiedName~Season|FullyQualifiedName~Guild|FullyQualifiedName~HomeZone|FullyQualifiedName~HomeFurniture|FullyQualifiedName~CombatSession|FullyQualifiedName~WorldBoss|FullyQualifiedName~ResourceReward|FullyQualifiedName~EconomyOperation|FullyQualifiedName~InventoryItemMutation|FullyQualifiedName~TestDungeon|FullyQualifiedName~KragthornTests|FullyQualifiedName~Frostlight|FullyQualifiedName~Crafting|FullyQualifiedName~HomeRecipe|FullyQualifiedName~LifetimeProgression|FullyQualifiedName~CombatReward|FullyQualifiedName~Progression|FullyQualifiedName~VictoryRewards' -- RunConfiguration.TreatNoTestsAsError=true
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
Write-Host 'Frostlight 789 checks passed.'
if(!$RebuildApi){return}
Push-Location -LiteralPath (Join-Path $root 'deploy')
try{
    docker compose up -d --no-deps --build irlmmo-api irlmmo-admin
    if($LASTEXITCODE){throw 'API deployment failed. Check Docker Compose output.'}
    $address=docker compose port irlmmo-api 8080 | Select-Object -First 1
    if($address -notmatch ':(\d+)$'){throw 'API rebuilt. No published port found for local readiness check.'}
    $uri="http://127.0.0.1:$($Matches[1])/health/ready"
    $deadline=[DateTime]::UtcNow.AddMinutes(2)
    do{
        try{
            $response=Invoke-WebRequest -UseBasicParsing -Uri $uri -TimeoutSec 3 -MaximumRedirection 0
            if($response.StatusCode -eq 200){
                $build=Invoke-RestMethod -Uri ($uri.Replace('/health/ready','/server-build')) -TimeoutSec 3 -MaximumRedirection 0
                if($build.build -eq 789 -and $build.frostlightEconomy -eq 2 -and $build.questDialogue -eq 2 -and $build.questRevision -eq 3){Write-Host 'GameServer API is ready. Frostlight 789 revision 3 installed.';return}
            }
        }catch{$reason=$_.Exception.Message}
        Start-Sleep -Seconds 2
    }while([DateTime]::UtcNow -lt $deadline)
    throw "API rebuilt but readiness unconfirmed at $uri. $reason"
}finally{Pop-Location}
