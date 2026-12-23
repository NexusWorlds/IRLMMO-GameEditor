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
$files=@('TestDungeonEndpoints.cs','ProjectBook.cs','ProjectEconomy.cs','ProjectService.cs','ProjectRules.cs','LifetimeProgressionEndpoints.cs')
$manifest=Get-Content -LiteralPath "$PSScriptRoot/Manifest.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$changes=@()
foreach($name in $files){
    $relative="server/IRLMMO.Api/Endpoints/$name"
    $rows=@($manifest | Where-Object { $_.file -eq $name -and $_.path -eq $relative })
    if($rows.Count -ne 1){throw "Invalid manifest for $name"}
    $row=$rows[0]
    $next=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))
    if((Get-SourceDigest $next) -ne $row.after){throw "Package check failed for $name"}
    $path=Join-Path $root $relative
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw "Missing $path. Expected the GameServer checkout with Frostlight Sync 756 or Donation 757."}
    $digest=Get-SourceDigest ([IO.File]::ReadAllText($path))
    if($digest -eq $row.after){continue}
    if($digest -ne $row.before -and $digest -ne $row.prior){throw "Unexpected version of $relative. Expected Frostlight Sync 756 or Donation 757. No files changed."}
    $changes+=[pscustomobject]@{Path=$relative;Next=$next;Before=$digest;After=$row.after}
    Write-Host "Prepared $relative"
}
Write-Host "Verified festival source files. $($changes.Count) changes."
if(!$Apply){Write-Host 'Read-only preview. Use -Apply -RebuildApi to install, test and deploy.';return}
$backup=Join-Path (Split-Path $root) ("Festival758-Backup-"+[Guid]::NewGuid().ToString('N'))
if($changes.Count){
    foreach($item in $changes){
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
        if((Get-SourceDigest ([IO.File]::ReadAllText($file))) -ne $item.Before){throw "$file changed during preflight."}
        $written+=$item
        [IO.File]::WriteAllText($file,$item.Next,(New-Object Text.UTF8Encoding($false)))
        if((Get-SourceDigest ([IO.File]::ReadAllText($file))) -ne $item.After){throw "Write check failed for $file"}
    }
    dotnet build server/IRLMMO.Api/IRLMMO.Api.csproj -c Release
    if($LASTEXITCODE){throw 'API build failed'}
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~EconomyOperation|FullyQualifiedName~InventoryItemMutation|FullyQualifiedName~TestDungeon|FullyQualifiedName~KragthornTests|FullyQualifiedName~Frostlight|FullyQualifiedName~Crafting|FullyQualifiedName~HomeRecipe|FullyQualifiedName~LifetimeProgression' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE){throw 'Server regression tests failed'}
}catch{
    foreach($item in $written){
        [IO.File]::Copy((Join-Path $backup $item.Path),(Join-Path $root $item.Path),$true)
    }
    Write-Host 'Restored previous source files. Deployment was not started.'
    throw
}finally{Pop-Location}
Write-Host 'Frostlight festival 758 checks passed.'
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
            if($response.StatusCode -eq 200){Write-Host 'GameServer API is ready. Frostlight festival 758 installed.';return}
        }catch{$reason=$_.Exception.Message}
        Start-Sleep -Seconds 2
    }while([DateTime]::UtcNow -lt $deadline)
    throw "API rebuilt but readiness unconfirmed at $uri. $reason"
}finally{Pop-Location}
