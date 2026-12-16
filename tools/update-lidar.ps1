<#
.SYNOPSIS
  Gives courses already made the lidar make-course.ps1 now finds: trees for those without, the lidar's ground for
  those whose elevation is coarse.

.DESCRIPTION
  For each course in the folder (or those -Only names), reads its box from its ground.dem and:

  - if it has no trees.csv.gz, finds its trees with fetch-canopy.py: from USGS 3DEP lidar (the survey names the USGS
    bucket gives many sets differently, which fetch-canopy.py now finds), NOAA's coastal lidar where 3DEP has none or
    only a much older survey, or estimated from NOAA C-CAP's 1 m tree canopy or ESA WorldCover's 10 m tree cover where no lidar covers it (-NoCcap leaves
    those without);
  - if the 3DEP elevation service has only coarse data over its box (cells over 3 world units at most points), puts
    the lidar's ground into its ground.dem where the lidar has ground returns (a course with trees keeps them: the
    lidar is read only for its ground).

  A course changed this way has its files backed up first to -Backup (a folder per course: course.json, ground.dem and
  trees.csv.gz as they were), gets its conifers marked (CourseTool trees-kind) and its version raised, so players are
  offered the update, and is checked to load (CourseTool check); one that doesn't is put back as it was. Each course's
  fingerprint before and after, and what was done, are added to <Backup>\runs.csv. Changing a course's ground or trees
  changes its fingerprint, so players online need the same version. A course given new trees also gets its buildings
  again from the same survey (fetch-buildings.py; update-buildings.ps1 does only that, for every course).

  The lidar is cached in -Cache, a folder per survey. Only the last course's survey is kept as the run goes on, so
  courses next to each other by name (a club's two courses, Pinehurst's) read it once, and the rest is deleted at the
  end; -KeepLidar keeps it all. -List only says what would be done.

.EXAMPLE
  ./tools/update-lidar.ps1 -List
  ./tools/update-lidar.ps1 -Only ocean-course-at-hokuala,mid-pines
  ./tools/update-lidar.ps1 -Backup D:\course-backups\lidar
#>
param(
    [string]$Courses = "",
    [string[]]$Only = @(),
    [string]$Backup = "",
    [string]$Cache = "",
    [switch]$NoCcap,
    [switch]$KeepLidar,
    [switch]$List
)
$ErrorActionPreference = "Stop"
if (-not $Courses) { $Courses = Join-Path $PSScriptRoot "../courses" }
$Courses = [System.IO.Path]::GetFullPath($Courses)
if (-not $Backup) { $Backup = Join-Path $env:LOCALAPPDATA "SquareRange\course-backups\lidar-$(Get-Date -Format yyyyMMdd-HHmmss)" }
$Backup = [System.IO.Path]::GetFullPath($Backup)
if (-not $Cache) { $Cache = Join-Path $env:LOCALAPPDATA "SquareRange\ept-cache\update-lidar" }
$Cache = [System.IO.Path]::GetFullPath($Cache)
$python = @("python", "python3", "py") | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
if (-not $python) { throw "Python 3 is needed (https://www.python.org/downloads/)." }
$canopy = Join-Path $PSScriptRoot "fetch-canopy.py"
$buildings = Join-Path $PSScriptRoot "fetch-buildings.py"
$tool = Join-Path $PSScriptRoot "../src/GrimesGolf.CourseTool"
$env:PYTHONIOENCODING = "utf-8"

# (Run with powershell -File, "a,b" arrives as one string, not two.)
$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$folders = @(Get-ChildItem $Courses -Directory | Where-Object { -not $_.Name.StartsWith('.') } |
    Where-Object { $Only.Count -eq 0 -or $Only -contains $_.Name } | Sort-Object Name)
if (-not $List) {
    dotnet build $tool -v q --nologo | Select-Object -Last 2 | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw "The course tool didn't build." }
    New-Item -ItemType Directory -Force $Backup | Out-Null
}
$runs = Join-Path $Backup "runs.csv"

# (Windows PowerShell turns a native program's error output into an exception under "Stop", so it's relaxed round them.)
function Run-Python([string[]]$arguments, [string]$Script = $canopy) {
    $ErrorActionPreference = "Continue"
    $out = @(& $python -I $Script @arguments 2>&1 | ForEach-Object { "$_" })
    [pscustomobject]@{ Ok = $LASTEXITCODE -eq 0; Lines = $out }
}

function Fingerprint([string]$folder) {
    $ErrorActionPreference = "Continue"
    $out = @(dotnet run --no-build --project $tool -- check $folder 2>&1 | ForEach-Object { "$_" })
    $line = $out | Where-Object { $_ -match 'Fingerprint: (\S+)' } | Select-Object -First 1
    if ($LASTEXITCODE -ne 0 -or -not $line) { return $null }
    [void]($line -match 'Fingerprint: (\S+)')
    $Matches[1]
}

function Log($id, $result, $before, $after, $what) {
    if ($List) { return }
    [pscustomobject]@{ When = (Get-Date -Format s); Id = $id; Result = $result; Before = $before; After = $after; What = $what } |
        Export-Csv -LiteralPath $runs -Append -NoTypeInformation -Encoding utf8
}

$n = 0
foreach ($dir in $folders) {
    $n++
    $id = $dir.Name
    $folder = $dir.FullName
    $dem = Join-Path $folder "ground.dem"
    $trees = Join-Path $folder "trees.csv.gz"
    if (-not (Test-Path $dem) -or -not (Test-Path (Join-Path $folder "course.json"))) { continue }
    $bbox = (Run-Python @("--print-bbox=$dem")).Lines | Select-Object -Last 1
    $needTrees = -not (Test-Path $trees)
    # (A course whose ground has its lidar already says so in its manifest: see below.)
    $coarse = $false
    if ("$((Get-Content -Raw (Join-Path $folder 'course.json') | ConvertFrom-Json).groundFrom)" -ne "lidar") {
        $check = Run-Python @("--bbox=$bbox", "--check-dem")
        $coarse = $check.Ok -and ($check.Lines[-1] -like "coarse*")
    }
    if (-not $needTrees -and -not $coarse) { continue }
    $why = @($(if ($needTrees) { "no trees" }), $(if ($coarse) { "coarse elevation ($($check.Lines[-1]))" }) | Where-Object { $_ }) -join ", "
    Write-Host "[$n/$($folders.Count)] $id`: $why"
    if ($List) {
        $listed = Run-Python @("--bbox=$bbox", "--list")
        $listed.Lines | Where-Object { $_ -match '^Survey|^No |^None ' } | ForEach-Object { Write-Host "    $_" }
        continue
    }

    $work = Join-Path $Cache ".work-$id"
    if (Test-Path $work) { Remove-Item -Recurse -Force $work }
    New-Item -ItemType Directory -Force $work | Out-Null
    $arguments = @("--bbox=$bbox", "--out=$work/trees.csv.gz", "--cache=$Cache", "--ground-out=$work/ground-lidar.npz")
    if ($needTrees -and -not $NoCcap) { $arguments += "--ccap-fallback" }
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $fetched = Run-Python $arguments
    $fetched.Lines | Where-Object { $_ -match '^(Survey|Elevation service|Ground from|[0-9,]+ (estimated )?trees|No |None |  C-CAP)' } |
        ForEach-Object { Write-Host "    $_" }
    $newTrees = $needTrees -and (Test-Path "$work/trees.csv.gz")
    $newGround = $coarse -and (Test-Path "$work/ground-lidar.npz")
    if (-not $fetched.Ok -or (-not $newTrees -and -not $newGround)) {
        $reason = ($fetched.Lines | Select-Object -Last 1)
        Write-Host "    skipped: $reason"
        Log $id "skipped" "" "" "$why; $reason"
        Remove-Item -Recurse -Force $work
        continue
    }

    $before = Fingerprint $folder
    $saved = Join-Path $Backup $id
    New-Item -ItemType Directory -Force $saved | Out-Null
    foreach ($file in @("course.json", "ground.dem", "trees.csv.gz")) {
        if (Test-Path (Join-Path $folder $file)) { Copy-Item (Join-Path $folder $file) $saved }
    }
    $done = @()
    try {
        if ($newTrees) {
            Copy-Item "$work/trees.csv.gz" $trees
            # (The last survey named is the one used: one found without ground returns is followed by the next.)
            $source = @($fetched.Lines | Where-Object { $_ -match '^[0-9,]+ estimated trees' }) +
                @($fetched.Lines | Where-Object { $_ -match '^Survey: ' } | Select-Object -Last 1) | Select-Object -First 1
            $done += "trees: " + ($source -replace '^Survey: ', '')
            if (Test-Path (Join-Path $folder "horizon.cover")) {
                dotnet run --no-build --project $tool -- trees-kind $folder | Out-Null
                if ($LASTEXITCODE -ne 0) { throw "couldn't mark which trees are conifers" }
            }
        }
        if ($newGround) {
            $merged = Run-Python @("--merge-ground=$work/ground-lidar.npz", "--dem=$dem")
            if (-not $merged.Ok) { throw "couldn't merge the ground: $($merged.Lines[-1])" }
            $done += "ground: " + ($merged.Lines[-1] -replace ' -> .*$', '')
        }
        $manifest = Join-Path $folder "course.json"
        $entries = Get-Content -Raw $manifest | ConvertFrom-Json
        $entries.version = [int]$entries.version + 1
        # (For the course tools only, so the ground isn't redone on the next run; the game doesn't read it.)
        if ($newGround) { $entries | Add-Member -NotePropertyName groundFrom -NotePropertyValue "lidar" -Force }
        [System.IO.File]::WriteAllText($manifest, ($entries | ConvertTo-Json -Depth 8))
        $after = Fingerprint $folder
        if (-not $after) { throw "the course didn't load afterwards" }
        # (Trees the game drops at load, all of them beyond the course's edge where a survey only clips the box, change
        # nothing, so the course is left as it was rather than offered as an update.)
        if ($after -eq $before) {
            foreach ($file in @("course.json", "ground.dem", "trees.csv.gz")) {
                if (Test-Path (Join-Path $saved $file)) { Copy-Item (Join-Path $saved $file) $folder -Force }
                elseif (Test-Path (Join-Path $folder $file)) { Remove-Item (Join-Path $folder $file) }
            }
            Write-Host "    left as it was: the game would load the same course ($($done -join '; '))"
            Log $id "unchanged" $before $after "$why; $($done -join '; '); nothing the game keeps changed"
            continue
        }
        # The buildings come from the same survey, while it's cached (scenery only: they change no fingerprint).
        if ($newTrees) {
            if (Test-Path (Join-Path $folder "buildings.json")) { Copy-Item (Join-Path $folder "buildings.json") $saved }
            $built = Run-Python @("--course=$folder", "--cache=$Cache") -Script $buildings
            $done += $(if ($built.Ok) { "buildings: " + ($built.Lines[-1] -replace ' -> .*$', '') } else { "buildings: failed ($($built.Lines[-1]))" })
        }
        Write-Host "    done in $([int]$clock.Elapsed.TotalSeconds) s: $($done -join '; ') (version $($entries.version))"
        Log $id "changed" $before $after (($done -join "; "))
    }
    catch {
        Write-Warning "    $id put back as it was: $($_.Exception.Message)"
        foreach ($file in @("course.json", "ground.dem", "trees.csv.gz")) {
            if (Test-Path (Join-Path $saved $file)) { Copy-Item (Join-Path $saved $file) $folder -Force }
            elseif (Test-Path (Join-Path $folder $file)) { Remove-Item (Join-Path $folder $file) }
        }
        Log $id "failed" $before "" "$why; $($_.Exception.Message)"
    }
    finally {
        if (Test-Path $work) { Remove-Item -Recurse -Force $work }
        # Only the survey just read is kept (the next course, by name, is often beside it): a few courses' lidar
        # would fill a small disk.
        if (-not $KeepLidar) {
            Get-ChildItem $Cache -Directory | Sort-Object LastWriteTime -Descending | Select-Object -Skip 1 |
                ForEach-Object { Remove-Item -Recurse -Force $_.FullName }
        }
    }
}
if (-not $KeepLidar -and -not $List -and (Test-Path $Cache)) { Remove-Item -Recurse -Force $Cache }
if (-not $List) { Write-Host "`nBackups and runs.csv in $Backup" }
