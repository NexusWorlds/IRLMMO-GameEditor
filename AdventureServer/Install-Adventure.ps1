#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',[switch]$Apply)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
$endpoint=Join-Path $root 'server\IRLMMO.Api\Endpoints'
$utf8=New-Object Text.UTF8Encoding($false)
$anchors=Get-Content (Join-Path $PSScriptRoot Edits.json) -Encoding UTF8 -Raw|ConvertFrom-Json
$hashes=Get-Content (Join-Path $PSScriptRoot Baseline.json) -Encoding UTF8 -Raw|ConvertFrom-Json
$edits=@{}
$sha=[Security.Cryptography.SHA256]::Create()
foreach($set in ($anchors|Group-Object file)){
    $name=$set.Name
    if($name -notmatch '^[a-zA-Z]+$'){throw 'Invalid endpoint name'}
    $path=Join-Path $endpoint "$name.cs"
    $original=[IO.File]::ReadAllText($path)
    $text=$original.Replace("`r","")
    $actual=[BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($text.TrimEnd()))).Replace('-','')
    if($actual -ne $hashes.$name){throw "Different revision of $name.cs. Review the change on the server PC before applying."}
    foreach($change in $set.Group){
        $before=[string]$change.before
        if($text.IndexOf($before,[StringComparison]::Ordinal) -lt 0 -or $text.IndexOf($before,[StringComparison]::Ordinal) -ne $text.LastIndexOf($before,[StringComparison]::Ordinal)){throw "Missing or ambiguous change in $name.cs"}
        $text=$text.Replace($before,[string]$change.after)
    }
    if($original.Contains("`r`n")){$text=$text.Replace("`n","`r`n")}
    $edits[$path]=$text
}
foreach($file in 'AdventureSeats.cs','AdventureTravel.cs'){
    $path=Join-Path $endpoint $file
    if(Test-Path -LiteralPath $path){throw "$file already exists. Review installed changes first."}
    $edits[$path]=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $file))
}
foreach($path in $edits.Keys){
    $source=$edits[$path].Replace("`r","")
    if($source.Split("`n").Length -gt 700 -or $utf8.GetByteCount($source) -gt 50000){throw "Source size exceeded for $path"}
}
if(!$Apply){Write-Host "Checked $($edits.Count) files. No writes. Use -Apply on the server PC to update source only.";return}
$backup=Join-Path (Split-Path $root -Parent) ("AdventureBackup-"+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($backup)
$written=@()
try{
    foreach($path in $edits.Keys){
        if([IO.File]::Exists($path)){[IO.File]::Copy($path,(Join-Path $backup ([IO.Path]::GetFileName($path))))}
        $written+=$path
        [IO.File]::WriteAllText($path,$edits[$path],$utf8)
        if([IO.File]::ReadAllText($path) -cne $edits[$path]){throw "Verification failed in $path"}
    }
}catch{
    foreach($path in $written){
        $copy=Join-Path $backup ([IO.Path]::GetFileName($path))
        if([IO.File]::Exists($copy)){[IO.File]::Copy($copy,$path,$true)}
        elseif([IO.Path]::GetFileName($path) -in 'AdventureSeats.cs','AdventureTravel.cs'){Remove-Item -LiteralPath $path}
    }
    throw
}
Write-Host "Updated source only. Backups at $backup. Build and test before deployment."
