#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',[switch]$Apply,[Alias('RebuildApi')][switch]$Rebuild)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
function Get-SourceDigest([string]$source) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try{
        $data=[Text.Encoding]::UTF8.GetBytes($source.Replace([string][char]13,'').TrimStart([char]65279).TrimEnd())
        return [BitConverter]::ToString($sha.ComputeHash($data)).Replace('-','')
    }finally{$sha.Dispose()}
}
if(!(Test-Path -LiteralPath (Join-Path $root 'server/IRLMMO.Admin/Pages/DungeonDownload.cshtml.cs'))){throw 'Expected the GameServer checkout with Dungeon Sync and the staff portal.'}
$changes=@()
foreach($row in (Get-Content -LiteralPath "$PSScriptRoot/Manifest.json" -Raw -Encoding UTF8 | ConvertFrom-Json)){
    if($row.path -notmatch '^server/IRLMMO\.(Api/Endpoints/(SeasonPublication|ProjectEconomy|SeasonDownload)\.cs|Admin/Pages/SeasonDownload\.cshtml(\.cs)?)$'){throw 'Unexpected package path'}
    $path=Join-Path $root $row.path
    $original=$null
    if(Test-Path -LiteralPath $path -PathType Leaf){
        $original=[IO.File]::ReadAllText($path)
        $digest=Get-SourceDigest $original
        if($digest -eq $row.after){continue}
        if($digest -ne $row.before ){throw "Unexpected version of $($row.path). Expected Frostlight Workshop 754 R2. No files changed."}
        $next=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $row.file))
    }else{
        if($row.before){throw "Missing $path"}
        $next=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $row.file))
    }
    if((Get-SourceDigest $next) -ne $row.after){throw "Package check failed for $path"}
    $changes+=[pscustomobject]@{Path=$row.path;Next=$next;New=($null -eq $original)}
    Write-Host "Prepared $($row.path)"
}
Write-Host "Verified community project source files. $($changes.Count) changes."
if(!$Apply){Write-Host 'Read-only preview. Use -Apply to install and run local checks.';return}
$stamp=[Guid]::NewGuid().ToString('N')
$backup=Join-Path (Split-Path $root) "SeasonSync756-Backup-$stamp"
[void][IO.Directory]::CreateDirectory($backup)
foreach($item in $changes){
    if(!$item.New){
        $dest=Join-Path $backup $item.Path
        [void][IO.Directory]::CreateDirectory((Split-Path $dest))
        [IO.File]::Copy((Join-Path $root $item.Path),$dest)
    }
}
$changes|Select-Object Path,New|ConvertTo-Json|Set-Content "$backup/Changes.json"
Write-Host "Backup at $backup"
$written=@()
Push-Location -LiteralPath $root
try{
    foreach($item in $changes){
        $file=Join-Path $root $item.Path
        $written+=$item
        [IO.File]::WriteAllText($file,$item.Next,(New-Object Text.UTF8Encoding($false)))
    }
    dotnet build server/IRLMMO.Api/IRLMMO.Api.csproj -c Release
    if($LASTEXITCODE){throw 'API build failed'}
    dotnet build server/IRLMMO.Admin/IRLMMO.Admin.csproj -c Release
    if($LASTEXITCODE){throw 'Admin portal build failed'}
    dotnet run --project "$PSScriptRoot/Check/Check.csproj" -c Release
    if($LASTEXITCODE){throw 'Community project rules failed'}
    dotnet test server/IRLMMO.Tests/IRLMMO.Tests.csproj -c Release --filter 'FullyQualifiedName~Mercenary|FullyQualifiedName~TestDungeon|FullyQualifiedName~KragthornTests|FullyQualifiedName~FrostlightPublicationTests|FullyQualifiedName~DungeonFinder|FullyQualifiedName~AdventureTravel|FullyQualifiedName~Crafting|FullyQualifiedName~HomeRecipe|FullyQualifiedName~LifetimeProgression|FullyQualifiedName~Chat' -- RunConfiguration.TreatNoTestsAsError=true
    if($LASTEXITCODE){throw 'Server regression tests failed'}
}catch{
    foreach($item in $written){
        $file=Join-Path $root $item.Path
        if($item.New){if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}}
        else{[IO.File]::Copy((Join-Path $backup $item.Path),$file,$true)}
    }
    Write-Host 'Restored previous source files. Deployment was not started.'
    throw
}finally{Pop-Location}
Write-Host 'Season sync 756 checks passed.'
if(!$Rebuild){return}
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
            if($response.StatusCode -eq 200){Write-Host 'GameServer API is ready. Season sync 756 installed. Check portal access using a fresh code.';return}
        }catch{$reason=$_.Exception.Message}
        Start-Sleep -Seconds 2
    }while([DateTime]::UtcNow -lt $deadline)
    throw "API rebuilt but readiness unconfirmed at $uri. $reason"
}finally{Pop-Location}
