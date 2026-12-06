<#
.SYNOPSIS
  Runs an Overpass server of your own, in Docker, holding the golf courses of a region, for find-course.ps1.

.DESCRIPTION
  The public Overpass servers are often too busy to answer. This downloads a region's OpenStreetMap extract from
  Geofabrik (the United States by default: 11.5 GB, about an hour), keeps only golf courses and golf features (a few
  hundred MB), loads that into the wiktorn/overpass-api image and leaves it serving on localhost. It comes back by
  itself when Docker starts.

  The data is a snapshot: run it again with -Refresh to download the region again and rebuild, which takes as long as
  the first time. Without -Refresh it rebuilds from the file it already has. Courses outside the region aren't in it:
  for those, run find-course.ps1 without -Server.

  Needs Docker Desktop, running. The files go in -DataDir, the database in the Docker volume grimesgolf-overpass-db.

.EXAMPLE
  ./tools/overpass-local.ps1
  ./tools/find-course.ps1 "Deer Run" -Server http://localhost:12345/api/interpreter
  ./tools/overpass-local.ps1 -Refresh                              # newer map data
  ./tools/overpass-local.ps1 -Region north-america/us/alabama      # one state: a minute instead of an hour
  ./tools/overpass-local.ps1 -Remove                               # stop the server and delete its database
#>
param(
    [string]$Region = "north-america/us",       # a Geofabrik region's folder, as in download.geofabrik.de/<folder>/<name>-latest.osm.pbf
    [string]$DataDir = "$env:LOCALAPPDATA\GrimesGolf\overpass",
    [int]$Port = 12345,
    [switch]$Refresh,
    [switch]$Remove
)
$ErrorActionPreference = "Stop"

$image = "wiktorn/overpass-api"
$container = "grimesgolf-overpass"
$volume = "grimesgolf-overpass-db"
$url = "http://localhost:$Port/api/interpreter"

# Windows PowerShell turns a program's stderr (docker's and curl's progress) into errors whenever output is redirected,
# and "Stop" would throw on the first one, so programs run with "Continue" and their exit code says whether they failed.
# The program's arguments come as one array, so ones like -e can't be taken for this function's own parameters.
function Invoke-Program([string]$Exe, [string]$Failure, [object[]]$Arguments) {
    $ErrorActionPreference = "Continue"
    & $Exe @Arguments
    if ($LASTEXITCODE) { throw "$Failure (exit code $LASTEXITCODE)." }
}
function Run-Docker { Invoke-Program docker "docker $($args[0]) failed" $args }
function Test-Docker {
    $ErrorActionPreference = "Continue"
    & docker @args 2>&1 | Out-Null
    return -not $LASTEXITCODE
}
function Remove-Server {
    # Both may be missing; that's fine.
    [void](Test-Docker rm -f $container)
    [void](Test-Docker volume rm $volume)
}

if (-not (Test-Docker info)) { throw "Docker isn't running. Start Docker Desktop and try again." }

if ($Remove) {
    Remove-Server
    Write-Host "Removed the server and its database. The downloaded files are still in $DataDir."
    return
}

New-Item -ItemType Directory -Force $DataDir | Out-Null
$name = ($Region -split '/')[-1]
$pbf = Join-Path $DataDir "$name-latest.osm.pbf"

# 1. The region's extract, checked against Geofabrik's checksum. It downloads to .part first, so a broken download
#    is never mistaken for a whole one, and curl resumes the .part if it's run again.
if ($Refresh -or -not (Test-Path $pbf)) {
    # Geofabrik redirects the file itself to plain http, so what makes it trustworthy is the checksum, which comes
    # over https only.
    $source = "https://download.geofabrik.de/$Region/$name-latest.osm.pbf"
    $expected = ((Invoke-Program curl.exe "Couldn't get the checksum from $source.md5" @("-fsSL", "--proto-redir", "=https", "$source.md5")) -split '\s+')[0]
    if ($expected -notmatch '^[0-9a-f]{32}$') { throw "Couldn't get the checksum from $source.md5." }
    Write-Host "Downloading $source ..."
    Invoke-Program curl.exe "The download failed; run again to resume it" @("-fSL", "-C", "-", "-o", "$pbf.part", $source)
    Write-Host "Checking it ..."
    $actual = (Get-FileHash "$pbf.part" -Algorithm MD5).Hash.ToLowerInvariant()
    if ($actual -ne $expected) {
        Remove-Item "$pbf.part"
        throw "The download is damaged (MD5 $actual, expected $expected) and was deleted. Run again."
    }
    Move-Item -Force "$pbf.part" $pbf
}
Write-Host ("{0}: {1:N1} GB, from {2:d}" -f (Split-Path $pbf -Leaf), ((Get-Item $pbf).Length / 1GB), (Get-Item $pbf).LastWriteTime)

# 2. Only golf: golf courses and anything tagged golf=*, with the points and members they're made of. find-course.ps1
#    asks for nothing else. The Overpass import reads .osm.bz2, not .pbf.
Write-Host "Keeping only the golf ..."
$leaf = Split-Path $pbf -Leaf
Run-Docker run --rm -v "${DataDir}:/data" --entrypoint sh $image -c (
    "osmium tags-filter --overwrite -o /data/golf.osm.pbf /data/$leaf nwr/leisure=golf_course nwr/golf && " +
    "osmium cat --overwrite -o /data/golf.osm.bz2 /data/golf.osm.pbf")

# 3. A new database from it. The image exits after building one, and a container keeps the environment it was made
#    with, so the server is a second container on the same volume.
Write-Host "Building the database ..."
Remove-Server
$common = @("-v", "${volume}:/db", "-e", "OVERPASS_MODE=init", "-e", "OVERPASS_META=no", "-e", "OVERPASS_USE_AREAS=false")
Run-Docker run --rm -v "${DataDir}:/data" @common -e OVERPASS_PLANET_URL=file:///data/golf.osm.bz2 -e OVERPASS_STOP_AFTER_INIT=true $image
Remove-Item (Join-Path $DataDir "golf.osm.bz2")
Run-Docker run -d --name $container --restart unless-stopped -p "127.0.0.1:${Port}:80" @common -e OVERPASS_STOP_AFTER_INIT=false $image | Out-Null

# 4. Wait until it answers.
$probe = '[out:json];way[leisure=golf_course];out ids 1;'
for ($t = 0; $t -lt 120; $t += 2) {
    try { if ((Invoke-RestMethod $url -Method Post -Body @{ data = $probe } -TimeoutSec 10).elements) { break } } catch { }
    Start-Sleep -Seconds 2
}
if ($t -ge 120) { throw "The server didn't answer at $url. See: docker logs $container" }
Write-Host ""
Write-Host "Overpass is serving the golf of $Region at $url"
Write-Host "  ./tools/find-course.ps1 `"Course name`" -Server $url"
Write-Host "  or, for this session: `$env:OVERPASS_URL = `"$url`""
