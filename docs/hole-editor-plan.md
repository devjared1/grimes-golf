# Hole editor plan

A window in the game for fixing a course one hole at a time: pick a course, pick a hole, and change what the map got
wrong or what should look different. The hole is drawn by the game's own renderer (terrain, ground, trees,
buildings, water, sky), so what you see in the editor is what a player sees.

It is a tool for development builds only: it is never in an exported app, and players never see it. Edits are made
in a checkout, saved to the course's landmarks file, and reach players when the course is published again.

It is **not** a course designer, to begin with. Fairways, greens, bunkers and the ground's heights stay as mapped.
The editor does a few things that come up again and again:

- add and remove trees
- reroute cart paths (remove a mapped path, draw a new one, move a path's points)
- remove buildings (a house the lidar invented, a barn that's gone, a building in the middle of a fairway)
- move a hole's tee and pin, and add or take out tee boxes
- make a cart path a bridge
- take out a mapped pond that isn't there (dry, filled in, mapped wrong)
- and the landmark editor's work it already covers: props, flower beds, stands, native grass, clear rings

Reshaping fairways, greens and bunkers, and the ground under them, is a larger tool for later; section 10 plans it.

## 1. What's there already

The plan builds on what's in place, rather than next to it.

| Piece | Where | What it gives the editor |
|---|---|---|
| Landmark editor | `src/GrimesGolf.Godot/LandmarkEditor.cs`, opened by `--landmark-editor` (`Main.DevTools.cs`) | Flying camera, ray-to-ground picking (`GroundUnder`), line overlay drawn through everything, select / nudge / turn / delete, save and rebuild. Keyboard only, one panel of text. |
| Landmarks file | `tools/landmarks/<id>.json` → `course.json` `landmarks` (`tools/make-course.ps1`), read by `CourseLandmarks.Parse` | Hand-made changes in latitude and longitude, so they survive the course being made again. Named trees, stands and clear rings already change which trees stand (`CourseLandmarks.Plant`). |
| Checkout override | `Main.ReadLandmarksFromCheckout` → `CoursePack.LandmarksSource` | A development run reads the checkout's landmarks file instead of the course's copy: an edit shows without making the course again. |
| Rebuild in place | `Main.ApplyLandmarks` | The course built again with new landmarks, from the hole being played. |
| Hole fixes | `tools/hole-fixes/<id>.json` → `course.json` `holeFixes` (`HoleFixes.cs`) | The pattern for "the map is wrong and we can't fix OSM from here": a small file, applied at load, in the fingerprint. |
| Cart paths | `OsmCourse.Load` (`pathLines`, `cartPaths`) → `Hole.CartPaths`, `Hole.Bridges` | Strips (polyline + width) or areas. They're a lie (`Lie.CartPath`: free relief), painted on the ground, and hashed in `CourseFingerprint` (`"C"`). |
| Buildings | OSM `building=*` + `buildings.json` (`BuildingSurvey`) → `Course.Buildings` → `SolidBuildings` | Drawn by `Props.Buildings`, hit by `BuildingField`, keep surveyed trees out (`UnderRoof`), in the fingerprint. |

What's missing for this editor: removing one surveyed tree (only a clear ring can now), removing a building,
changing cart paths, a proper GUI, and a course/hole picker instead of a command-line flag.

## 2. The data: one file per course, in latitude and longitude

Every edit goes in the course's landmarks file, `tools/landmarks/<id>.json`, beside what's there now. One file means
one save path, one override for development runs, one key in `course.json`, and `make-course.ps1` already copies it.
Everything is in latitude and longitude, like the rest of the file, so it stays put when the course is made again
from a newer map.

New keys (each optional; an app that doesn't know them passes over them, as it does any key):

```jsonc
{
  // ...stoneBridges, azaleas, trees, areas, clear, props as now...

  // Surveyed trees taken out, one point each: the surveyed tree nearest it, within 1.5 m, goes.
  "removeTrees": [[34.48211, -87.29104], [34.48230, -87.29088]],

  // Buildings taken out, a point inside each: the building whose footprint holds it goes
  // (mapped or found by the lidar). Its footprint also stops keeping trees out.
  "removeBuildings": [[34.48302, -87.28977]],

  // Cart paths.
  "paths": {
    // A point on a mapped path: the whole mapped path (the OSM way) nearest it, within 4 m, goes.
    "remove": [[34.48150, -87.29201]],
    // A ring: the parts of mapped paths inside it go (to cut a path short or take out one stretch).
    "cut": [[[34.4815, -87.2921], [34.4816, -87.2920], [34.4814, -87.2919]]],
    // New paths: a line of points and a width in meters (2.5 if left out); "bridge": true over water.
    "add": [
      { "points": [[34.48150, -87.29201], [34.48172, -87.29180], [34.48190, -87.29150]], "width": 2.5 }
    ],
    // A point on a mapped path: the stretch of it over water becomes a bridge (where the map didn't tag one).
    "bridges": [[34.48201, -87.29133]]
  },

  // Water taken out, a point inside each: the mapped pond or stream whose shape holds it goes.
  "removeWater": [[34.48410, -87.28870]],

  // Holes, by their number as played (after holeFixes' order): where the hole's line starts and ends.
  // Either can be left out. The aim of the tee shot is worked out again from the line (OsmCourse.AimFor).
  "holes": {
    "4": { "tee": [34.48012, -87.29350], "pin": [34.48290, -87.29011] }
  },

  // Tee boxes: rings added as mapped tee areas, and mapped ones taken out by a point inside.
  "teeBoxes": {
    "add": [[[34.4801, -87.2936], [34.4802, -87.2935], [34.4801, -87.2934], [34.4800, -87.2935]]],
    "remove": [[34.47990, -87.29371]]
  }
}
```

Why points rather than OSM ids: map files are rewritten by `OsmAnonymizer`, and a re-fetched map can split or
renumber ways. A point near the thing keeps working through that, and the editor reports any that no longer match
anything (section 6), so nothing silently stops applying.

### Where each edit is applied

| Edit | Applied in | Effect |
|---|---|---|
| `removeTrees` | `CourseLandmarks.Plant` (beside the clear rings) | The tree is gone from `StandingTrees`, from the scenery and from `TreeField`. |
| `removeBuildings` | `OsmCourse.Load`, after the buildings are read and `buildings.json` merged (`CoursePack.Load`) | Gone from `Course.Buildings`, so from `SolidBuildings`, the drawing, `BuildingField` and `UnderRoof`. |
| `paths.remove`, `paths.cut`, `paths.add`, `paths.bridges` | `OsmCourse.Load`, where `pathLines` and `cartPaths` are built, before the holes take them | `Hole.CartPaths` and `Hole.Bridges` as edited: the lie, relief, the painted ground and `CourseProps` (benches placed by the path) all follow. |
| `removeWater` | `OsmCourse.Load`, where `water` and `waterLines` are read | Gone from `Hole.Water`: no penalty, no water drawn, and `Shoreline` / `ShoreField` don't shape a bank there. The ground's heights stay the lidar's, so a filled-in pond can leave a hollow (section 10 is how to level it). |
| `holes.<n>.tee`, `holes.<n>.pin` | `OsmCourse.Load`, where each hole's line is read (`tee = l.Route[0], pin = l.Route[^1]`), after `holeFixes` | The hole's `Tee`, `Pin`, `TeeAim` and yardage. A pin off the green is refused at load as it is now (moved to the green's middle, with a note). |
| `teeBoxes.add`, `teeBoxes.remove` | `OsmCourse.Load`, where the tee areas are read, before `TeeGround.Pads` | `Hole.Tees`, so the tee lie, the tees on offer (`TeeBoxes.For`), the level pads and the clearing round them. |

`OsmCourse.Load` already parses the landmarks before the cart paths (for stone bridges), so the path and building
edits slot in where that parse is.

### Play and online

Trees, buildings, cart paths, water, tees and pins all change how a hole plays, and all are in `CourseFingerprint`
already (a hole's tee, pin and aim are its first line), so a course with those edits gets a new fingerprint without
any change to the fingerprint code. Tee boxes are the exception: `Hole.Tees` isn't hashed. E6b adds them, only for a
course with `teeBoxes` edits, so every other course keeps the fingerprint it has (the way the native ground was added). As with hole fixes, publishing a
course with edits means raising its version: an older app plays it as before, and online play between the two sees
the fingerprints differ and says so.

## 3. Opening the editor: course, then hole

- **Where**: the main menu gets a **Hole editor** entry in development builds (`OS.IsDebugBuild()`), beside the
  developer tools. `--hole-editor[=<course id>[:<hole>]]` opens it straight away, as `--landmark-editor` does now.
  Not in exported apps: the menu entry and the flag are both behind `OS.IsDebugBuild()` and `!OS.HasFeature("template")`.
- **Course picker**: the course list the game uses (`CourseLibrary.All`), with search, the courses installed on this
  PC. Choosing one loads it the way play does (loading screen, scenery packs), with no game, no players, no fly-over.
- **Hole picker**: a strip of hole numbers across the top bar (1-18, par and yardage under each) plus prev/next
  (`PageUp` / `PageDown`). Changing hole moves the camera, nothing is reloaded: on a mapped course every hole is
  already drawn (`SharedLayout`).
- **Framing the hole**: on choosing a hole the camera frames it from above, tee to green, as the map overlay does.
  Edits are stored course-wide, but the editor works one hole at a time: the hole's corridor (its route from tee to green,
  widened by about 60 yd either side) is what clicks select in and what the lists on the side show, so a tree on
  the next fairway over isn't picked by mistake. A toggle lifts that limit.

## 4. The screen

The 3D view fills the window; a thin GUI sits round it, built with Godot `Control`s in the game's theme (`UiTheme`),
not a panel of text.

```
┌──────────────────────────────────────────────────────────────────────────────────────┐
│ Deer Run ▾   ◀  1  2  3 [4] 5  6  7 … 18  ▶   Par 4 · 412 yd      ⟲ ⟳   Save   ⋮      │  top bar
├────┬───────────────────────────────────────────────────────────────────┬─────────────┤
│ ↖  │                                                                   │ Selected    │
│ 🌳 │                                                                   │ Loblolly    │
│ ✂🌳│                  the hole, drawn by the game                      │ pine, 24 m  │
│ 🛣 │                  (edits marked over it)                           │ [Remove]    │
│ 🏠 │                                                                   │─────────────│
│ ★  │                                                                   │ This hole   │
│    │                                                                   │ +3 trees    │
│ 👁 │                                                                   │ −41 trees   │
│ 🗺 │                                                                   │ 1 path new  │
│    │                                                                   │ −1 building │
├────┴───────────────────────────────────────────────────────────────────┴─────────────┤
│ Click a tree to remove it. Drag to brush. Shift-drag: lasso.     Not saved · 3 changes │  status
└──────────────────────────────────────────────────────────────────────────────────────┘
```

- **Left toolbar**: the tools (section 5), and two view buttons: **Top** (straight down, orthographic, for drawing
  paths and lassos) and **Fly** (the landmark editor's camera, in perspective, to see it as a player will). `Tab`
  switches between them. A third, **Tee**, puts the camera where the game's would be for the tee shot.
- **Right panel**: what's selected and its settings (species, height, a path's width), and below it a list of this
  hole's edits; clicking one in the list flies to it, and each has a remove button.
- **Status bar**: what the tool does, and whether there's anything not saved.
- **Overlays**: the landmark editor's ribbon lines, kept: green for added trees, red crosses for removed ones, red
  outline for removed buildings, yellow for new paths and grey dashes for removed ones. A **Show edits** toggle hides
  them to see the plain hole.

## 5. The tools

### Trees

- **Add tree**: click the ground. Species from a list (the region's species first, then the rest, as
  `LandmarkEditor` sorts them now), with a height that starts at the species' usual one. The new tree is drawn by the
  game's tree factory straight away, so it looks as it will. Writes a named tree (`trees`), which already replaces
  surveyed trees inside its crown.
- **Remove trees**:
  - *Click* a tree: it goes (`removeTrees`), or, if it's a named tree, it comes out of `trees`.
  - *Brush*: drag with a radius (`[` `]`), every tree under it goes.
  - *Lasso* (`Shift`-drag) in Top view: every tree inside. Many trees at once write a clear ring (`clear`) instead of
    hundreds of points; the editor picks: more than 25 trees in the ring makes it a ring.
  - Removed trees are hidden at once (section 7), not after a rebuild.
- **Select** a tree to move it (drag, or the arrow keys as now), change species, height, lean, facing.
- A tree is never planted on a green, tee, bunker, fairway, water or path; the tool says why it won't
  (`Unplantable`, using `Hole.LieAt`).

### Cart paths

- **Draw path**: click points along the ground in Top view; `Enter` finishes, `Backspace` takes back the last point.
  Width from the right panel (2.5 m to start, like an untagged mapped path). A new path that starts or ends within
  3 m of an existing path snaps to it, so routes join up.
- **Edit path**: a new path's points have handles: drag to move, click on a stretch to add a point, `Del` on a point
  to remove it.
- **Remove path**: click a mapped path to take the whole of it out (`paths.remove`), or draw a ring round the part to
  cut (`paths.cut`).
- "Reroute" is the last two together: remove (or cut) the old stretch, draw the new one. The tool offers it as one
  step: pick **Reroute**, click the old stretch's two ends, draw the new line between them.
- The ground under a path is painted by the lie, so a changed path shows after a rebuild (section 7); until then it is
  drawn as a flat ribbon of the path's color over the ground.

### Buildings

- **Remove building**: click a building, it goes (`removeBuildings`). Hover outlines the one that would go. Clicking
  a removed one (a red outline on the ground) brings it back.
- The trees the building kept out don't come back on their own: the survey's trees under a roof were never trees.
  The status bar says so, and the Add tree tool is a click away.

### Tees and pins

- **Move tee** / **Move pin**: drag the hole's tee marker or flag. The yardage in the top bar updates as it moves, and
  the tee shot's aim line is drawn again from the new line. A pin must be on a green and 4 yd or more from its edge;
  a tee must be on a tee box, or the tool offers to add one round it. Writes `holes.<n>`.
- **Tee boxes**: draw a ring to add one (`teeBoxes.add`), click a mapped one to take it out (`teeBoxes.remove`). The
  right panel lists the tees the hole will offer (`TeeBoxes.For`), longest first, with their yardages, so a box that
  comes out on the wrong hole or too far off line shows at once.
- These need the course loaded again (as a path does, section 7): until then the tee and flag are drawn where they're
  going.

### Water

- **Remove water**: click a pond or stream: it goes (`removeWater`), outlined in blue until the rebuild. Clicking the
  outline brings it back. The status bar warns when the pond's bed is lower than the ground round it, since the hollow
  stays until the ground can be edited (section 10).

### Bridges

- **Make bridge**: click a path where it crosses water (`paths.bridges`), or tick **Bridge** on a new path. A path
  over water without a bridge is flagged by the checks (section 6).

### Landmarks (what the landmark editor does now)

Props, flower beds, stands, native grass and clear rings move into the same toolbar (the ★ button opens them), so
`--landmark-editor` and the hole editor become one tool, with the keyboard shortcuts kept.

### Everywhere

- **Undo / redo** (`Ctrl+Z`, `Ctrl+Y`): the whole set of edits is an immutable record (`CourseLandmarks` is one
  already), so each change pushes the old one on a stack. No limit worth having on a set this small.
- **Save** (`Ctrl+S`): writes `tools/landmarks/<id>.json` in a checkout, else beside the course's folder, as
  `LandmarkEditor.SavePath` does now; keeps the file's other keys and its order (`CourseLandmarks.ToJson(frame, old)`).
- **Revert hole**: drops every edit inside this hole's corridor, after asking.
- Leaving with changes not saved asks first.

## 6. Checking edits

Because edits are matched by position, a new map or survey can leave one pointing at nothing. On load and on save the
editor checks each and lists what doesn't match in the right panel (and the game's log), for example:

- a `removeTrees` point with no surveyed tree within 1.5 m
- a `removeBuildings` point inside no building
- a `paths.remove` point with no mapped path within 4 m
- a new path or tree on a green, a tee or in water
- a `removeWater` or `teeBoxes.remove` point inside nothing
- a pin off its green, a tee off every tee box, or a `holes` entry for a hole number the course doesn't have
- a path crossing water with no bridge

Click one to fly to it and fix or delete it. The same check runs in a unit test over every file in
`tools/landmarks` (beside `LandmarkFilesTests`), so a course made again from a new map can't ship with dead edits.

## 7. Seeing a change quickly

Rebuilding a big course takes a few seconds (`ApplyLandmarks`), too slow after every click. So:

| Change | Shown at once by | Full rebuild |
|---|---|---|
| Tree added | One tree from `TreeFactory` / `ModelTrees` added to the scenery | On save, or `F5` |
| Tree removed | Its instance hidden in the tree's MultiMesh (scale to zero), by index | On save, or `F5` |
| Building removed | Its tile's building mesh made again without it (`Props.Buildings` merges a tile's buildings into a few meshes) | On save, or `F5` |
| Cart path changed | A ribbon over the ground, the old path greyed | Needed: the course is loaded again from the map (`OsmCourse.Load`) since paths are baked into the holes and the ground's paint |

The rebuild keeps the camera where it is and the hole being edited. After a rebuild the overlays and the real thing
agree, and the fingerprint shown in the right panel's footer changes, a reminder that the course plays differently.

## 8. Decided, and still open

- **Decided: development builds only.** Edits change a course's fingerprint, so a player's private edits would keep
  them out of online rounds with everyone else, and the course store would overwrite them on the next update. Edits
  reach players the way every other course change does: saved in the checkout, then the course published again.
- **Decided: the cheap additions are in** (tees and pins, tee boxes, bridges, water); reshaping turf is planned for
  later (section 10).
- **Open: remove a tree by point, or by ring only?** Points are precise and the plan uses them for a few trees and a
  ring for many. One ring per removal would keep the file to one idea but get hard to read with dozens.
- **Open: a note per edit** ("barn torn down in 2024")? Cheap to add (`"why"` on each), and the hole fixes have one;
  useful when a re-made course reports an edit that doesn't match any more.

## 9. Work, in order

| Step | What | Where | Size |
|---|---|---|---|
| E1 | `removeTrees`, `removeBuildings`, `paths` read and written (`Parse`, `ToJson`), applied at load; tests for each (a removed tree is gone from `StandingTrees`, a removed building from `SolidBuildings`, an added path is `Lie.CartPath` and gives relief, the fingerprint changes) | `CourseLandmarks.cs`, `OsmCourse.cs`, `CoursePack.cs`, `tests/GrimesGolf.Tests` | M |
| E2 | Editor shell: menu entry and `--hole-editor`, course picker, hole strip, Top / Fly / Tee views, framing, corridor limit, the GUI frame, save / undo / redo | new `HoleEditor*.cs` in `GrimesGolf.Godot`, `Main.DevTools.cs`, `MainMenu.cs` | M |
| E3 | Tree tools: add, click / brush / lasso remove, select and change; live preview | `HoleEditor.Trees.cs`, `ModelTrees.cs` / `TreeFactory.cs` (hide by index, add one) | M |
| E4 | Building tool: hover, remove, restore; live preview | `HoleEditor.Buildings.cs`, `Props.cs` | S |
| E5 | Cart path tools: draw, edit points, remove, cut, reroute, snap; ribbon preview; rebuild from the map | `HoleEditor.Paths.cs`, `Main.Course.cs` (reload a course in place) | L |
| E6 | Landmark tools moved in; `--landmark-editor` opens the hole editor on its ★ tools; `LandmarkEditor.cs` retired | `HoleEditor.Landmarks.cs` | M |
| E6b | Tees and pins, tee boxes, bridges, water: the keys read and applied at load with tests (E1's pattern), then their tools | `OsmCourse.cs`, `HoleEditor.Holes.cs`, `HoleEditor.Water.cs` | M |
| E7 | Checks (section 6) in the editor and as a test over `tools/landmarks`; docs (`development.md`, the regional scenery plan's L1 row) | `LandmarkFilesTests.cs`, `docs/` | S |

E1 can ship alone: edits written by hand in the landmarks file work in the game before there's any GUI. E3 and E4 are
the quickest wins in the editor itself; E5 is the largest because a changed path needs the course loaded again.

## 10. Later: reshaping fairways, greens and bunkers

Not part of the first editor, but planned so nothing in it is in the way. This is where the editor becomes a light
course designer: the shapes the holes are played on, and the ground under them.

### What it would do

- **Edit a turf shape's outline**: drag a fairway's, green's, bunker's or tee's points; add and remove points; smooth
  a stretch. Mapped shapes are often traced from old photos, or roughly.
- **Add and remove shapes**: a new bunker, a fairway cut through the rough, a green taken out.
- **Change a shape's kind**: a mapped fairway that is really rough, a waste area that's a bunker.
- **Shape the ground**: raise, lower, level and smooth the lidar's heights with a brush; level a green's surface to a
  slope; fill a pond taken out (section 5, Water). Greens and bunkers can't be moved far without this, since a green
  dropped on a hillside putts like a hillside.

### How it would be stored

Still in the landmarks file, still in latitude and longitude, and still matched by a point so a re-made course keeps
it:

```jsonc
"shapes": {
  // A point inside a mapped shape, and what replaces it (a new outline, or a new kind, or both).
  "replace": [{ "at": [34.4829, -87.2901], "kind": "green", "ring": [[34.48283, -87.29022], ...] }],
  "add":     [{ "kind": "bunker", "ring": [[...], ...] }],
  "remove":  [[34.48250, -87.29060]]
},
// Changes to the ground's heights: small grids of meters added to the lidar's (or set outright), each over a box.
"ground": [{ "box": [[34.4826, -87.2905], [34.4831, -87.2898]], "cell": 1.0, "add": "base64 of float16s" }]
```

Shapes apply in `OsmCourse.Load` where the golf features are read, before the holes are built; ground patches apply
to the `ElevationGrid` once it's read, before anything is placed on it. Both are already in the fingerprint
(the holes' shapes, and every height of the ground).

### What makes it bigger than the first editor

- **Everything downstream of a shape** has to follow: the fringe and first cut round it (`Hole.FringeWidth`,
  `FirstCutWidth`), the ground's paint and grass (`TerrainGround`, `GrassField`, `GrassPatch`), the green's putting
  grid (`GreenOverlay`), shade (`GroundShade`), and the trees kept off it (`CourseLandmarks.Unplantable`, the
  survey's clearing). Most of these read the hole's shapes already; the work is making sure each is built again
  rather than kept from the first load.
- **Ground edits** change what every other part stands on: tee pads (`TeeGround`), buildings' floors
  (`BuildingShape`), the sea's and ponds' banks, and the horizon's seam with the course's ground. A ground patch
  needs blending at its edges and a rebuild of the terrain's tiles under it.
- **Overlaps**: a bunker inside a fairway, a green with a bunker cut into it. The map relies on a drawing order
  (bunker over fairway over rough); the editor has to keep to it, and the checks (section 6) flag shapes that cross
  in ways the lie lookup (`Hole.LieAt`) can't settle.
- **Live preview** is harder: the ground's paint is baked a tile at a time, so a dragged outline would be drawn as a
  line until the tile under it is painted again (a fraction of a second a tile, so it can follow the mouse once the
  drag ends).
- **Undo** of ground edits keeps the patch before and after; patches are small, so a stack of them is still cheap.

### Steps

| Step | What | Size |
|---|---|---|
| F1 | `shapes` read and applied at load, with tests (a replaced green changes the lie and the fingerprint; fringe and first cut follow) | M |
| F2 | Outline editing in the editor: select a turf shape, drag / add / remove points, change kind, add and remove shapes; tile repaint after a drag | L |
| F3 | `ground` patches read and applied to the `ElevationGrid`, blended at the edges, with tests | M |
| F4 | Ground brushes: raise, lower, smooth, level, level-to-slope; terrain tiles rebuilt under the brush; tee pads and buildings set again | L |
| F5 | Checks for overlaps and for greens too steep to putt (the slope under every point of a green, against a limit) | S |

F1 and F3 can each ship with shapes and patches written by hand, as E1 can, before the tools that make them.
