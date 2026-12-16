<#
.SYNOPSIS
  Makes a course folder: downloads its map, ground and trees for one box, writes course.json and checks it loads.

.DESCRIPTION
  Runs fetch-osm-course.ps1, fetch-elevation.ps1, fetch-horizon.ps1 and fetch-canopy.ps1 on the same box, all at
  once (their lines come mixed, each with its step's name in front), and puts the results in courses/<Id> at the top of the repository (not in git: they can be downloaded again). publish-courses.ps1 then
  makes them downloadable. Use find-course.ps1 to get the box. Making a course again raises its version, which is how
  players get offered the update. A course with a sea beside it then gets the coast as a surveyed line
  (CourseTool shore: NOAA's shoreline in the United States, OpenStreetMap's coastline elsewhere), kept in its
  horizon.cover.

  A club's two courses mapped as one (36 holes or more) are made as two: courses/<Id> plays the first 18 and
  courses/<Id>-2 the second, each with the whole map on the ground.

  A course is drawn as the part of the world it's in (its turf, the land around it, its light), worked out from where
  it is. -Region names another for the course on a boundary, or one known for looking unlike its surroundings:
  southeast, lowcountry, tropical, northeast, plains, mountain, desert, california, pacific-northwest, boreal, hawaii
  or links. A region set this way stays when the course is made again without it.

  The trees come from lidar: USGS 3DEP's, or NOAA's coastal lidar where 3DEP has none or only a much older survey; where
  the elevation service has only coarse data over the box, the ground comes from that lidar too (see fetch-canopy.ps1).
  Where no lidar covers the box, the trees are estimated from NOAA C-CAP's 1 m tree canopy where it has one, else
  from ESA WorldCover's 10 m tree cover. The
  buildings round the course come last (fetch-buildings.py, buildings.json): OpenStreetMap's footprints with their
  heights from the same lidar's building returns, and the buildings the lidar finds that OpenStreetMap doesn't map.

  Outside the United States the ground is the Copernicus 30 m model's (the lie of the land, without bunkers, mounds or
  the greens' contours), the land around is from it and ESA WorldCover, and the trees are estimated from WorldCover's
  tree cover, all picked by where the box is. -NoElevation -NoTrees makes a flat course anywhere, with trees planted
  at random that a ball passes through and no land around. Trees need Python and download several hundred
  MB of lidar; without them the course still plays, with planted trees (-NoTrees). The lidar is only needed to find the
  trees, so it's deleted once the course is made (-KeepLidar keeps it), and kept if the run fails, to save downloading
  it again on the next try.

  -PublicName publishes the course's shape under another name: the map keeps only what the game plays from, with no
  hole names, pond names or anything else identifying the club, and -Name is only used to find the course in the map.
  Choose -Id, -Place and -Description to match, as they're shown to players as they are.

.EXAMPLE
  ./tools/make-course.ps1 -Id deer-run -Name "Deer Run" -Place "Moulton, AL" -Bbox "-87.335,34.415,-87.298,34.442"
  ./tools/make-course.ps1 -Id st-andrews -Name "Old Course" -Place "St Andrews, Scotland" -Bbox "..."
  ./tools/make-course.ps1 -Id georgia-pines -Name "Augusta National Golf Club" -PublicName "Georgia Pines" -Bbox "..."
#>
param(
    [Parameter(Mandatory)][string]$Id,
    [Parameter(Mandatory)][string]$Name,        # as mapped: it picks out the course's outline in the map
    [Parameter(Mandatory)][string]$Bbox,        # west,south,east,north
    [string]$PublicName = "",                   # the name to publish it under, if not the mapped one
    [string]$Place = "",
    [string]$Description = "",
    [string]$Region = "",                       # only to overrule the one its place gives (see above)
    [string]$Out = "$PSScriptRoot/../courses",
    [switch]$NoElevation,
    [switch]$NoTrees,
    [switch]$KeepLidar
)
$ErrorActionPreference = "Stop"
$jobs = $null

if ($Id -notmatch '^[a-z0-9]+(-[a-z0-9]+)*$') { throw "-Id must be lower-case letters, digits and hyphens." }
$folder = Join-Path ([System.IO.Path]::GetFullPath($Out)) $Id
$lidar = Join-Path $env:LOCALAPPDATA "SquareRange\ept-cache\$Id"
New-Item -ItemType Directory -Force $folder | Out-Null

# Downloaded beside the course and only moved in once everything's worked, so a failed run leaves it as it was.
$work = Join-Path $folder ".new"
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
New-Item -ItemType Directory $work | Out-Null
$clock = [System.Diagnostics.Stopwatch]::StartNew()
try {
    # The map, the ground, the land around and the trees come from different servers and don't depend on each other,
    # so they're all fetched at once, each in a PowerShell of its own: the run takes as long as the slowest (the
    # trees' lidar) instead of all of them one after another. The course tool is built meanwhile.
    $fetch = [ordered]@{ map = @("fetch-osm-course.ps1", @{ Bbox = $Bbox; Out = "$work/map.osm" }) }
    if (-not $NoElevation) {
        $fetch["ground"] = @("fetch-elevation.ps1", @{ Bbox = $Bbox; Out = "$work/ground.dem" })
        $fetch["horizon"] = @("fetch-horizon.ps1", @{ Bbox = $Bbox; Out = $work })
    }
    if (-not $NoTrees) {
        # The lidar's ground is kept too (where the elevation service has only coarse data over the box), and where
        # no lidar covers the box the trees are estimated from NOAA C-CAP's 1 m canopy, or ESA WorldCover.
        $trees = @{ Bbox = $Bbox; Out = "$work/trees.csv.gz"; Cache = $lidar; CcapFallback = $true }
        if (-not $NoElevation) { $trees.GroundOut = "$work/ground-lidar.npz" }
        $fetch["trees"] = @("fetch-canopy.ps1", $trees)
    }
    $jobs = [ordered]@{}
    foreach ($step in $fetch.Keys) {
        $jobs[$step] = Start-Job -ArgumentList (Join-Path $PSScriptRoot $fetch[$step][0]), $fetch[$step][1] -ScriptBlock {
            param($script, $with)
            # (What a script says, as lines of text, so it can be shown as it comes with the step's name before it.)
            & $script @with 3>&1 6>&1 | ForEach-Object { "$_" }
        }
    }
    $jobs["tool"] = Start-Job -ArgumentList "$PSScriptRoot/../src/GrimesGolf.CourseTool" -ScriptBlock {
        param($project)
        dotnet build $project -v q --nologo 2>&1 | Select-Object -Last 3 | ForEach-Object { "$_" }
        if ($LASTEXITCODE -ne 0) { throw "The course tool didn't build." }
    }
    $failed = @{}
    $waiting = [System.Collections.ArrayList]@($jobs.Keys)
    while ($waiting.Count -gt 0) {
        Start-Sleep -Milliseconds 300
        foreach ($step in @($waiting)) {
            if (-not $waiting.Contains($step)) { continue }
            $job = $jobs[$step]
            $over = $job.State -notin @("NotStarted", "Running")
            foreach ($line in @(Receive-Job $job -ErrorAction SilentlyContinue)) { if ("$line".Trim()) { Write-Host "[$step] $line" } }
            if (-not $over) { continue }
            $waiting.Remove($step)
            if ($job.State -eq "Failed") {
                $failed[$step] = "$($job.ChildJobs[0].JobStateInfo.Reason.Message)"
                Write-Host "[$step] failed after $([int]$clock.Elapsed.TotalSeconds) s: $($failed[$step])"
                # Without the land around there's still a course; without anything else there isn't, so the rest stop here.
                if ($step -ne "horizon") {
                    foreach ($other in @($waiting)) { Stop-Job $jobs[$other] }
                    $waiting.Clear()
                }
            }
            else { Write-Host "[$step] done after $([int]$clock.Elapsed.TotalSeconds) s" }
        }
    }
    # The land around the course is for the view from it. The course plays the same without it, so a failure there isn't one.
    if ($failed.ContainsKey("horizon")) {
        Write-Warning "Couldn't fetch the land around the course ($($failed["horizon"])); it will have flat ground beyond it."
        Remove-Item "$work/horizon.dem", "$work/horizon.cover" -ErrorAction SilentlyContinue
        $failed.Remove("horizon")
    }
    if ($failed.Count -gt 0) { throw "Making the course stopped at '$(@($failed.Keys)[0])': $(@($failed.Values)[0]) $folder hasn't been changed." }

    # Where the elevation service had only coarse data (10 m, or 1/3 or 1/9 arc-second) over the box, the trees' lidar
    # kept its ground: it goes into ground.dem where it has ground returns, eased into the service's heights elsewhere.
    $lidarGround = $false
    if ((Test-Path "$work/ground-lidar.npz") -and (Test-Path "$work/ground.dem")) {
        $python = @("python", "python3", "py") | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
        & $python -I "$PSScriptRoot/fetch-canopy.py" "--merge-ground=$work/ground-lidar.npz" "--dem=$work/ground.dem"
        if ($LASTEXITCODE -ne 0) { throw "Couldn't put the lidar's ground into ground.dem, so $folder hasn't been changed." }
        $lidarGround = $true
    }
    Remove-Item "$work/ground-lidar.npz" -ErrorAction SilentlyContinue

    if ($PublicName) {
        dotnet run --no-build --project "$PSScriptRoot/../src/GrimesGolf.CourseTool" -- anonymize "$work/map.osm" $Name $PublicName
        if ($LASTEXITCODE -ne 0) { throw "Couldn't rename the course in its map, so $folder hasn't been changed." }
    }

    $manifest = Join-Path $folder "course.json"
    $version = if (Test-Path $manifest) { (Get-Content -Raw $manifest | ConvertFrom-Json).version + 1 } else { 1 }
    $shownName = if ($PublicName) { $PublicName } else { $Name }
    $entries = [ordered]@{ id = $Id; name = $shownName; place = $Place; description = $Description; version = $version }
    if (-not $Region -and (Test-Path $manifest)) { $Region = "$((Get-Content -Raw $manifest | ConvertFrom-Json).region)" }
    if ($Region) { $entries.region = $Region.ToLowerInvariant() }
    # (For the course tools only, so update-lidar.ps1 knows the ground has its lidar already; the game doesn't read it.)
    if ($lidarGround) { $entries.groundFrom = "lidar" }
    # The course's own scenery (stone bridges, flowers, named trees, props: see CourseLandmarks.cs) is hand-made, so it's kept in
    # tools/landmarks and put into the manifest each time the course is made.
    $landmarks = "$PSScriptRoot/landmarks/$Id.json"
    if (Test-Path $landmarks) { $entries.landmarks = Get-Content -Raw $landmarks | ConvertFrom-Json }
    # So are the corrections to a course's hole order and pars where its map is wrong (see HoleFixes.cs): kept in
    # tools/hole-fixes, by the course's id (a split course's other parts by theirs, put in after the split below).
    $holeFixes = "$PSScriptRoot/hole-fixes/$Id.json"
    if (Test-Path $holeFixes) { $entries.holeFixes = Get-Content -Raw $holeFixes | ConvertFrom-Json }
    [System.IO.File]::WriteAllText("$work/course.json", ($entries | ConvertTo-Json -Depth 8))

    # The scenery packs the course is drawn with (its trees) follow its region, which takes the map and the ground
    # to work out, so the course tool reads what was just written and says which they are. The app works them out
    # for itself each time it loads the course, so courses made before this need no making again; the list is for
    # versions of the app from before it did, which download only what a course lists.
    $scenery = @(dotnet run --no-build --project "$PSScriptRoot/../src/GrimesGolf.CourseTool" -- needs $work)
    if ($LASTEXITCODE -ne 0) { throw "Couldn't work out the course's scenery packs, so $folder hasn't been changed." }
    $entries.scenery = @($scenery | ForEach-Object { "$_".Trim() } | Where-Object { $_ -match '^[a-z0-9]+(-[a-z0-9]+)*@[0-9]+$' })
    [System.IO.File]::WriteAllText("$work/course.json", ($entries | ConvertTo-Json -Depth 8))

    # Which surveyed trees are conifers, from the land around (evergreen or deciduous forest) and each crown's shape, is
    # written into the trees file now, so the course plays from its own files: the app never decides it from the land
    # cover, which is only scenery. (Without the land around, the trees go by their shape, as they always did.)
    if ((Test-Path "$work/trees.csv.gz") -and (Test-Path "$work/horizon.cover")) {
        dotnet run --no-build --project "$PSScriptRoot/../src/GrimesGolf.CourseTool" -- trees-kind $work
        if ($LASTEXITCODE -ne 0) { throw "Couldn't mark which trees are conifers, so $folder hasn't been changed." }
    }

    # A map of two courses (36 holes) makes two: this folder plays the first 18, and the second goes in <Id>-2 beside it.
    dotnet run --no-build --project "$PSScriptRoot/../src/GrimesGolf.CourseTool" -- split $work ([System.IO.Path]::GetFullPath($Out)) --same-version
    if ($LASTEXITCODE -ne 0) { throw "Couldn't split the course's holes into its two courses, so $folder hasn't been changed." }
    Get-ChildItem ([System.IO.Path]::GetFullPath($Out)) -Directory | Where-Object { $_.Name -match "^$([regex]::Escape($Id))-[0-9]+$" } | ForEach-Object {
        $partFixes = "$PSScriptRoot/hole-fixes/$($_.Name).json"
        if (Test-Path $partFixes) {
            $partManifest = Join-Path $_.FullName "course.json"
            $partEntries = Get-Content -Raw $partManifest | ConvertFrom-Json
            $partEntries | Add-Member -Force -NotePropertyName holeFixes -NotePropertyValue (Get-Content -Raw $partFixes | ConvertFrom-Json)
            [System.IO.File]::WriteAllText($partManifest, ($partEntries | ConvertTo-Json -Depth 8))
        }
    }

    # A course with a sea beside it gets the coast as a surveyed line (NOAA's shoreline in the United States,
    # OpenStreetMap's coastline elsewhere), kept in horizon.cover: the sea's edge follows it, in play and drawn. Each of
    # a split course's parts gets its own, for its own ground. The course plays without it (the sea then follows the
    # 30 m land cover), so a failure here isn't one.
    if (Test-Path "$work/horizon.cover") {
        $parts = @($work) + @(Get-ChildItem ([System.IO.Path]::GetFullPath($Out)) -Directory |
            Where-Object { $_.Name -match "^$([regex]::Escape($Id))-[0-9]+$" } | ForEach-Object { $_.FullName })
        foreach ($part in $parts) {
            dotnet run --no-build --project "$PSScriptRoot/../src/GrimesGolf.CourseTool" -- shore $part
            if ($LASTEXITCODE -ne 0) { Write-Warning "Couldn't fetch the shoreline for $part; its sea will follow the land cover." }
        }
    }

    # The buildings round the course with their heights (buildings.json): OpenStreetMap's footprints, measured by the
    # trees' lidar (class 6, read from its cache), and the ones the lidar finds that OpenStreetMap lacks. Scenery only,
    # so a failure here isn't one (the course then has its map's buildings, their heights guessed).
    if (-not $NoElevation) {
        $python = @("python", "python3", "py") | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
        $parts = @($work) + @(Get-ChildItem ([System.IO.Path]::GetFullPath($Out)) -Directory |
            Where-Object { $_.Name -match "^$([regex]::Escape($Id))-[0-9]+$" } | ForEach-Object { $_.FullName })
        foreach ($part in $parts) {
            $arguments = @("-I", "$PSScriptRoot/fetch-buildings.py", "--course=$part", "--cache=$lidar")
            if ($NoTrees) { $arguments += "--no-lidar" }
            & $python @arguments
            if ($LASTEXITCODE -ne 0) { Write-Warning "Couldn't find the buildings for $part; it will have its map's, their heights guessed." }
        }
    }

    Write-Host ""
    dotnet run --no-build --project "$PSScriptRoot/../src/GrimesGolf.CourseTool" -- check $work
    if ($LASTEXITCODE -ne 0) { throw "The course didn't load, so $folder hasn't been changed." }

    Get-ChildItem $folder -File | Remove-Item
    Get-ChildItem $work -File | Move-Item -Destination $folder
    if (-not $KeepLidar -and (Test-Path $lidar)) { Remove-Item -Recurse -Force $lidar }
    Write-Host "`nMade $folder (version $version) in $([int]$clock.Elapsed.TotalSeconds) s."
}
finally {
    Get-Job | Where-Object { $jobs -and $jobs.Values -contains $_ } | Remove-Job -Force
    if (Test-Path $work) { Remove-Item -Recurse -Force $work }
}
