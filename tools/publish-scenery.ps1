<#
.SYNOPSIS
  Builds the scenery packs (tree models and other big files the game downloads), and with -Upload puts them on the
  "courses" GitHub release beside the courses.

.DESCRIPTION
  A scenery pack is a Godot resource pack (.pck): the files of some folders of the game's project (tools/scenery/packs.json
  says which), brought in by Godot and compressed for the graphics card, so the game can load them as if they had come
  with it. For each pack this copies those folders into a small project of their own (tools/scenery, staged in
  dist/scenery-build), has Godot import and export them, and writes the pack plus catalog.json to dist/scenery.
  Without -Upload that's all it does, so the result can be tried first with a local web server and the app's --catalog
  switch (see docs/development.md).

  -Upload adds to what's already published: it reads the live catalog, keeps every course and every other pack on it,
  and uploads a pack only if its version is higher than the live one (raise "version" in tools/scenery/packs.json to
  publish a pack again). Packs nothing lists any more are deleted from the release once the new list is up.

  A pack's files are where the game looks for them: each tree pack in a folder of its own, scenery/trees/<pack>. The
  one exception is the first pack, trees-southeast, which packs.json puts in scenery/trees itself ("to"), where it was
  before packs had folders: versions of the app from before then look nowhere else, and newer ones look in both.

  The folders must be there first: build the trees with tools/trees/build.ps1. Needs Godot on the PATH and, for
  -Upload, the GitHub CLI (gh), signed in.

.EXAMPLE
  ./tools/publish-scenery.ps1
  ./tools/publish-scenery.ps1 -Pack trees-southeast -Upload
#>
param(
    [string]$Out = "$PSScriptRoot/../dist/scenery",
    [string]$Pack = "",                              # ids to build, comma separated (default: all in packs.json)
    [string]$Platform = "desktop",                   # an export preset of tools/scenery (Windows, Linux and macOS share "desktop")
    [switch]$Upload
)
$ErrorActionPreference = "Stop"

$root = (Resolve-Path "$PSScriptRoot/..").Path
$game = "$root/src/GrimesGolf.Godot"
$godot = (Get-Command godot -ErrorAction SilentlyContinue).Source
if (-not $godot) { throw "Godot wasn't found on the PATH." }
if ($Upload -and -not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "-Upload needs the GitHub CLI: https://cli.github.com" }

$packs = Get-Content "$PSScriptRoot/scenery/packs.json" -Raw | ConvertFrom-Json
$ids = @($packs.PSObject.Properties | Where-Object { $_.Name -notlike "_*" } | ForEach-Object { $_.Name })
if ($Pack) {
    $asked = @($Pack -split "," | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    foreach ($id in $asked) { if ($ids -notcontains $id) { throw "There's no pack '$id' in tools/scenery/packs.json." } }
    $ids = $asked
}

if (Test-Path $Out) { Remove-Item -Recurse -Force $Out }
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$stageRoot = "$root/dist/scenery-build"

function ReleaseAssets {
    $names = gh release view courses --json assets --jq ".assets[].name"
    if ($LASTEXITCODE -ne 0) { throw "Couldn't read the courses release. Nothing was uploaded." }
    @($names)
}

# The live list decides what's kept, so if there is one and it can't be read, stop: guessing could drop courses.
$live = "none"
$temp = Join-Path ([System.IO.Path]::GetTempPath()) "grimes-live-catalog-$PID"
try {
    if ($Upload) {
        $ErrorActionPreference = "Continue"
        gh release view courses *> $null
        $exists = $LASTEXITCODE -eq 0
        $ErrorActionPreference = "Stop"
        if (-not $exists) { throw "There's no courses release yet: publish the courses first (tools/publish-courses.ps1 -Upload)." }
        if ((ReleaseAssets) -contains "catalog.json") {
            New-Item -ItemType Directory -Force $temp | Out-Null
            gh release download courses --pattern catalog.json --dir $temp --clobber
            if ($LASTEXITCODE -ne 0) { throw "Couldn't read the live course list. Nothing was uploaded." }
            $live = Join-Path $temp "catalog.json"
        }
    }

    foreach ($id in $ids) {
        $spec = $packs.$id
        $stage = "$stageRoot/$id"
        if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
        New-Item -ItemType Directory -Force $stage | Out-Null
        Copy-Item "$PSScriptRoot/scenery/project.godot", "$PSScriptRoot/scenery/export_presets.cfg" $stage
        foreach ($entry in $spec.folders) {
            # (A folder by itself goes in the pack where it is in the game; { from, to } puts it somewhere else.)
            $folder = if ($entry -is [string]) { $entry } else { $entry.from }
            $inPack = if ($entry -is [string]) { $entry } else { $entry.to }
            $from = Join-Path $game $folder
            if (-not (Test-Path $from)) { throw "$id needs $folder, which isn't in the game's project (the trees are built by tools/trees/build.ps1)." }
            $to = Join-Path $stage $inPack
            New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
            Copy-Item $from $to -Recurse
            # Folders Godot is told to skip (work files) don't go in the pack.
            $skipped = @(Get-ChildItem $to -Recurse -Force -Filter ".gdignore" | ForEach-Object { $_.DirectoryName })
            foreach ($dir in $skipped) { if (Test-Path $dir) { Remove-Item -Recurse -Force $dir } }
        }

        Write-Host "Building $id version $($spec.version) for $Platform"
        & $godot --headless --path $stage --import | Out-Null
        $built = "$stageRoot/$id.pck"
        if (Test-Path $built) { Remove-Item $built }
        & $godot --headless --path $stage --export-pack $Platform $built | Out-Null
        if (-not (Test-Path $built)) { throw "Godot didn't make the pack for $id (is '$Platform' a preset in tools/scenery/export_presets.cfg?)." }

        # Each pack is merged into the list the one before left, so several packs end up on the one list.
        dotnet run --project "$root/src/GrimesGolf.CourseTool" -v q -- scenery $Out $live $id $spec.version $Platform $built
        if ($LASTEXITCODE -ne 0) { throw "Nothing was uploaded." }
        $live = "$Out/catalog.json"
        Remove-Item $built
    }
}
finally {
    if (Test-Path $temp) { Remove-Item -Recurse -Force $temp }
}
Write-Host "Ready in $Out"
if (-not $Upload) { return }

# The packs first: a new catalog must never list one that isn't up yet.
$files = @(Get-ChildItem "$Out/*.pck")
if ($files) {
    gh release upload courses $files.FullName --clobber
    if ($LASTEXITCODE -ne 0) { throw "Couldn't upload the packs; the catalog wasn't changed." }
}
gh release upload courses "$Out/catalog.json" --clobber
if ($LASTEXITCODE -ne 0) { throw "The packs are up but the catalog isn't." }

# Only now is nothing pointing at the old packs.
$listed = (Get-Content -Raw "$Out/catalog.json" | ConvertFrom-Json).scenery | ForEach-Object { $_.file }
foreach ($asset in (ReleaseAssets) | Where-Object { $_ -like "*.pck" -and $listed -notcontains $_ }) {
    gh release delete-asset courses $asset --yes
    if ($LASTEXITCODE -ne 0) { Write-Warning "Couldn't delete $asset from the release; it's no longer listed, so it's harmless." }
    else { Write-Host "Deleted $asset (no longer listed)." }
}
Write-Host "Published."
