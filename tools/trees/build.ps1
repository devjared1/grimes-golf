<#
.SYNOPSIS
  Builds a pack of the game's tree models with Blender: every species in tools/trees/species/<pack>, into the pack's
  folder of the game's scenery.

.DESCRIPTION
  Runs build.py inside Blender (no window): for each species it models and renders the leaf textures, grows each
  variant of the tree, checks it against the shape a ball meets, writes its model (.glb, two levels of detail) and
  bakes the 64 pictures the game shows from far off. Then it downloads the bark photos (CC0, ambientCG) and has Godot
  bring everything in. The output (about 100 MB) isn't kept in git: without it the game draws its built-in trees.

  A pack is the trees of one part of the world (TreePacks.cs in Core says which region is drawn with which), in a
  folder of its own, scenery/trees/<pack>, so several can be there side by side. -Pack says which to build.

  Needs Blender 4.2 or newer (4.5 LTS is what the models were made with) and, for the last step, Godot on the PATH.

.EXAMPLE
  ./tools/trees/build.ps1                                   # everything in trees-southeast
  ./tools/trees/build.ps1 -Species white-oak -Preview out   # one species, with pictures of it in ./out
#>
param(
    [string]$Blender = $env:BLENDER,                 # blender.exe; default: BLENDER, then the PATH
    [string]$Pack = "trees-southeast",               # which pack: its species are tools/trees/species/<pack>/*.json
    [string]$Out = "",                               # default: the pack's folder in the game, scenery/trees/<pack>
    [string]$Species = "",                           # ids to build, comma separated (default: all)
    [string]$Preview = "",                           # a folder for lit pictures of each tree (to judge changes by)
    [switch]$NoImpostors,                            # skip the far-off pictures (quicker while shaping a tree)
    [switch]$NoImport                                # don't run Godot's import afterwards
)
$ErrorActionPreference = "Stop"

if (-not $Blender) { $Blender = (Get-Command blender -ErrorAction SilentlyContinue).Source }
if (-not $Blender -or -not (Test-Path $Blender)) { throw "Blender wasn't found: pass -Blender <path to blender.exe> or set BLENDER." }
if ($Pack -notmatch '^trees(-[a-z0-9]+)+$') { throw "-Pack must be a tree pack's id, like trees-southeast." }
$speciesFolder = "$PSScriptRoot/species/$Pack"
if (-not (Test-Path "$speciesFolder/*.json")) { throw "There are no species for $Pack in tools/trees/species/$Pack." }
if (-not $Out) { $Out = "$PSScriptRoot/../../src/GrimesGolf.Godot/scenery/trees/$Pack" }
$folder = [System.IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force -Path $folder | Out-Null

$blenderArgs = @("-b", "--python-exit-code", "1", "-P", "$PSScriptRoot/build.py", "--", "--out", $folder, "--species-dir", $speciesFolder)
if ($Species) { $blenderArgs += @("--species", $Species) }
if ($Preview) { $blenderArgs += @("--preview", [System.IO.Path]::GetFullPath($Preview)) }
if ($NoImpostors) { $blenderArgs += "--no-impostors" }
& $Blender @blenderArgs | Where-Object { $_ -notmatch '^(Saved|Time|Fra:|\s*$|.*\| INFO)' }
if ($LASTEXITCODE -ne 0) { throw "Blender failed (exit code $LASTEXITCODE)." }

# Bark photos: the color map of each ambientCG material named in bark.json.
$barkFolder = Join-Path $folder "bark"
New-Item -ItemType Directory -Force -Path $barkFolder | Out-Null
$barks = Get-Content "$PSScriptRoot/bark.json" -Raw | ConvertFrom-Json
foreach ($p in $barks.PSObject.Properties | Where-Object { $_.Name -notlike "_*" }) {
    $jpg = Join-Path $barkFolder "$($p.Name).jpg"
    if ((Test-Path $jpg) -or $p.Value -like "made:*") { continue }   # (made ones are build.py's, see barkgen.py)
    Write-Host "Downloading bark photo $($p.Value) (ambientCG, CC0)"
    $zip = [System.IO.Path]::GetTempFileName() + ".zip"
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("bark-" + [Guid]::NewGuid().ToString("N"))
    try {
        Invoke-WebRequest "https://ambientcg.com/get?file=$($p.Value)_1K-JPG.zip" -OutFile $zip -UseBasicParsing -UserAgent "GrimesGolf-CourseTool/1.0"
        Expand-Archive $zip -DestinationPath $tmp
        Copy-Item (Join-Path $tmp "$($p.Value)_1K-JPG_Color.jpg") $jpg
        if (-not (Test-Path "$jpg.import")) {
            # (As build.py's TEXTURE_IMPORT: compressed for the graphics card, with smaller copies for distance.)
            Set-Content "$jpg.import" "[remap]`n`nimporter=`"texture`"`ntype=`"CompressedTexture2D`"`n`n[params]`n`ncompress/mode=2`nmipmaps/generate=true`ndetect_3d/compress_to=0`n" -NoNewline -Encoding ascii
        }
    }
    finally {
        Remove-Item $zip, $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if (-not $NoImport) {
    $godot = (Get-Command godot -ErrorAction SilentlyContinue).Source
    if ($godot) {
        Write-Host "Having Godot bring the files in"
        & $godot --headless --path "$PSScriptRoot/../../src/GrimesGolf.Godot" --import | Out-Null
    }
    else { Write-Host "Godot isn't on the PATH: open the project in the Godot editor once to bring the files in." }
}
Write-Host "Trees built in $folder"
