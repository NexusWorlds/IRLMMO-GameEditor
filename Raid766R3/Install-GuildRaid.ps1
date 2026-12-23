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
if (@($manifest).Count -ne 7) {throw 'Incomplete Guild Raid 766 R3 manifest.'}
$seen=@{}
foreach($row in $manifest){
    $relative=$row.path
    if($relative -notmatch '^server/IRLMMO\.(Api/Endpoints/GuildSite\.cs|Tests/GuildRaid766Tests\.cs|Infrastructure/(Gameplay/CombatSessionService\.(SessionStart|SessionJoin|SessionClosure|GuildRaid)|Housing/HomeAuthorityService\.Connections)\.cs)$' -or $seen.ContainsKey($relative)){throw "Invalid source path $relative"}
    $seen[$relative]=$true
    if($relative -eq 'server/IRLMMO.Infrastructure/Housing/HomeAuthorityService.Connections.cs'){
        # Preserve the installed room write scheduler and any unrelated server changes.
        $spec=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Reconnect.json'))
        if((Get-SourceDigest $spec) -ne $row.after){throw 'Reconnect edits do not match the package.'}
        # Windows PowerShell 5.1 emits a JSON array as one pipeline object.
        # Direct assignment keeps the three entries at the same depth in 5.1 and 7.
        $edits=ConvertFrom-Json -InputObject $spec
        if($edits.Count -ne 3){throw 'Incomplete reconnect edits.'}
        $path=Join-Path $root $relative
        $original=[IO.File]::ReadAllText($path)
        $newline=if($original.Contains("`r`n")){"`r`n"}else{"`n"}
        $first=$original.IndexOf(' JoinRealtimeAsync(', [StringComparison]::Ordinal)
        $last=$original.IndexOf(' MarkRealtimeDisconnectedAsync(', [StringComparison]::Ordinal)
        if($first -lt 0 -or $last -le $first -or $original.LastIndexOf(' JoinRealtimeAsync(', [StringComparison]::Ordinal) -ne $first){
            throw "Cannot locate the unique room reconnect method in $relative. No files changed."
        }
        $body=$original.Substring($first,$last-$first)
        $already=0
        foreach($edit in $edits){
            $before=$edit.before.Replace("`n",$newline)
            $after=$edit.after.Replace("`n",$newline)
            $count=[regex]::Matches($body,[regex]::Escape($before)).Count
            $patched=[regex]::Matches($body,[regex]::Escape($after)).Count
            if($count -eq 0 -and $patched -eq 1){$already++;continue}
            if($count -ne 1 -or $patched -ne 0){throw "Unexpected guest reconnect block in $relative. No files changed."}
            $body=$body.Replace($before,$after)
        }
        if($already -eq 3){continue}
        if($already -ne 0){throw "Incomplete previous reconnect patch in $relative. No files changed."}
        $next=$original.Substring(0,$first)+$body+$original.Substring($last)
        $changes+=[pscustomobject]@{Path=$relative;Next=$next;Before=(Get-SourceDigest $original);After=(Get-SourceDigest $next)}
        Write-Host "Prepared guest reconnect edits in $relative"
        continue
    }
    $next=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $relative))
    if((Get-SourceDigest $next) -ne $row.after){throw "Package check failed for $relative"}
    $path=Join-Path $root $relative
    $digest=$null
    if(Test-Path -LiteralPath $path -PathType Leaf){
        $digest=Get-SourceDigest ([IO.File]::ReadAllText($path))
        if($digest -eq $row.after){continue}
    }
    if(($digest -ne $row.before) -or !(Test-Path -LiteralPath (Split-Path $path) -PathType Container)){
        throw "Unexpected version of $relative. Expected GameServer with Guild Raid 765 installed. No files changed."
    }
    $changes+=[pscustomobject]@{Path=$relative;Next=$next;Before=$digest;After=$row.after}
    Write-Host "Prepared $relative"
}
Write-Host "Verified Guild Raid 766 R3 source files. $($changes.Count) changes."
if(!$Apply){Write-Host 'Read-only preview. Use -Apply -RebuildApi to install, test and deploy.';return}
$backup=Join-Path (Split-Path $root) ("GuildRaid766R3-Backup-"+[Guid]::NewGuid().ToString('N'))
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
Write-Host 'Guild Raid 766 R3 checks passed.'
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
            if($response.StatusCode -eq 200){Write-Host 'GameServer API is ready. Guild Raid 766 R3 installed.';return}
        }catch{$reason=$_.Exception.Message}
        Start-Sleep -Seconds 2
    }while([DateTime]::UtcNow -lt $deadline)
    throw "API rebuilt but readiness unconfirmed at $uri. $reason"
}finally{Pop-Location}
