# Plan: courses that look like where they are

Two goals, which share most of their groundwork:

1. **Regions.** A course in Alaska shouldn't look like one in Alabama: its trees, turf, the land around it, its
   light and its sounds should come from where it is.
2. **Signature landmarks.** The handful of things a famous hole is known for: a stone bridge and azaleas, a
   grandstand that cheers and boos, a lone cypress over the ocean, palmettos behind a green.

Regions are automatic and apply to every course. Landmarks are hand-made, a course at a time.

## Progress

- **Done: a region for every course** (R0, the first half). `Region` and `Regions.Of` in `Region.cs`: twelve regions,
  chosen when a course loads from its latitude, longitude and height, so no course needed making again. In place of
  the ecoregion grid in 1.1 it is a few straight lines and a rough southern coastline: right for most courses and
  wrong for some near a line, which is what `"region"` in `course.json` (`make-course.ps1 -Region`) is for.
  `CourseTool regions <folder>` lists every course's region, to find those. The grid is still the better answer if
  the lines turn out to need many overrides.
- **Done: region palettes** (R1): turf and rough colors, the colors of the land around, haze, and the sun's height
  from latitude. They are numbers in `Regions.Build`, moved from the Southeast's, and want tuning by eye a region at
  a time. The Low preset's photographed sky keeps its own sun.
- **Done: the desert floor** (R2, the first native area). In the Desert region the ground beyond the grass is a
  lie of its own (`Lie.Native`, "Desert"): hard-packed grit that a ball bounces and runs on, tunable like the other
  surfaces, drawn as bare ground with no grass blades. The grass is what the map marks as rough or grass, where a
  course maps it (most desert courses do); otherwise it runs 30 m out from fairways, tees and greens.
- **Done: pine straw, waste sand and marsh** (R2). Three more lies, each tunable. Pine straw is the floor of the
  woods a map marks, in the Southeast and Lowcountry, beyond the first cut and not where the map marks grass. Waste
  sand (`natural=sand`, `beach`, `dune` that isn't a bunker) and marsh (`natural=wetland`) are what the map marks,
  in any region, right up to the fairway's edge. `fetch-osm-course.ps1` now keeps sand and wetland; courses fetched
  before it have none until they are made again.
- **Done: snow and treeline on the land around** (R3, half of it). `Regions.TreelineFeet` and `SnowlineFeet` give
  the two heights from latitude; above the first `HorizonGround` thins the woods (and their raised canopy) to tundra
  and rock, above the second it draws snow, both ragged and lower on shaded slopes. No course made so far shows
  either: a `.dem` holds at most 650 m of relief, so `horizon.dem` was never written for the courses beside big
  mountains (the Broadmoor, Soldier Hollow, the Tetons), and nothing was fetched for Alaska. It needs a horizon
  format with more range, and the coverage in 1.4, before it is seen.
- **Done: brush and rock** (R2). `NativeScatter` stands stones, creosote and sage, and dry grass on the desert floor
  and wiregrass on waste sand: scenery only (a ball passes through), placed by a hash of the ground so it is the same
  every time, out to 100 to 160 m from the holes by graphics quality, and not on Low, the iPad or a flat course.
- **Done: a texture for each native ground** (R2). Desert floor, pine straw, dune sand and marsh each have a photo set
  of their own (Poly Haven, CC0, 1K; `assets/ground/`, credited in `assets/CREDITS.md`) in place of the sand and grass
  photos they borrowed. The ground shader holds them as two texture arrays (color and normal), so they cost two
  samplers and about 11 MB of video memory, on every preset and on flat courses. Each photo is divided by its mean
  color, so the region's palette still sets the color. Looked at on Gamble Sands, Pinehurst No. 2, Kiawah and the
  West Sands at St Andrews, and on Low; not on an iPad.
- **Done: native ground on flat courses** (R2). A course without elevation data paints its one flat sheet with the
  terrain's own shader and coverage (`TerrainGround.FlatMaterial`), so the desert, needles, sand and marsh lie where
  they do with heights. The Low preset and the iPad draw the ground with that same shader (they drop only the ragged
  close-up edges, the grass tufts and, on the iPad, the land around), so native ground shows there too: seen on Low,
  not yet looked at on an iPad.
- **Done: tree packs side by side, chosen by region** (the rest of R0; 1.2 items 1 and 2). `TreePacks` in Core is
  the table of which region is drawn with which pack (the eight packs of 1.2; Hawaii shares the tropics', the Pacific
  Northwest California's, and the plains and the links, with no pack planned, the Northeast's). Each pack has a
  folder of its own, `scenery/trees/<pack>/`, and its species in `tools/trees/species/<pack>/`
  (`build.ps1 -Pack`). Nothing looks different yet, since only `trees-southeast` exists:
  - **The pack follows the region when the course loads**, not what `course.json` lists, so none of the courses
    already made needs making again, now or when a pack is added or a region's line moves. `make-course.ps1` writes
    the region's pack as `scenery` all the same (`CourseTool needs`), for versions of the app from before this, which
    download only what a course lists.
  - **Until a region's pack exists the first one is drawn.** No list says which packs exist: a pack the catalog
    doesn't list is asked for as `trees-southeast`, and a pack that isn't loaded is drawn as `trees-southeast`. So a
    new pack reaches every course of its region the day it's published, without a new version of the app (as long as
    its `trees.json` is one this app reads).
  - **`trees-southeast` stays where it was in its pack** (`scenery/trees/` itself, by `"to"` in
    `tools/scenery/packs.json`), because apps from before this look nowhere else; this app looks in both places, so
    the copies players already have keep working and nothing needs publishing again.
  - An app from before this draws every course with `trees-southeast` and can't draw another pack; for a course that
    lists one it will download it, to no use, once that pack is published.
- **Done: the ocean** (R3, the other half). `Sea` in Core finds open water in the land around (a large body of
  water cells, level, or one running off the grid's edge: not ponds or narrow rivers), and `Ocean` draws it as one
  sheet to the horizon with swell, sky reflection and surf where it meets the shore. About 107 of the courses with
  land around have some. A course without `horizon.dem` and `horizon.cover` (Harbour Town, Cypress Point) has none,
  and a few broad rivers count as open water.
- **Done: the land around can hold mountains.** A second `.dem` format ("SQDEM2", heights in tenths) for land that
  spans more than 650 m, written by `fetch-horizon.ps1` only where it's needed; the course's own ground stays in
  hundredths. Versions of the app from before it draw such a course without its land around, as they did when it
  had none. Teton Pines has its mountains, treeline and a little snow.
- **Done: a sound for each region** (R5). `Ambience` in Core makes a 32 s loop from code (wind, birdsong, crickets,
  and surf where `Sea` finds open water beside the course), mixed by region; `AmbienceSound` plays it under the
  effects, with the sound effects setting. `CourseTool ambience <folder>` writes them all as `.wav` to listen to.
  The surf is as loud wherever the water is: it doesn't yet fade with how far off the shore lies.
- **Done: the general landmark schema and the landmark editor** (L1). `tools/landmarks/<id>.json` reads (as 2.1)
  `trees` (`species`, `at`, `height`, `lean`, `facing`, and `crown`, `conifer` if the species' own won't do),
  `areas` (`kind`: `flowers` with `flower` azalea, dogwood or `bed` and a `color`; `stand` with `species`;
  `native-grass`; each a `ring` and an optional `count`), `clear` rings and `props` (`kind`, `at`, `facing`, `seats`,
  `crowd`), beside `stoneBridges` and `azaleas` as before. All of it is in `CourseLandmarks` in Core:
  - **Trees play.** A named tree takes the place of the surveyed trees inside its crown, a clear ring takes them out,
    and a stand makes those in its ring its species (or, with a `count`, replaces them with that many). These are in
    `Course.StandingTrees`, so a ball meets them as it meets surveyed trees, and on a course without a survey the
    named ones are its only trees in play. A course whose landmarks do any of this hashes its trees into its
    fingerprint again; every other course keeps the one it had.
  - **Drawn as their species** from whichever tree pack has it, the region's or not; a species no pack here has is
    drawn as the nearest kind there is (conifer or broadleaf) and the log says so. Palms play as broadleaves until
    1.2's palm shape exists, and a lean is drawn only: the tree plays upright.
  - **Flowers and grass are scenery**: azaleas as before, dogwoods (a white crown on a short trunk), beds of low
    flowers, and tall native grass in tufts.
  - **Props** are read here and drawn by L2 (below).
  - **The editor** (`--landmark-editor`, debug builds only): fly over the course, pick a kind, click to place or to
    draw a ring, turn, nudge, resize, delete, and Ctrl+S writes the file and builds the course again. It writes to
    the checkout's `tools/landmarks` (the game's `res://../../`), or beside the course's folder when there's no
    checkout. A development run reads that folder in place of the copy in `course.json`, so edits show without
    making the course again; `make-course.ps1` still carries the file into `course.json` as before.
  - Georgia Pines has dogwoods behind the 12th green. The tall loblollies 2.5 asks for would change how the hole
    plays (and its fingerprint for older versions of the app), so they wait for a decision. (Open question 3 was
    since decided yes: the famous courses have landmark files, below.)
- **Done: the mountain and northeast tree packs** (R4, part). `trees-mountain` (ponderosa and lodgepole pine,
  Douglas fir, Engelmann spruce, quaking aspen, narrowleaf cottonwood) and `trees-northeast` (sugar maple, northern
  red oak, eastern white pine, eastern hemlock, paper birch, American beech), with the existing generators. Birch is
  white with dark lenticels from a bark picture drawn by `barkgen.py` (`made:papery` in `bark.json`); aspen uses an
  ambientCG photo of pale, eyed bark. Built and looked at on the Broadmoor, Teton Pines, Moonlight Basin, Belgrade
  Lakes and Boston Golf Club; not published, so players still see `trees-southeast` on those courses until they are.
  The broadleaf crowns are still the one rounded space-colonized shape: an aspen or a birch is narrower but not
  otherwise its own, and white pine's tiers are more regular than the real tree's.
- **Done: a better guess at which species** (1.2 item 4, part). A species carries `maxHeight`, and no tree is drawn
  as a species shorter than it (the tallest-growing one stands in when none grows so tall). A tree beside mapped
  water (15 m) or in NLCD wetland is on wet ground, and three in four of those are the pack's wet species where it
  has one of their kind (cottonwood in the mountains, bald cypress in the coastal south; the other packs have none yet). Both are scenery only.
  Since then `trees-southeast`'s species have a `maxHeight` too (redcedar 20, water oak 30, shortleaf pine and white
  oak 35, sweetgum 38, loblolly 40, tulip poplar 50), which changes about 1 tree in 20, nearly all tall redcedars that
  are now pines (1,960 of 39,100 at the Alotian Club). Players see it when that pack is next published.
- **Done: conifer or broadleaf from the land cover, decided when a course is made** (1.2 item 4, part). Whether a
  tree is a conifer sets the shape a ball meets, and the land around a course must never change how it plays
  (`HorizonTests`: Deer Run's fingerprint is the same with and without `horizon.cover`). So the cover is read once,
  by `make-course.ps1` running the course tool's `trees-kind`, which writes a seventh column, `conifer` (`1`, `0`
  or empty), into `trees.csv.gz`; the app reads it from there (`TreeSurvey.Tree.Conifer` to `CourseTree.Conifer`,
  which `TreeShape.IsConifer` honours) and never decides it from the cover. The rule (`TreeSurvey.ChooseConifer`):
  over the tree's 30 m cell (counted twice) and the eight around it, evergreen (NLCD 42) against deciduous (41)
  pulls the crown-slenderness guess toward that kind, up to 2.2 in log-odds (an even guess becomes nine in ten; a
  very slender crown in deciduous forest is still a conifer half the time). Mixed forest, open ground and too little
  forest leave the column empty, and those trees go by their shape exactly as before. Not used in the tropics and
  Hawaii (evergreen there is broadleaf) or where the cover carries the ESA WorldCover credit (one class for all
  trees). The fingerprint hashes the mark (` c`/` b`) only where there is one, so every course without the column
  keeps its fingerprint; older versions of the app read the first six columns and ignore the seventh (they play
  those trees by their shape, so they and newer versions show different fingerprints on a remade course). Most
  trees on a course stand in what NLCD calls developed open space or wetland, so the change is large only where
  the course is cut through forest (Moonlight Basin) and small on parkland courses; northeastern courses are often
  mixed forest, which says nothing. Run over the local `courses/` folder; their versions weren't raised, so
  publishing them needs that.
- **Done: props, grandstands and crowds** (L2). A course's landmarks can hold `props`: kind, place, facing, seats
  and whether a crowd fills it. The library is built in code (`PropLibrary`): grandstands of any size (100, 400
  and 1000 seats as the usual ones), a hospitality tent, a leaderboard with no names on it, a TV tower, a rope line
  with stakes, a lighthouse, a windmill and a covered bridge. The big ones stop the ball as a tree trunk does
  (`PropField`, through `TreeField.FirstContact`). Each crowd is one MultiMesh of figures in varied shirts that sit,
  sway, stand and clap. They are hidden on Low and on the iPad. The sound comes from the crowd's own place: a murmur
  between shots (made in code by `CrowdNoise`), a roar when the ball drops or stops a few feet away, applause
  scaled by how close it finishes on the green, a groan for a near miss (the sound pack's `disappointed_reaction`),
  and a boo for water (made in code). `CrowdReactions` in Core picks which. Crowds within 110 m of where the ball
  stops react. The "Tournament day" setting turns them on and off. There's no TPC Southwind in `courses/`, so the
  sample is three grandstands, a rope line, a TV tower and a leaderboard around Georgia Pines' 18th green. `CourseTool
  crowd <folder>` writes the made sounds as `.wav`, and `--crowd=roar|applause|groan|boo` sets a crowd off for a
  screenshot. Surveyed trees are cleared from inside a grandstand, tent or tower, and
  from inside buildings, without a `clear` ring (`Course.UnderRoof`). The made
  voices were dull above 1.5 kHz; they have since got two more resonances each, consonants in the murmur and a spread
  of voices. Share of energy above 1.5 kHz, before and after: murmur 2.7% and 15.0%, boo 0.8% and 8.9%, groan 2.2% and
  9.0%. That was measured, not heard: no one has listened to the sounds in the game yet.
- **Done: the coastal south's and the Pacific's trees** (R4, the first two packs). `trees-coastal-south` (live oak
  hung with Spanish moss, sabal palmetto, slash pine, southern magnolia, bald cypress, wax myrtle) and `trees-pacific`
  (Monterey cypress, flat-topped and leaning from the wind; Monterey pine, coast live oak, eucalyptus, redwood, Sitka
  spruce), built with `build.ps1 -Pack` and looked at on Harbour Town and Cypress Point. Neither is published yet.
  - **Palms play as palms.** `TreeShape` has a third form, `TreeForm.Palm`: a bare trunk under a small ball of fronds
    (`PalmMiddle`, `PalmHalfHeight`, `PalmReach`), so a ball passes where an oak's crown would be. `TreeShape.FormOf`
    makes a tree a palm from its region (`PalmShare`: 45% of the palm-sized trees in the Lowcountry, 55% in the
    tropics, 50% in Hawaii, none elsewhere) and its size (`CouldBePalm`: 4 to 26 m, a crown no wider than 5.5 m nor
    0.36 of its height), never from which pack is loaded, so every copy plays it the same. Outside those regions no
    tree changed shape. Where the pack has no palm (the Low preset, the iPad, a pack not downloaded) `TreeFactory`
    draws a palm of its own from needle cards, so a palm is never drawn as another form.
  - **The catalog says each species' form** (`"kind": "palm"`, `TreeSpecies.Form`) and how tall it grows
    (`"maxHeight"`, as the mountain packs have it; `"tallest"` is read the same): a wax myrtle isn't drawn on a 20 m tree. A pack with a palm is `trees.json` format 2, which versions
    of the game from before this don't read (they draw the first pack); one without stays format 1.
  - **`treegen.py` grows palms** from numbers alone: trunk height, bow and lean, flare, leaf-scar rings, old leaf
    bases; frond count, rise, droop, width, fold and twist; fan or feather fronds (`leaves.py` `fan`, `frond`), and
    dead ones. A coconut, royal or fan palm should need only a species file. Moss hangs as cards from the limbs, and
    a broadleaf can be flat-topped, layered and thinned on the windward side. `trees-southeast` builds exactly as
    before (its geometry compared array for array).
  - **Palmettos under the canopy**, which lidar misses, are added in the Lowcountry (`Understory`): 1,243 at Harbour
    Town, beside the 749 the survey sees. They show on some holes (the 4th) and hardly from the tee on others (the 15th).
  - Redwood and Sitka spruce had sparse sprays lying flat, so from far off they were bare reddish trunks (Bandon Trails
    1); rebuilt with fuller, tilted ones. `trees-pacific` needs publishing again if it was published before this.
  - **Not yet:** the land cover's evergreen or deciduous
    (1.2 item 4); the lone cypress
    itself (a named `monterey-cypress` in a landmarks file, L1; a named palm plays as a palm anywhere). The palm `TreeFactory` draws is plain, and was looked at only on the Low preset.
- **Done: the land around, beyond the lower 48** (R6). `fetch-horizon.ps1` picks its sources from where the course
  is: the lower 48 as before; Alaska, 3DEP heights and the CEC's 2010 North American land cover at 30 m (MRLC's NLCD
  Alaska service wasn't answering; the CEC map is on the same USFS server as the NLCD and covers Canada and Mexico
  too); Hawaii, 3DEP and NOAA's C-CAP land cover; anywhere else, the Copernicus 30 m elevation model and ESA WorldCover,
  read from their cloud-optimized files in the AWS open data buckets (no account or key, and no GDAL: `GeoRaster.cs`
  reads the files by HTTP range). The other products' classes are mapped onto NLCD codes by tables in `GeoRaster.cs`,
  so the files and Core read the same. Where the national data has gaps (the sea beyond C-CAP's and the CEC's edge, a
  border) Copernicus and WorldCover fill them, and if 3DEP or a land cover service doesn't answer they stand in for
  it. Every request has a timeout and retries with backoff, and the whole run is bounded (`-MaxSeconds`, 300), so a
  course finishes or fails with a reason. All 68 courses that had no land around now have it (5 in Alaska, 8 in
  Hawaii, the rest coastal or mountain courses in the lower 48 that failed on the old 650 m limit), each in under two
  minutes. Moose Run shows the Chugach front with bare slopes above the trees; the Hawaii courses have their ocean.
  - **Credit.** Copernicus DEM and ESA WorldCover (CC BY 4.0) must be credited. When either is used, the credit goes
    after the cells in `horizon.cover` (versions of the app from before it ignore it) and the course shows it under the
    hole's name, a line each after the map's; the full wording is in `assets/CREDITS.md`. 16 of the 68 use WorldCover
    to fill sea or border gaps (all of Hawaii, three in Alaska, five on the coast of the lower 48); none needed
    Copernicus heights, since 3DEP gives sea level at sea. A course made abroad would show both.
  - **A course abroad.** The Old Course at St Andrews was made with `make-course.ps1` (`st-andrews-old-course`): 18 holes,
    par 72, its ground from the Copernicus model (30 m cells, smoothed, as there's no 3DEP there), its trees estimated
    from WorldCover, both credits shown. At 30 m the ground has the broad slopes but none of the Old Course's humps and
    hollows, and Copernicus measures the top of what stands there, so ground by buildings and woods is a little high.
  - **Snow and ice** are a kind of land cover of their own (`LandCover.Ice`, NLCD 12), pale blue-white; they were drawn
    as water in the lower 48 and as bare ground elsewhere. Of the courses made so far only Teton Pines (22 cells) and
    Lajitas (4, surely a mistake in the data: it's desert, and is drawn as bare ground) have any. Horizons fetched for Alaska and
    abroad before this have ice as bare ground until they're fetched again.
  - Not yet: the CEC map is from 2010.
- **Done: the ball meets what this branch drew** (checked item by item, `SceneryInPlayTests`). What the player sees
  and what the ball does now agree:
  - **The sea plays.** Before, the ocean sheet was drawn over ground the course called rough or out of bounds, so a
    ball rolled on under the water, or went out of bounds in plain sight of the sea. `SeaSheet` in Core now holds the
    sheet `Ocean` draws: the same level and redrawn shore, found once when the course loads (`Hole.Sea`). Wherever the
    sheet covers the ground, the ball is in the water, in bounds or out: one stroke and a replay, the water sound, a
    splash at the surface rather than on the bed beneath it. `Hole.WaterSurfaceAt` says where that surface is. A
    great lake in the land around counts as the sea does; ponds and narrow rivers don't, as before. Shots on Mauna Kea's
    3rd and Whistling Straits' 7th play into the water. `CourseTool sea <folder> [id]` lists how much in-bounds ground
    each course loses to it: most coastal courses lose none; the Coeur d'Alene loses about 13 ha (its floating green
    included), Bayonne 4.5 ha, Cuscowilla 4 ha, and Great Waters 2.7 ha.
  - **Decision: the sea is the one part of the land around that plays.** `HorizonTests` still holds that the land
    around changes nothing else (Deer Run's fingerprint is the same with and without it). A course with a sea hashes
    the sheet (its level, area and cells) into its fingerprint, so the ~107 courses with one have new fingerprints and
    can't be played online against versions of the app from before this. Courses without a sea keep theirs.
  - **Built surfaces stay dry.** A mapped green (with its fringe), tee, bunker, fairway, cart path or bridge plays as
    itself under the sea's level, and `TerrainGround` passes `Ocean` a mask so the sea isn't drawn over them. A
    fairway strip the game made up because the map had none is only a guess: it doesn't keep the sea out.
  - **The sea is drawn on the iPad too** (with no land around, by `TerrainGround`), without the sea bed.
  - **Props:** a ball off a grandstand says "Off the grandstand." (not "a tree") and sounds like a hard surface. One
    that comes to rest inside a stand gets free relief, no nearer the hole. Putts now meet trees and props, as other
    shots already did.
  - **As they were, and checked:** the native lies (desert runs out far, pine straw some, waste and marsh hardly at
    all, each with its own label; OSM wetland is marsh); palms (a ball passes where an oak's crown would stop it, and
    their trunks stop it); named trees, stands and clear rings.
  - **Scenery only, by design:** `NativeScatter` brush and rock, snow and the treeline. Scatter changes with the
    graphics setting and isn't drawn on the iPad, so it can't play the same for every player online.
  - **Not yet:** (Since done, as D2 of [the data sources plan](data-sources-plan.md): the sea's edge now follows a
    surveyed shoreline, NOAA's or OpenStreetMap's, where a course has one.)
    A ball dropping onto a grandstand from above is seen falling through its seats to the ground (where it gets
    relief), rather than landing on them.
    The desert lie sounds like sand and marsh like rough. The iPad ocean hasn't been looked at on a device.
- **Done: level tees with room round them.** `TeeGround` in Core. Every tee pad (each mapped tee box, and a 6 wu
  round pad at any tee a hole is played from that no mapped box covers: the hole's own, its white and red) is built
  flat at the mean height of the ground on it when the course loads (`Terrain.LevelTees`, called from `OsmCourse`),
  so every course has it without being made again, and physics and the drawn ground read the same heights. The
  level runs 3.5 wu past the pad's edge and eases into the ground over a shoulder of 8 wu, or six times the most
  ground moved on the pad (up to 24). Tees close together have their levels drawn together until the bank between
  them is no steeper than 1 in 3; greens, bunkers and ponds keep their shape round a pad (a pond's level never
  changes; a creek or ditch is drawn on the ground, so it moves with the eased ground and is never deleted). Round the tees: no surveyed tree or stand tree within 8 wu of a pad (or its crown plus 2), no planted tree
  within 11, no brush, rock or tuft within 5, props pushed back until their footprint is 10 wu off (rope lines may
  line a tee), and the sea from the land around redrawn as land within 15 wu of a pad (half a 30 m cover cell more),
  so its sheet and surf stop short of the tee, and the ball finds land there too (`TeeGround.ClearOfTees`, applied in `SeaSheet.Find`, which drawing and play share). Named landmark trees stay where they were put.
  - **It changes play**, and the fingerprint with it: the heights hashed are the ones played on, so every course with
    elevation data has a new `CourseFingerprint` (Deer Run's went from `fd5b40dbeac9e662` to `fe171ae241ecc502`, and to
    `e29403f370f9a8ef` with the gentler banks below). Online
    play already refuses PCs on different builds, so this shows only between builds. Flat courses keep theirs; the
    trees cleared follow from the trees and tees already hashed.
  - **Checked on every course**: `CourseTool tees <folder of courses> [id]...` reports each course's steepest tee
    before and after, the most ground moved, the steepest shoulder, and the nearest standing tree, prop and sea to any
    tee (naming courses lists every pad). Across the 418 courses in hand: the steepest tee went from 202% to
    flat, courses with any tee steeper than 2% from 414 to none; the most ground moved on a pad is 11.3 wu
    (caprock-ranch); the nearest standing tree to any tee is 8.0 wu and the nearest prop 10.0; of the 164 courses by
    open water the nearest sea to a tee went from 36 wu over it to 10 wu off (Mauna Kea 3: 74.8% across its tee to
    flat, and the sea from 11.9 wu over the pad to 24.5 wu off). The price is steeper shoulders: courses with a spot
    steeper than 100% just off a pad went from 96 to 332, steeper than 200% from 5 to 80, steepest 620% (Manele,
    already 509% there, a natural cliff).
  - **Done since: gentler banks** (December 2026). The tees are as flat as before; a bank the leveling left steeper than
    0.6, and steeper than the hill was, is spread over up to 36 wu of the ground round it (`Terrain.EaseBanks`), and
    a pad close to a green, bunker or pond is built up to 2.5 wu nearer its level. Greens don't move; sand and ponds
    give way only where the bank against them would be steeper than 0.85, and a pond's bed stays under its water. Courses
    with a spot steeper than 100% just off a pad: 339 before, 149 now (98 have one in the ground as surveyed); steeper than 200%:
    84 before, 22 now. `CourseTool tees ... --steep <file>` lists the pads.
  - Left: pads the map draws over or right against a pond or bunker (Minnehaha, Streamsong, Portland), which have no
    room for a bank, and natural cliffs.
- **Done: the desert, boreal and tropical trees** (R4, the last three packs). `trees-desert` (saguaro, Joshua tree,
  desert fan palm, palo verde, velvet mesquite, ocotillo, Aleppo pine), `trees-boreal` (black and white spruce,
  tamarack, paper birch, balsam poplar) and `trees-tropical` (coconut and royal palm, banyan, monkeypod, ironwood;
  Florida and Hawaii share it). None of the new tree packs is published.
  - **Saguaros and Joshua trees play as columns** (`TreeForm.Column`): a stem that is solid to its top, with arms round
    it from `ColumnBottom` up that a ball mostly gets between (`ColumnArmsReach`) and comes off as off a trunk. Only the
    desert has them: 35% of the trees of their size and build (`CouldBeColumn`) that aren't palms. `PalmShare` is now
    30% in the desert. `TreeFactory` draws a plain saguaro where the pack isn't loaded.
  - **A short desert tree** (under 9 wu) is a conifer only if its survey says so: the crown guess made some little firs.
  - These change how desert courses play, so the forms are in those courses' fingerprints (25 of the 26 here; Black Mesa
    has no tree survey). No other course's fingerprint changed. No course file changed.
  - **Each where it grows:** saguaros in southern Arizona, Joshua trees round Las Vegas and the corner of Utah, and
    neither in New Mexico or west Texas, whose courses have no columns (nor palms, round Santa Fe, Albuquerque and
    Farmington: `TreeShape.LackingAt`). A species' `ranges` say where it's drawn (`TreeCatalog.Choose`). Florida's
    conifers are slash pines, with ironwoods only among them by the coast. The plain column drawn without the pack
    (and on Low) is a saguaro everywhere.
  - Not yet: an ironwood, like any conifer, has to fill the cone a ball meets, so it's neater than the real tree; mesquite and palo verde have one
    trunk, as every broadleaf does.
- **Done: the famous courses' landmarks** (open question 3, decided yes). Nine downloaded courses have a
  `tools/landmarks/<id>.json`, each landmark placed from the course's map and tree survey, OpenStreetMap or a
  public description to within about 10 m; `tools/landmarks/README.md` lists each with its source, and what was
  left out and why. Harbour Town's striped lighthouse behind the 18th (the survey had taken it for a 28 m tree, now
  cleared) and its Liberty Oak; Chambers Bay's Lone Fir; Cypress Point's headland trees as Monterey cypress; TPC
  Scottsdale's 16th stadium (six grandstands with crowds); TPC Sawgrass's 17th (a grandstand behind the tee,
  hospitality tents toward the 16th green); the National's windmill between the 2nd and 16th; and white lighthouses
  at Hokuala (Ninini Point) and Warwick, and Robertson's Windmill beside the Golden Horseshoe.
  - A lighthouse takes `"style": "white"` (`LandmarkProp.Style`, `PlacedProp.White`) for the plain white towers;
    without it, or in a version from before it, it's banded red and white as before.
  - `LandmarkFilesTests` holds that every file reads, names only props and species the packs have, and puts no tree
    or prop (nor most of an area) on a tee, fairway, green, bunker or water of its course where the course is on
    the PC. Georgia Pines' 18th-green leaderboard, rope line and big stand were on the mown ground and were moved off it.
  - `tools/landmarks/refresh-courses.ps1` puts the files into the courses' `course.json` without making them again,
    raising the version of each it changes; run on this PC's `courses/`, not published.
  - Harbour Town, Chambers Bay, Cypress Point, Scottsdale and Sawgrass now hash their trees into their fingerprint
    (named trees, stands and clear rings change which trees stand); the others have props only and keep theirs.
  - **Lighthouses stand as tall as the real ones** (`"height"` on the prop, in meters, 8 to 80; 18 without it, and in a
    version from before it): Harbour Town 27.4, Ninini Point 26.2, Warwick 15.5. A ball can hit the tower, so a height
    goes into the fingerprint, and those three courses have new ones.
  - **The Swilcan Bridge** at St Andrews. The map has it as a footpath (`golf=path`), which the importer leaves out, so
    a footbridge is now kept where the landmarks name it a stone bridge, and only there: no other course changes.
  - Not yet: 11 courses, fewer than the 15 hoped for, because few famous features are things the library has (statues,
    signs, baskets and bunkers aren't), and Kiawah's dunes and Pinehurst's wiregrass have nowhere to go in their maps.
    OpenStreetMap was searched round 36 more likely courses, and had nothing at one that could be used
    (`tools/landmarks/README.md`).

## Where things stand

| Area | Today | What's missing |
|---|---|---|
| Where a course is | `CoursePack.Place` ("Moulton, AL") and `Course.Frame` (latitude, longitude) | Nothing turns that into a region |
| Trees | Lidar survey gives each tree's place, height and crown, never its species. `TreeCatalog.Choose` picks a species by a hash of position; conifer or broadleaf is guessed from how slender the crown is | Seven species, all north Alabama (loblolly and shortleaf pine, redcedar, sweetgum, tulip poplar, water oak, white oak). No palms, cypress, spruce, aspen, saguaro |
| Tree packs | One, `trees-southeast`. Each pack has its own folder, and `ModelTrees` draws the pack of the course's region (`TreePacks`), or the first pack until that one exists | Only the first pack has been made |
| Turf | Colour constants in `Scenery.cs` and one texture set | The same green everywhere |
| Land around | `horizon.dem` and `horizon.cover` (NLCD classes) drawn by `HorizonGround` in fixed colours | Lower 48 only. Sea is a flat patch of colour: no ocean (both since done: R3, R6) |
| Sky | `SkyDome`, changed only by the weather setting | Same sun and haze at every latitude |
| Landmarks | `CourseLandmarks`: stone bridges, flower beds, named trees, stands, native grass, clear rings and props, from `tools/landmarks/<id>.json` (Georgia Pines and ten famous courses since), placed with the landmark editor; props and their crowds (L2) | Features with no prop (statues, signs, baskets) |
| Sound | Club, landing and crowd-reaction clips | No ambience at all; crowd reactions aren't tied to a place on the course |

## Part 1: regions

### 1.1 Decide each course's region

A `region` in `course.json`, written by `make-course.ps1`, chosen from the course's latitude and longitude.

- **Source:** the EPA's ecoregion map of North America (public domain, covers Alaska; Hawaii is one region by
  itself). Its Level II areas, about 50, are grouped by a table in the repo into about a dozen *game* regions.
  The lookup is a small grid file made once and kept in `tools/regions/`, so making a course needs no new download.
- **Game regions to start with:** Southeast pine and hardwood · Lowcountry and Gulf coast · Florida and tropics ·
  Northeast and Great Lakes hardwood · Prairie and plains · Rocky Mountain conifer · Desert Southwest ·
  California coast and oak · Pacific Northwest · Boreal (Alaska, northern Maine and Minnesota) · Hawaii ·
  Links (treeless coast, British Isles).
- **Override:** a `Region` column in the course list CSV and a `-Region` switch, for the course that sits on a
  boundary or is known for looking unlike its surroundings.
- Courses already made get their region from a one-off pass over `courses/*/course.json`: no re-fetching.

A region is one record (`Region.cs` in Core, data in a JSON file) holding everything below: its tree pack and
species mix, turf palette, land-cover palette, sky numbers, ambience.

### 1.2 Trees

1. **Let packs live side by side.** Each pack gets its own folder (`scenery/trees/<pack>/trees.json`) and
   `ModelTrees` loads the catalog of the course's region. Needed before a second pack can exist.
2. **`make-course.ps1` writes `scenery`** from the region, so every course asks for its pack.
3. **More packs, through the existing Blender pipeline** (`tools/trees`), each about 6 to 8 species:

   | Pack | Species |
   |---|---|
   | `trees-southeast` (exists) | loblolly, shortleaf, redcedar, sweetgum, tulip poplar, water oak, white oak |
   | `trees-coastal-south` | live oak with moss, sabal palmetto, slash pine, southern magnolia, bald cypress, wax myrtle |
   | `trees-tropical` | coconut palm, royal palm, banyan, monkeypod, ironwood |
   | `trees-northeast` | sugar maple, red oak, white pine, hemlock, paper birch, beech |
   | `trees-mountain` | ponderosa pine, lodgepole, Douglas fir, Engelmann spruce, quaking aspen, cottonwood |
   | `trees-desert` | saguaro, palo verde, mesquite, ocotillo, Joshua tree, fan palm |
   | `trees-pacific` | Monterey cypress, Monterey pine, coast live oak, eucalyptus, redwood, Sitka spruce |
   | `trees-boreal` | black spruce, white spruce, paper birch, tamarack, balsam poplar |

   Palms and cacti need a new generator in `treegen.py` (a trunk and a crown of fronds; ribbed columns), and a new
   shape in `TreeShape` so a ball meets them properly: a palm is a bare trunk with a small crown, which is very
   different to play under than an oak.
4. **A better guess at which species.** Position hash today. Cheap improvements, in order:
   - `horizon.cover` already says evergreen or deciduous forest at 30 m: use it beside the crown's slenderness.
   - Height: nothing in a region's mix should be drawn taller than the species grows.
   - Wet ground (beside mapped water, NLCD wetland): the region's wet species (bald cypress, cottonwood, tamarack).
   - Later, if wanted: the US Forest Service publishes maps of which species grow where across the lower 48
     (250 m cells). Sampled once per course at make time, it would set the mix per course instead of per region.
     Worth checking what it covers and its licence before counting on it.

### 1.3 Turf and the ground between holes

- **Palette per region** in place of the constants in `Scenery.cs`: deep green bentgrass in the north, brighter
  bermuda in the south, browned-off fescue rough on links and the plains.
- **What isn't mown isn't always grass.** Outside fairway, green and tee everything is rough today. With a
  region, ground that the land cover calls shrub or barren (and OpenStreetMap's `natural=sand`, `scrub`,
  `heath`, `beach`, `wetland`) becomes a native area: desert floor with rock and brush, dune sand with marram
  grass, pine straw under southeastern pines, marsh grass in the Lowcountry. This is a new lie in play, so it
  needs a line in the physics tuning as well as a texture.
- Two or three more ground texture sets (desert, dune sand, pine straw) alongside the four in `assets/ground/`.

### 1.4 The land around, and the ocean

- **Palette per region for `HorizonGround.ColorOf`**: the same "grass" class is green in Ohio and straw in Nevada.
- **Snow and treeline:** above a height that depends on latitude, forest thins to rock and then snow. Makes
  mountain courses and Alaska read at once, from data already in `horizon.dem`.
- **An ocean.** Where the land around ends in sea, draw a real water surface to the horizon (swell, a line of
  surf where it meets the shore from the elevation data) in place of a flat blue patch. This is the largest
  single piece for Pebble Beach, Kiawah, Bandon and Whistling Straits.
- **Coverage beyond the lower 48.** `fetch-horizon.ps1` reads the CONUS land-cover service. Alaska and Hawaii
  have their own NLCD products; the rest of the world would use the Copernicus 30 m elevation model and ESA
  WorldCover 10 m land cover, mapped onto the same `LandCover` classes. Both are free to use with attribution.

### 1.5 Sky, light and sound

- **Sun height from latitude** (and a low, long-shadowed sun in Alaska), haze by region (humid Southeast, clear
  desert), in `SkyDome`'s uniforms.
- **Ambience:** one loop per region (songbirds and cicadas, surf and gulls, wind over open ground, desert quiet),
  under the existing clips. The sound pack's `course_ambience.wav` and `wind.wav` are a start but are 20 s and
  don't loop cleanly; they need making again as loops.

## Part 2: signature landmarks

### 2.1 One way to place anything

`tools/landmarks/<id>.json` grows from two lists into a general description, still in latitude and longitude and
still carried in `course.json`:

```json
{
  "stoneBridges": [[33.5021, -82.0226]],
  "azaleas": [[[33.50, -82.02], "..."]],
  "props":  [{ "kind": "grandstand", "at": [35.057, -89.779], "facing": 140, "seats": 400, "crowd": true }],
  "trees":  [{ "species": "monterey-cypress", "at": [36.5665, -121.9498], "height": 9, "lean": 15 }],
  "areas":  [{ "kind": "stand", "species": "sabal-palmetto", "ring": ["..."], "count": 30 }],
  "clear":  [["a ring where the surveyed trees are taken out"]]
}
```

- **`props`**: an object from a shared library at a place, facing a way.
- **`trees`**: a named tree of a named species, replacing whatever the survey has there. This is the lone cypress.
- **`areas`**: fill a ring with something: flower beds (azaleas become one kind of several), a stand of one
  species whatever the region says, native grass.
- **`clear`**: remove surveyed trees where the lidar saw a grandstand or a building as one.

### 2.2 The prop library

A `landmarks` scenery pack, shared by every course, made in Blender like the trees: stone arch bridge (exists in
code), grandstand in three sizes, hospitality tent, leaderboard, TV tower, rope line with stakes, lighthouse,
windmill, covered bridge, a few clubhouse styles to stand in for the single extruded building. A ball should hit
the big ones, so each carries a simple shape for play, as trees do.

### 2.3 Crowds that react

- **Seeing them:** spectators as a few hundred instanced low-detail figures in the seats and along rope lines
  (one `MultiMesh`, a few idle motions offset per figure). Close to free to draw.
- **Hearing them:** each crowd is a place on the course, so its sound comes from there. The game already knows
  how a shot ended; a crowd within earshot of where the ball finished reacts:

  | What happened | Reaction |
  |---|---|
  | Holed out, or inside a few feet | Roar, figures stand |
  | On the green | Applause, scaled by how close |
  | Missed the green | Groan |
  | In the water | The boo (it's what the hole at TPC Southwind is asked for) |
  | Between shots | Murmur |

  The existing `Clap`, `Applause` and `Cheer` clips cover the top half; the sound pack's
  `disappointed_reaction` needs wiring in, and a murmur loop needs making.
- **A setting** to play any course with or without its crowds ("Tournament day").

### 2.4 Placing them without typing coordinates

Hand-writing latitude and longitude is what will keep landmarks to one course. A development-build **landmark
editor**: fly the camera over the course, pick a prop, click the ground, turn and nudge it, save. It writes
`tools/landmarks/<id>.json`. Without this, each course is an evening of trial and error; with it, minutes.

### 2.5 The four examples

| Hole | Needs | From |
|---|---|---|
| Georgia Pines 12: bridge and azaleas | Already there (stone bridge, azalea beds). Better with dogwood and tall loblolly behind the green | 2.1 `areas`, 1.2 |
| TPC Southwind 16: grandstands that cheer and boo | Grandstand prop, crowd figures, reactions | 2.2, 2.3 |
| Pebble Beach 7: lone cypress and ocean view | A named Monterey cypress, the ocean, cliff edge from the elevation data, the Pacific pack | 2.1 `trees`, 1.4, 1.2 |
| Kiawah Island: backdrop and palmettos | Lowcountry region (palmettos, live oaks, marsh), dunes as native area, the Atlantic | 1.1 to 1.4 |

Kiawah is in South Carolina, so by its place it gets the Lowcountry look. If the wish is for it to look
Hawaiian, that is the region override in 1.1: one word in the course list.

## Order of work

Sizes are rough: S a day or two, M about a week, L two or more.

| Step | What | Size | What it gives |
|---|---|---|---|
| R0 | `region` in `course.json`; the lookup grid; packs in their own folders; `make-course.ps1` writes `scenery`; one pass over existing courses | S | Nothing visible; everything after needs it |
| R1 | Region palettes: turf, land around, sky and sun height | S | Every course changes at once, with no new art. The cheapest big win |
| R2 | Native areas (desert, dunes, pine straw, marsh) as ground and as a lie | M | Desert and links courses stop being green wall to wall |
| R3 | The ocean, surf line, snow and treeline | M | Coastal and mountain courses |
| R4 | Tree packs, two at a time: coastal south and Pacific first (they serve the examples), then mountain, northeast, desert, boreal, tropical. Palm and cactus generators and play shapes | L | The trees are right |
| L1 | General landmark schema; named trees and areas; the landmark editor | M | Lone cypress, palmetto stands, any course's flower beds |
| L2 | The prop pack; grandstands, crowds and their reactions | L | Tournament holes |
| R5 | Ambience loops per region | S | It sounds like the place |
| R6 | Coverage beyond the lower 48 for the land around | M | Alaska, Hawaii, abroad |

R0 and R1 first: together they are a few days and answer the Alaska and Alabama question for all 400-odd courses.
After that the tree packs and the landmark work don't depend on each other and can go in either order.

## Open questions

1. **How many regions?** A dozen is proposed. Fewer is less art; more is truer. The tree packs are the cost.
2. **Species data:** is a per-region mix enough, or is the Forest Service's species map worth the extra step?
   Suggest regions first and looking at the result.
3. **Published under other names.** Georgia Pines is a real course under another name. Landmarks make a course
   more recognisable, which is the point, but it is also what the renaming was for. Worth deciding how close is
   too close before making many; keep logos, signs and real names out of the prop pack either way.
   **Decided: yes**, the downloaded famous courses get their landmarks, with no names, logos or signs (see Progress).
4. **iPad:** more species and crowds cost memory. The Low preset already swaps to simpler trees; crowds would be
   off there.
5. **Seasons** (autumn colour, dormant bermuda, snow on the course) aren't in this plan. The region record is
   the natural place for them later.
