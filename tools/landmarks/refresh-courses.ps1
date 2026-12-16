<#
.SYNOPSIS
  Puts each tools/landmarks/<id>.json into the course.json of the course with that id in courses/, without making
  the course again.

.DESCRIPTION
  make-course.ps1 carries a course's landmarks file into its course.json each time the course is made; this does only
  that step, for the courses already made on this PC (a development run reads tools/landmarks itself, so it's needed
  only for what's published and for the release build). A course whose landmarks change has its version raised, as
  making it again would, so publish-courses.ps1 offers players the update (landmarks that move trees change how it
  plays). Courses with no file, or whose course.json already has what the file says, are left as they are.

.EXAMPLE
  ./tools/landmarks/refresh-courses.ps1
  ./tools/landmarks/refresh-courses.ps1 -Only harbour-town-golf-links, tpc-sawgrass
#>
param(
    [string[]]$Only = @(),
    [string]$Courses = "$PSScriptRoot/../../courses"
)
$ErrorActionPreference = "Stop"

foreach ($file in Get-ChildItem "$PSScriptRoot/*.json") {
    $id = $file.BaseName
    if ($Only.Count -gt 0 -and $Only -notcontains $id) { continue }
    $manifest = Join-Path $Courses "$id/course.json"
    if (-not (Test-Path $manifest)) { Write-Host "$id`: not in $Courses, skipped."; continue }
    $entries = Get-Content -Raw $manifest | ConvertFrom-Json
    $marks = Get-Content -Raw $file.FullName | ConvertFrom-Json
    # (Compared as the same JSON, whatever the spacing.)
    $old = if ($entries.PSObject.Properties.Name -contains "landmarks") { $entries.landmarks | ConvertTo-Json -Depth 8 -Compress } else { "" }
    $new = $marks | ConvertTo-Json -Depth 8 -Compress
    if ($old -eq $new) { Write-Host "$id`: up to date."; continue }
    $entries | Add-Member -NotePropertyName landmarks -NotePropertyValue $marks -Force
    $entries.version = [int]$entries.version + 1
    [System.IO.File]::WriteAllText((Resolve-Path $manifest), ($entries | ConvertTo-Json -Depth 8))
    Write-Host "$id`: landmarks put in, version $($entries.version)."
}
