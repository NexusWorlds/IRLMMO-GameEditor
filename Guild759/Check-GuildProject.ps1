#Requires -Version 5.1
[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',[string]$Archive)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression
if ($Archive) {
    $data=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Archive).Path)
    $now=[DateTimeOffset]::UtcNow
    Write-Host 'Local export only. Server publication was not checked.'
} else {
    Push-Location -LiteralPath (Join-Path $ServerRoot 'deploy')
    try {
        $sql=@"
BEGIN TRANSACTION READ ONLY;
SELECT extract(epoch from clock_timestamp())::bigint::text || '|' || revision || '|' ||
       replace(encode(archive,'base64'),chr(10),'')
FROM authored_season_current WHERE id='frostlight';
COMMIT;
"@
        $lines=$sql | docker compose exec -T postgres-postgis sh -ec 'exec psql -X -qAt -v ON_ERROR_STOP=1 -U $POSTGRES_USER -d $POSTGRES_DB'
        if($LASTEXITCODE -ne 0){throw 'Unable to read Frostlight from the GameServer database.'}
        $raw=($lines -join '').Trim()
        if(!$raw){Write-Host 'No Frostlight publication is stored on this server.';return}
        $fields=$raw.Split('|')
        if($fields.Length -ne 3){throw 'Unexpected database response. Nothing was changed.'}
        $now=[DateTimeOffset]::FromUnixTimeSeconds([long]$fields[0])
        $data=[Convert]::FromBase64String($fields[2])
        $hash=[Security.Cryptography.SHA256]::Create()
        try{$revision=[BitConverter]::ToString($hash.ComputeHash($data)).Replace('-','')}finally{$hash.Dispose()}
        if($revision -ne $fields[1]){throw 'Stored revision and archive disagree.'}
        Write-Host "Verified stored publication $($revision.Substring(0,12))"
    }finally{Pop-Location}
}
$stream=[IO.MemoryStream]::new($data,$false)
try {
    $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read)
    try {
        $entry=$zip.GetEntry('definition.json')
        if(!$entry -or $entry.Length -gt 65536){throw 'The archive has no valid definition.json.'}
        $reader=[IO.StreamReader]::new($entry.Open())
        try{$doc=$reader.ReadToEnd() | ConvertFrom-Json}finally{$reader.Dispose()}
    }finally{$zip.Dispose()}
}finally{$stream.Dispose()}
function Get-CalendarDate($value) {
    if($null -eq $value){return $null}
    if($value -is [datetime]){return [DateTimeOffset]::new($value.ToUniversalTime())}
    return [DateTimeOffset]::Parse($value,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::AssumeUniversal)
}
$start=Get-CalendarDate $doc.startsUtc
$end=Get-CalendarDate $doc.endsUtc
$guild=$doc.guildProject
Write-Host ("UTC now {0:u}  Start {1:u}  End {2:u}" -f $now,$start,$end)
Write-Host "Festival enabled $($doc.enabled)   Staff only $($doc.staffOnly)"
if($null -eq $guild){ Write-Host 'The publication has no Guild project. In Seasonal Events, sync the current season, add Great Guild Snowman on the Guild project tab and publish.' }
else{Write-Host "Guild project $($guild.title)   ID $($guild.key)   Edition $($guild.edition)   Temporary courtyard $($guild.temporaryCourt)"}
if(!$doc.enabled){Write-Host 'The festival is disabled.'}
elseif($start -and $now -lt $start){Write-Host 'The festival has not started yet.'}
elseif($end -and $now -ge $end){Write-Host 'The festival has ended.'}
elseif($guild -and $doc.staffOnly){Write-Host 'Schedule open for staff. The game session must have MFA, an eligible staff role and Dungeon Testing access.'}
elseif($guild){Write-Host 'The stored guild project is open to all guilds. Check that the running API loaded this revision.'}
