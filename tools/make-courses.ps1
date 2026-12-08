<#
.SYNOPSIS
  Makes many courses one after another from a list, skipping the ones already made, and logs how each went.

.DESCRIPTION
  Reads a CSV with the columns Id, Name, Place and Bbox (as make-course.ps1 takes them; any other columns are ignored)
  and runs make-course.ps1 for each row whose courses/<Id>/course.json doesn't exist yet. A failed course doesn't stop
  the rest. Each course's output goes to courses/.logs/<Id>.log, and one line per course (when, id, result, seconds,
  why it failed) is added to courses/.logs/runs.csv, so a run that's stopped can be started again and carries on.

  -Only makes just the courses with those ids, again if they're already made (their version goes up). -Limit makes at
  most that many courses this time. -NoTreesOnFail makes a course whose run failed again without
  trees (planted ones instead), which is what to do where the USGS has no lidar; its line in runs.csv says so, to
  remake it with trees later if the failure was only the lidar server being busy.

.EXAMPLE
  ./tools/make-courses.ps1 courses/bucket-list.csv -Limit 10
  ./tools/make-courses.ps1 courses/bucket-list.csv -NoTreesOnFail
  ./tools/make-courses.ps1 courses/bucket-list.csv -Only newport-country-club,maidstone-club -NoTreesOnFail
#>
param(
    [Parameter(Mandatory)][string]$List,
    [string[]]$Only = @(),
    [int]$Limit = 0,
    [switch]$NoTreesOnFail,
    [string]$Out = ""
)
$ErrorActionPreference = "Stop"
# (Worked out here, not as the parameter's default: Windows PowerShell run with -File leaves $PSScriptRoot empty
# there, which put the courses in C:\courses.)
if (-not $Out) { $Out = Join-Path $PSScriptRoot "../courses" }
$Out = [System.IO.Path]::GetFullPath($Out)
# (A dot in front, so publishing and the app don't take it for a course.)
$logs = Join-Path $Out ".logs"
New-Item -ItemType Directory -Force $logs | Out-Null
$runs = Join-Path $logs "runs.csv"

$todo = @(Import-Csv $List | Where-Object { -not (Test-Path (Join-Path $Out "$($_.Id)/course.json")) })
if ($Only) {
    # (Run with powershell -File, "a,b" arrives as one string, not two.)
    $Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $todo = @(Import-Csv $List | Where-Object { $Only -contains $_.Id })
    $missing = @($Only | Where-Object { $todo.Id -notcontains $_ })
    if ($missing) { throw "Not in the list: $($missing -join ', ')" }
}
$total = @(Import-Csv $List).Count
if ($Limit -gt 0) { $todo = @($todo | Select-Object -First $Limit) }
Write-Host "$($total - @(Import-Csv $List | Where-Object { -not (Test-Path (Join-Path $Out "$($_.Id)/course.json")) }).Count) of $total already made; making $($todo.Count) now.`n"

function Make($c, [bool]$noTrees) {
    $log = Join-Path $logs "$($c.Id).log"
    $with = @{ Id = $c.Id; Name = $c.Name; Place = $c.Place; Bbox = $c.Bbox; Out = $Out }
    if ($noTrees) { $with.NoTrees = $true }
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $why = ""
    try {
        # (Everything it says, Write-Host included, into the course's log as lines of text.)
        & "$PSScriptRoot/make-course.ps1" @with *>&1 | ForEach-Object { "$_" } | Add-Content -LiteralPath $log -Encoding utf8
    } catch {
        $why = $_.Exception.Message
        Add-Content -LiteralPath $log -Encoding utf8 -Value "FAILED: $why"
    }
    $made = -not $why -and (Test-Path (Join-Path $Out "$($c.Id)/course.json"))
    if (-not $made -and -not $why) { $why = "no course.json was written" }
    # (A failed course can leave its folder behind empty, which publishing would stop at.)
    $folder = Join-Path $Out $c.Id
    if (-not $made -and (Test-Path $folder) -and -not (Get-ChildItem -Force $folder)) { Remove-Item $folder }
    [pscustomobject]@{ Made = $made; Seconds = [int]$clock.Elapsed.TotalSeconds; Why = $why }
}

$n = 0
$all = [System.Diagnostics.Stopwatch]::StartNew()
foreach ($c in $todo) {
    $n++
    Write-Host -NoNewline "[$n/$($todo.Count)] $($c.Id) ... "
    $r = Make $c $false
    $result = if ($r.Made) { "made" } else { "failed" }
    $seconds = $r.Seconds
    $why = $r.Why
    if (-not $r.Made -and $NoTreesOnFail) {
        Write-Host -NoNewline "failed ($why), again without trees ... "
        $r2 = Make $c $true
        $seconds += $r2.Seconds
        if ($r2.Made) { $result = "made without trees" } else { $why = "$why / without trees: $($r2.Why)" }
    }
    Write-Host "$result in $seconds s$(if ($result -eq 'failed') { ": $why" })"
    [pscustomobject]@{ When = (Get-Date).ToString("s"); Id = $c.Id; Result = $result; Seconds = $seconds; Why = $why } |
        Export-Csv -Append -NoTypeInformation -Encoding utf8 -LiteralPath $runs
}
Write-Host "`nDone $n in $([int]$all.Elapsed.TotalMinutes) min. Results: $runs"
