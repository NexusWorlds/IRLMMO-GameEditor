#Requires -Version 7.0
# Run as a child process so expensive packers never block the WPF dispatcher.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Workspace,[Parameter(Mandatory)][string]$Job,
      [ValidateSet('Preview','Sign')][string]$Action='Preview',[string]$ReviewHash)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$Workspace=[IO.Path]::GetFullPath($Workspace)
$Job=[IO.Path]::GetFullPath($Job)
$desktop="$Workspace/IRLMMO.Desktop"
$android="$Workspace/IRLMMO.Android"
$editor="$Workspace/IRLMMO.GameEditor"
$w="$Job/IRLMMO.Desktop"
$a="$Job/IRLMMO.Android"
$e="$Job/IRLMMO.GameEditor/Source"
$play=[regex]::Match([IO.File]::ReadAllText("$android/app/build.gradle.kts"),'(?m)^\s*versionCode\s*=\s*(\d+)').Groups[1].Value
$build=([xml][IO.File]::ReadAllText("$desktop/Client/IRLMMO.Desktop.csproj")).Project.PropertyGroup.Version
if($play -notmatch '^\d+$' -or $build -notmatch '^\d+\.\d+\.\d+$'){throw 'Check the project versions in Gradle and the Windows project.'}
$playBase="$android/config/android-$play-baseline.json"
$winBase="$desktop/ReleaseTool/windows-$build-baseline.json"
$review="$a/app/build/content-review"
$packs="$w/Client/Content/packs"
$mobile=[ordered]@{}
$windows=[ordered]@{}
foreach($name in 'avatar','pets','enemies','inventory','combat-vfx','world','crafting','interiors','music','sounds','interface','media.index'){
    $file=if($name -eq 'media.index'){$name}else{"$name.irlpak"}
    $media=$name -notin 'avatar','pets','enemies','inventory','combat-vfx'
    $windows[$file]=if($media){"$packs/media/packs/$file"}else{"$packs/$file"}
    $mobile[$file]=if($media){"$review/media/packs/$file"}elseif($name -eq 'combat-vfx'){"$packs/$file"}else{"$review/actors/$file"}
}
$mobile['documents.irlpak']="$review/documents.irlpak"
$windows['layouts.irlpak']="$packs/layouts.irlpak"
function Get-FileDigest($path){(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
function Read-Baseline($file,$files){
    if(![IO.File]::Exists($file)){return @{}}
    $table=[IO.File]::ReadAllText($file)|ConvertFrom-Json -AsHashtable
    if($table.Count -ne $files.Count){throw "Wrong pack count in $file. Restore the original baseline."}
    foreach($key in $files.Keys){if($table[$key] -cnotmatch '^[0-9A-F]{64}$'){throw "Missing or invalid $key in $file"}}
    return $table
}
$original=Read-Baseline $winBase $windows
$bundled=Read-Baseline $playBase $mobile
function Copy-InputFile($source,$dest){
    $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    [IO.File]::Copy($source,$dest,$false)
}
# Match the Android and Windows release builders. Exclude pending catalogue
# imports from the sandbox only, keeping the originals in the working tree.
$pendingIcons=@()
$pendingList="$android/config/inventory-pending.txt"
if([IO.File]::Exists($pendingList)){$pendingIcons=[IO.File]::ReadAllLines($pendingList)}
$catalogue=[IO.Path]::GetFullPath("$android/app/src/main/res-catalogue/drawable-nodpi")
function Copy-InputTree($source,$dest){
    $null=[IO.Directory]::CreateDirectory($dest)
    $options=[IO.EnumerationOptions]::new()
    $options.RecurseSubdirectories=$true
    $options.AttributesToSkip=[IO.FileAttributes]::ReparsePoint
    $options.IgnoreInaccessible=$false
    foreach($path in [IO.Directory]::EnumerateFiles($source,'*',$options)){
        if([IO.Path]::GetDirectoryName($path) -eq $catalogue -and $pendingIcons -contains [IO.Path]::GetFileName($path)){continue}
        Copy-InputFile $path (Join-Path $dest ([IO.Path]::GetRelativePath($source,$path)))
    }
}
function Get-ReviewRows($platform,$paths,$base){
    $total=0L
    foreach($name in $paths.Keys){
        $source=$paths[$name]
        $bytes=([IO.FileInfo]$source).Length
        $hash=Get-FileDigest $source
        $limit=switch($name){
            'media.index'{2}
            'documents.irlpak'{8}
            {$_ -in 'combat-vfx.irlpak','layouts.irlpak'}{16}
            'enemies.irlpak'{
                if(($platform -eq 'Android' -and [int]$play -ge 770) -or
                   ($platform -eq 'Windows' -and [version]$build -ge [version]'0.0.179')){48}else{32}
            }
            {$_ -in 'avatar.irlpak','inventory.irlpak','pets.irlpak'}{32}
            'music.irlpak'{if($platform -eq 'Windows'){256}else{128}}
            default{128}
        }
        # Windows sends only overrides. Android validates the complete manifest,
        # including bundled files. Permit an unsigned preview to diagnose oversize inputs.
        $listed=$platform -eq 'Android' -or ($base.Count -and $hash -cne $base[$name])
        if($bytes -lt 12 -or ($listed -and $bytes -gt $limit*1MB -and ($Action -eq 'Sign' -or $platform -eq 'Windows'))){
            throw "$platform $name is outside the client size limit of $limit MiB."
        }
        if($listed){$total+=$bytes}
        [ordered]@{Platform=$platform;Name=$name;Bytes=$bytes;Hash=$hash;Baseline=$base[$name]}
    }
    if($total -gt 512MB){throw "$platform exceeds the 512 MiB client limit."}
}
if($Action -eq 'Preview'){
    Write-Output "1 / 5   Copying project inputs for Android $play and Windows $build"
    foreach($tool in 'java','javac','node'){if(!(Get-Command $tool -ErrorAction SilentlyContinue)){throw "Install $tool on the build PC and reopen the editor."}}
    foreach($dir in 'app/src/main','app/src/debug/assets/ui','app/src/test/resources','tools','config'){
        Copy-InputTree "$android/$dir" "$a/$dir"
    }
    Copy-InputFile "$android/app/build.gradle.kts" "$a/app/build.gradle.kts"
    foreach($file in 'Sync-Content.ps1','Sync-Presentation.ps1','Sync-Presentation.cjs','Sync-SkillContent.ps1','Audit-UI.cjs','Pack-ClientData.cjs','UiContract.json','New-AndroidContent.ps1','Tools/PackStaging/StagingKeys.ps1','Client/client-settings.json','Renderer/AvatarRenderer.java','Renderer/CreatureFrameBaker.java'){
        Copy-InputFile "$desktop/$file" "$w/$file"
    }
    foreach($file in Get-ChildItem -LiteralPath "$desktop/Client" -File | Where-Object Extension -in '.cs','.xaml'){
        Copy-InputFile $file.FullName "$w/Client/$($file.Name)"
    }
    foreach($source in 'MaterialColors.cs','ActorEffect.cs'){
        Copy-InputFile "$editor/Source/$source" "$e/$source"
    }
    foreach($file in Get-ChildItem -LiteralPath "$editor/Source" -File -Filter '*.json'){
        Copy-InputFile $file.FullName "$e/$($file.Name)"
    }
    if([IO.File]::Exists("$Job/Furniture/catalog.json")){
        foreach($file in @('catalog.json') + @(0..15 | ForEach-Object {"page$_.json"})){
            [IO.File]::Copy("$Job/Furniture/$file","$a/app/src/main/assets/furniture/$file",$true)
        }
    }
    $layoutFiles=[IO.File]::ReadAllText("$Job/inputs.json")|ConvertFrom-Json -AsHashtable
    foreach($name in $layoutFiles.Keys){
        $path=$layoutFiles[$name]
        $runtime="$a/app/src/main/assets/ui/$name"
        if($name -cnotmatch '^[a-zA-Z0-9_-]+(\.layout|\.editor)?\.json$' -or
            (![IO.File]::Exists($runtime) -and ![IO.File]::Exists("$e/$name"))){throw "Unknown runtime layout $name."}
        [Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($path)).Dispose()
        Write-Output "Using saved layout   $name"
        foreach($other in $runtime,"$e/$name","$a/app/src/debug/assets/ui/$name"){
            if([IO.File]::Exists($other)){[IO.File]::Copy($path,$other,$true)}
        }
    }
    Write-Output '2 / 5   Building Android artwork, icons, audio and effects'
    & "$w/New-AndroidContent.ps1" -ReviewOnly
    # Only the isolated build sees candidate pins. Never auto-approve source checksums.
    $changes=@()
    foreach($name in 'avatar','pets','inventory','enemies','media','combat-vfx'){
        $candidate=if($name -eq 'combat-vfx'){& java "$a/tools/CombatPack.java" "$a/app/src/main/assets"}
            elseif($name -eq 'media'){[IO.File]::ReadAllText("$review/media/media.sha256").Trim()}
            else{[IO.File]::ReadAllText("$review/actors/$name.sha256").Trim()}
        if($candidate -cnotmatch '^[a-f0-9]{64}$'){throw "Cannot calculate $name checksum."}
        if($candidate -cne [IO.File]::ReadAllText("$a/config/$name.sha256").Trim()){
            $changes+=$name
            [IO.File]::WriteAllText("$a/config/$name.sha256",$candidate)
        }
    }
    $docs="$desktop/artifacts/Play-$play/documents.irlpak"
    if(![IO.File]::Exists($docs)){$docs="$android/app/build/generated/packedAssets/packs/documents.irlpak"}
    if(![IO.File]::Exists($docs)){throw "Build Android $play first to create the original documents.irlpak."}
    Copy-InputFile $docs "$Job/original.irlpak"
    if($bundled.Count -and (Get-FileDigest "$Job/original.irlpak") -cne $bundled['documents.irlpak']){
        throw "Restore the exact Play $play documents.irlpak in Desktop/artifacts/Play-$play. The available copy belongs to another build."
    }
    & java "$desktop/Tools/PackStaging/UpdateLayouts.java" "$Job/original.irlpak" "$review/media/ui" "$review/documents.irlpak"
    if($LASTEXITCODE){throw 'Android document set changed. Build the matching Android app before preparing content.'}
    Write-Output '3 / 5   Syncing Windows from the same Android and editor inputs'
    & "$w/Sync-Content.ps1"
    Write-Output '4 / 5   Checking UI bindings and packing Windows layouts'
    & node "$w/Audit-UI.cjs" --source
    if($LASTEXITCODE){throw 'UI check failed. Restore the missing controls or update both clients for the new binding.'}
    & node "$w/Pack-ClientData.cjs"
    if($LASTEXITCODE){throw 'Could not prepare Windows layouts.'}
    Write-Output '5 / 5   Comparing shared packs and calculating download sizes'
    foreach($group in 'combat-vfx','world','interiors','crafting','enemies','inventory'){
        $file="$group.irlpak"
        if((Get-FileDigest $windows[$file]) -cne (Get-FileDigest $mobile[$file])){throw "Android and Windows disagree on $file. Check the shared artwork."}
    }
}
$rows=@(Get-ReviewRows Android $mobile $bundled;Get-ReviewRows Windows $windows $original)
$report=[ordered]@{Android=$play;Windows=$build;Files=$rows}
$details=$report|ConvertTo-Json -Depth 5 -Compress
if($Action -eq 'Preview'){
    [IO.File]::WriteAllText("$Job/preview.json",$details)
    [IO.File]::WriteAllText("$Job/changes.json",(ConvertTo-Json -InputObject $changes -Compress))
    Write-Output 'Review ready. No signatures or live changes.'
    return
}

if(!$bundled.Count -or !$original.Count){throw 'Both app baselines are required. Open Build setup and prepare a fresh preview.'}
if($ReviewHash -cne (Get-FileDigest "$Job/preview.json") -or $details -cne [IO.File]::ReadAllText("$Job/preview.json")){
    throw 'The candidate, app versions or baselines changed after review. Prepare a fresh preview.'
}
if(!($rows|Where-Object {$_.Hash -cne $_.Baseline})){throw 'All packs match the original builds. Use the dedicated restore action in Release Manager if needed.'}
. "$desktop/Tools/PackStaging/StagingKeys.ps1"
. "$desktop/Tools/PackStaging/Write-ContentPacks.ps1"
$revision=[DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$written=@{}
$expected=@{}
$pending="$Job/Content-$revision.pending"
function Write-SignedManifest($platform,$target,$files,$role,$keyPath,$public,$padding,$limit){
    $key=Get-ClientSigningKey -KeyHome $keyPath -Role $role
    try{
        $body=[ordered]@{format="irlmmo-$platform-packs-v1";build=$target;revision=$revision;files=$files}
        $bytes=[Text.Encoding]::UTF8.GetBytes(($body|ConvertTo-Json -Depth 6 -Compress))
        $signature=$key.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,$padding)
        $verify=[Security.Cryptography.RSA]::Create()
        try{
            $verify.ImportFromPem([IO.File]::ReadAllText($public))
            if(!$verify.VerifyData($bytes,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256,$padding)){throw "The $platform signing key does not match the client."}
        }finally{$verify.Dispose()}
        $envelope=[ordered]@{payload=[Convert]::ToBase64String($bytes);signature=[Convert]::ToBase64String($signature)}
        $signed=[Text.Encoding]::UTF8.GetBytes(($envelope|ConvertTo-Json -Compress))
        if($signed.Length -gt $limit){throw "$platform manifest is too large for the client."}
        $stream=$zip.CreateEntry("$platform.json").Open()
        try{$stream.Write($signed)}finally{$stream.Dispose()}
        $expected["$platform.json"]=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($signed))
    }finally{$key.Dispose()}
}
$homeWin="$env:USERPROFILE/.irlmmo-windows-signing"
if(![IO.Directory]::Exists($homeWin)){$homeWin="$Workspace/.irlmmo-windows-signing"}
$publicWin="$homeWin/WindowsRelease.public.pem"
if((Get-FileDigest $publicWin) -cne [IO.File]::ReadAllText("$desktop/ReleaseTool/WindowsRelease.sha256").Trim()){
    throw 'Windows verification key mismatch. Use the original build PC and account.'
}
$zip=[IO.Compression.ZipFile]::Open($pending,'Create')
try{
    Write-Output 'Signing Android and Windows with local keys'
    $af=@(Write-ContentPacks $zip $written $mobile $bundled)
    $wf=@(Write-ContentPacks $zip $written $windows $original -OverridesOnly)
    foreach($item in $rows){
        $files=if($item.Platform -eq 'Android'){$af}else{$wf}
        $row=$files|Where-Object {$_.name -ceq $item.Name}
        if($item.Platform -eq 'Windows' -and $item.Hash -ceq $item.Baseline -and !$row){continue}
        if($row.sha256 -cne $item.Hash -or $row.bytes -ne $item.Bytes){throw 'Reviewed inputs changed while packaging. Run preview again.'}
    }
    Write-SignedManifest android ([int]$play) $af AndroidContent "$Workspace/.irlmmo-android-signing" "$android/config/android-content-public.pem" ([Security.Cryptography.RSASignaturePadding]::Pkcs1) 16384
    Write-SignedManifest windows $build $wf WindowsRelease $homeWin $publicWin ([Security.Cryptography.RSASignaturePadding]::Pss) 14000
}finally{$zip.Dispose()}
Write-Output 'Checking both signed manifests and every transfer piece'
foreach($id in $written.Keys){$expected["packs/$id.irlpak"]=$id}
$zip=[IO.Compression.ZipFile]::OpenRead($pending)
try{
    foreach($part in $zip.Entries){
        $stream=$part.Open()
        try{$hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))}finally{$stream.Dispose()}
        if($hash -cne $expected[$part.FullName]){throw "Unexpected or damaged ZIP entry $($part.FullName)."}
        $expected.Remove($part.FullName)
    }
    if($expected.Count){throw 'Incomplete transfer ZIP.'}
}finally{$zip.Dispose()}
[IO.File]::Move($pending,"$Job/Both-$build-$play-$revision.zip")
Write-Output "Verified $($written.Count) unique pieces. Nothing was published."
