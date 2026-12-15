# Graphics upgrade plan (handoff brief)

A brief for an AI coding agent (or a person) to take the 3D look of Grimes Golf up a level. It says what to build,
in what order, what must not change and how to show that each phase is done. The owner has already chosen the scope
below. Don't widen it; if a phase looks wrong once you're in the code, stop and ask.

## Contents

- [Where things stand](#where-things-stand)
- [Ground rules (all phases)](#ground-rules-all-phases)
- [Phase 0: Set up and capture a baseline](#phase-0-set-up-and-capture-a-baseline)
- [Phase 1: Distant terrain on the horizon](#phase-1-distant-terrain-on-the-horizon)
- [Phase 2: Trees made in Blender](#phase-2-trees-made-in-blender)
- [Phase 3: Moving clouds and weather in the sky](#phase-3-moving-clouds-and-weather-in-the-sky)
- [Phase 4: The ground up close](#phase-4-the-ground-up-close)
- [Phase 5: Water](#phase-5-water)
- [Phase 6: Props and life](#phase-6-props-and-life)
- [Phase 7: Delivering large assets from the cloud](#phase-7-delivering-large-assets-from-the-cloud)
- [The iPad](#the-ipad)
- [Out of scope](#out-of-scope)

## Where things stand

The game is Godot 4.7 (.NET, C#), Forward+ renderer. The world and its shaders are built in C# (shaders are GLSL
strings inside the `.cs` files); `Main.tscn` is just the root. Read `docs/development.md` (Code layout, Course data)
before starting.

Already in place, and not to be redone:

- **Presets** (`src/GrimesGolf.Godot/Graphics.cs`): Low / Medium / High / Ultra. These set MSAA and SMAA, shadow
  cascades and atlas size, SSAO, SSIL, SSR and near depth of field. TAA is off on purpose: it blurs the view while the
  camera chases the ball. Leave it off.
- **Environment** (`Scenery.AddSkyAndSun`): an HDRI panorama sky
  (`assets/sky/kloofendal_48d_partly_cloudy_puresky_4k.hdr`) with the sun fixed to match it (`SunRotationDegrees`),
  AgX tone mapping, glow, aerial-perspective fog and a generated color-grade LUT.
- **Cloud shadows** (`Scenery.CloudGlsl`): drifting noise patches. These are the global uniforms `cloud_noise` and
  `cloud_shadow`, which every ground shader multiplies by. They don't match any cloud in the sky today.
- **Ground** (`TerrainGround.cs`): a lidar heightmap mesh in chunks. It is colored by coverage textures (about 1 world
  unit per texel, edges B-spline filtered) and adds mowing stripes, collars, bunker lips and wet banks, plus one 2K
  grass photo and one 2K sand photo used as detail (`Scenery.TurfGlsl`). Past the modeled area (`OsmCourse.TerrainMargin`,
  200 wu past the course) a **flat apron** runs out to 4000 wu.
- **Grass**: GPU tufts in the rough (`GrassField.cs`) and blades round the resting ball (`GrassPatch.cs`).
- **Trees** (`TreeFactory.cs`, `LeafCards.cs`): built in code. There are two shapes, conifer and broadleaf; they are
  instanced per 120 wu chunk and switch to a cheap mesh at 230 wu. They use a noise-based foliage shader plus painted leaf
  cards, and go see-through when standing between the camera and the ball (`SeeThroughGlsl`).
- **Weather** (`WeatherLook.cs`): Mild / Hot / Cold / Wet. It tints the sun, haze and saturation; Wet adds rain
  particles and fog. The sky picture itself never changes.
- **Props** (`CourseWorld.cs`): tee markers, out-of-bounds stakes, yardage markers, bunker rakes and flagsticks
  (`Flagstick.cs`). Also impacts (`Impacts.cs`) and the ball (`BallLook.cs`).
- **Courses** (`CoursePack.cs`): a folder holding `course.json`, `map.osm`, `ground.dem` (USGS 3DEP via
  `tools/fetch-elevation.ps1`) and `trees.csv.gz` (lidar-surveyed trees via `tools/fetch-canopy.ps1`). Courses can be
  downloaded: zips plus `catalog.json` on a GitHub release (`CourseStore.cs`, `tools/publish-courses.ps1`), checked by
  SHA-256, with a 300 MB cap.

## Ground rules (all phases)

1. **What you see is what the ball plays.** Physics reads the same course data as the renderer: `Terrain`,
   `TreeField` and `TreeShape`. **No visual change may move where a ball can land, roll or hit a tree.** Trees in
   particular must stay inside the envelope in `src/GrimesGolf.Core/Course/TreeShape.cs`: a conifer's cone of tiers,
   or a broadleaf's egg-shaped crown at its share of the height, `Width` wide. If a new model can't fit, ask the owner
   before changing `TreeShape`. Changing it changes `CourseFingerprint`, and with it which PCs can play each other
   online.
2. **Render-only data stays out of the fingerprint.** New files such as the horizon DEM, textures and models must not
   feed `CourseFingerprint`. Two PCs with different graphics settings must still be able to play each other.
3. **Every new effect respects the presets.** Gate it on `Graphics.Current` and decide what Low, Medium, High and Ultra
   each get. Low should look no worse than it does today, and must not run slower.
4. **Offline and missing assets still work.** If a downloaded asset is missing, broken or not fetched yet, fall back to
   what's drawn today (procedural trees, the flat apron, the HDRI sky). The game must never fail to load a course
   because of graphics.
5. **Assets: CC0 or made here.** Use only public-domain (CC0) third-party assets, or ones generated by scripts in this
   repo. Record each in `assets/CREDITS.md`. Keep the generator scripts in the repo so the output can be rebuilt.
6. **Follow the code's conventions.** Every length is in **world units** (1 wu = 1.0936 yd; see "Units" in
   `docs/development.md`). The UI is US units and spelling only. Comments are `///` summaries in plain sentences that
   say why, matching the existing files. Keep shaders as GLSL strings next to their C#, as now, unless one gets too big
   to read.
7. **Tests stay green.** Run `dotnet build GrimesGolf.sln` and the three `dotnet test` projects (see
   `docs/development.md`). Add Core-side tests for anything new in `GrimesGolf.Core`, such as the horizon DEM reader and
   the asset manifest and cache.
8. **Update the docs.** Each phase updates `docs/development.md` (Course data, Code layout), the README feature list
   where players would notice, and `assets/CREDITS.md`.
9. **Commits.** Commit each phase separately, with before/after screenshots in the pull request description. Don't
   commit generated binaries over about 5 MB to git; see Phase 7 for where they go.

## Phase 0: Set up and capture a baseline

- Install Godot 4.7 .NET (Linux build) and Blender (4.x, headless works) in your environment. Bluetooth isn't built
  on Linux (see "Code layout" in `docs/development.md`), so the game runs there without a monitor.
- Capture baseline screenshots with the dev switches: `--course --hole=N --screenshot=file.png
  --screenshot-delay=8`, and `--demo-shots=1` for a mid-flight and a landing view. Take at least these views: tee on
  hole 1, a tee with trees close by, a green with a pond, a view toward the property edge, the range (`--range`), and
  Wet weather. Use the same views after every phase.
- If the container only has a software GPU, screenshots still work but frame rates mean nothing. Say so in the pull
  request and leave performance sign-off to the owner (the in-game `FrameRateMeter` on their PC).
- **Performance target:** on the owner's PC, no preset may lose more than about 10% of its frame rate overall, and
  High must stay at 60 fps or above at 1080p. Each phase's pull request lists what the owner should measure.

## Phase 1: Distant terrain on the horizon

**Goal:** past the course you see real hills and valleys (the land round Deer Run), not a flat plane fading into haze.

1. **Data.** Extend `tools/fetch-elevation.ps1` with a coarse mode, or add a `tools/fetch-horizon.ps1`. It should fetch
   3DEP elevation for a box about 3 to 5 km round the course at about 10 m cells (3DEP 1/3 arc-second covers all of the
   US), and save it as a new optional course file `horizon.dem` in the same `.dem` format (`ElevationGrid`). Keep it to
   a few MB.
2. **Land cover (for color).** Fetch a matching land-cover raster: NLCD (public domain, USGS/MRLC) or the canopy layer
   that `tools/fetch-canopy.py` already uses. Save it as `horizon-cover.png` (or a compact equivalent) so the skirt
   can be colored forest, field, water or developed. A bare green hill reads as fake. Distant tree models or impostor
   cards are **out of scope** for now; color and shading only.
3. **Load it.** Add `horizon.dem` and `horizon-cover.*` to `CoursePack` as optional, render-only files (not in
   `CourseFingerprint`, and not used by physics).
4. **Render it.** In `TerrainGround.cs`, replace `BuildApron` with a skirt mesh made from `horizon.dem`: a ring from
   the modeled ground's edge outward, with coarser cells further out. Blend heights into the edge of the modeled
   ground over about 50 wu so there's no step or seam. Inside the modeled area the skirt goes under the real ground (or
   leaves a hole there). Shade it with a cheap material: land-cover color, macro noise, the same cloud shadows and
   aerial-perspective fog. It doesn't cast shadows. Keep the flat apron as the fallback when the files are missing,
   and beyond the skirt's far edge.
5. **Tools.** `tools/make-course.ps1` fetches the horizon files for new courses. Fetch them for Deer Run and the
   practice greens' setting if one applies.

**Done when:** a tee shot toward the property edge shows terrain shaped like the real land, with no seam where the
modeled ground ends; courses without `horizon.dem` look as they do today; tests pass; the fingerprint for Deer Run is
unchanged.

## Phase 2: Trees made in Blender

**Goal:** trees that look like real north-Alabama trees up close, in mid-distance and far off, replacing the code-built
meshes.

**Tool: Blender, driven by Python (`bpy`), run headless** (`blender -b -P script.py -- args`). Of the tools
considered, this is the one an AI agent can drive well:

- SpeedTree is a licensed GUI app with no practical scripting for an agent.
- EZ-Tree (three.js) is scriptable, but its look is limited and it can't bake impostors or leaf textures.
- Blender is free, fully scriptable, renders its own leaf and bark textures, bakes impostor atlases, and exports glTF,
  which Godot imports natively. Write the branch generator in Python yourself (space colonization or a parametric
  L-system is enough) rather than depending on the Sapling add-on, so the whole pipeline is code in this repo.

Steps:

1. **Pipeline.** Put the generator under `tools/trees/`, with a `README.md` and one parameter file per species (JSON).
   Generate from a seed so trees can be rebuilt. One command builds every species.
2. **Species.** Pick about 3 conifers (for example loblolly pine, shortleaf pine, eastern redcedar) and 4 broadleaf
   trees (for example water oak, white oak, sweetgum, red maple or tulip poplar). Make 2 to 3 variants of each, so there
   are about 15 to 20 meshes in all.
3. **Leaves and bark.** Model a leaf or needle cluster in Blender and render it into a texture atlas: color with alpha,
   normal map, and a thickness map for translucency. Bark can be a CC0 set (Poly Haven or ambientCG; check the license
   on the page and record it) or generated in Blender.
4. **Levels of detail.** Each variant gets:
   - **LOD0**, about 15 to 40k triangles: trunk, branches and leaf cards, for up to about 80 wu.
   - **LOD1**, about 3 to 8k triangles, out to about 230 wu (`TreeFactory.DetailRange`).
   - **An octahedral impostor** (about 8×8 views into a 2K atlas with color and normals) beyond that. Bake it in
     Blender, and write a Godot impostor shader that picks and blends views by angle.
5. **Fit the physics envelope.** Scale and shape every variant so its crown sits inside `TreeShape`'s envelope for its
   kind: conifer tiers start at `TreeShape`'s share of the height, and a broadleaf crown is the egg. Write a check,
   either a small script or a test against the exported bounds, that fails if a variant pokes well outside. See ground
   rule 1.
6. **Placement.** In `TreeFactory`, keep the chunked MultiMesh layout and visibility-range cross-fades. Choose a
   species variant per tree from its position (deterministic, the way `TreeShape.IsConifer` decides conifers), with
   the survey's height and crown giving the scale and the existing per-tree tint applied. Woods (`TreeKind.Dense`)
   should favor the species that grow in stands.
7. **Shaders.** Write a foliage shader for the cards: alpha-scissor with alpha-to-coverage when MSAA is on,
   translucency from behind, and wind sway driven by the `CourseWind` direction and strength (gentle at the trunk,
   more at branch tips). Keep `SeeThroughGlsl` (trees between the camera and the ball dither out). Keep shadows:
   LOD0/LOD1 cast them, impostors cast them only on Ultra or not at all.
8. **Fallback.** Keep today's procedural trees as the fallback for Low, for the iPad and for when the tree assets
   haven't been downloaded (ground rule 4).

**Done when:** the views from Phase 0 show the new trees at every distance, with no visible pop at the LOD switches;
balls still hit trees where they're drawn (run the TreeField tests and fly a few `--demo-shots` into tree lines);
the fingerprint is unchanged; the owner has checked frame rates on High and Ultra.

## Phase 3: Moving clouds and weather in the sky

**Goal:** clouds that drift, cloud shadows on the ground that match the clouds overhead, and weather that changes the
sky itself. **No time of day:** the sun stays where it is (`SunRotationDegrees`), so shadows and the existing tuning
don't change.

1. **The sky.** Replace `PanoramaSkyMaterial` with a sky shader (`shader_type sky`) that has two parts:
   - **A clear-sky base.** Either an analytic atmosphere matched to the current sun and colors, or a cloudless CC0
     HDRI with the same sun position; Poly Haven has several. Record it in `assets/CREDITS.md`.
   - **A cloud layer on top.** At minimum a 2.5D layer: several octaves of noise on a dome at cloud height, lit from
     the sun side, with soft edges and a silver lining near the sun. On Ultra (High too, if it's affordable) it can be
     ray-marched volumetric cumulus.
2. **Shadows that match.** Drive the sky's clouds and the ground's `cloud_light` from the same source: the same
   noise (`cloud_noise` global), drift (`cloud_shadow.xy`, which follows the course wind) and coverage. A cloud's shadow
   then falls where that cloud is, projected along the sun direction. Today `CloudGlsl` uses the noise on the ground
   plane only; work out the projection from the cloud layer's height and the sun angle.
3. **Weather.** Extend `WeatherLook` to set cloud coverage, density and color through new globals:
   - **Mild:** fair-weather cumulus, as today.
   - **Hot:** fewer, higher clouds and a hazier horizon.
   - **Cold:** more clouds, flatter and grayer.
   - **Wet:** full overcast, low and dark, with the cloud-shadow pattern faded to an even dimness (there's no direct
     sun under overcast).

   Changing weather mid-round, if that happens, should blend over a few seconds rather than snap.
4. **Lighting from the sky.** Moving clouds change the sky's radiance, so update it cheaply: use the sky shader's
   cubemap pass with `process_mode` set for incremental or real-time radiance according to the preset, and low radiance
   sizes on Low and Medium (`Graphics` already sets `RadianceSize`). Make sure the sky's ambient light doesn't flicker.
5. **Fallback.** Low may keep a static sky (the current HDRI) if the shader costs too much there.

**Done when:** a 30-second capture (several `--screenshot` runs at different delays, or a short recording) shows
clouds drifting and their shadows moving across the ground in step; Wet is overcast in the sky, not just in the fog;
the sun direction and the course's shadows are unchanged.

## Phase 4: The ground up close

**Goal:** the ground holds up with the camera by the ball: each surface looks like itself, and the edges between them
look natural.

1. **One texture set per surface.** Give fairway (fine cut), rough, green (very fine, close-mown) and fringe their own
   CC0 texture sets: color, normal and roughness. Keep the "divide by its own average color" approach in
   `Scenery.TurfGlsl`, so each area's tuned color stays the tuned color. Use more than one sand set (bunker face and
   floor). Keep the anti-tiling double sample, and add a third macro sample or stochastic tiling if repeats still show
   from the tee.
2. **Height-blended edges.** Where rough meets fairway, and grass meets sand, blend by each texture's height map
   instead of a straight crossfade, so sand creeps between grass and grass edges look ragged. Keep the B-spline
   coverage edges as the base; this is detail on top.
3. **Divots and ball marks.** Where a full iron or wedge shot is played from the fairway or rough, leave a divot: a
   decal (or a small dark patch in a per-hole decal texture) at the strike point, facing the target, with a little
   turf thrown forward (`Impacts.cs` already sprays turf). Where a ball lands on a green from a full shot, leave a
   ball mark. These are visual only and cleared when the hole changes.
4. **Baked ambient occlusion and canopy shade.** At course load, compute a low-resolution AO texture from the heightmap
   (horizon-based, run once on a worker thread or in a compute shader), plus soft darkening under each surveyed
   tree's crown from `trees.csv.gz`. The ground shader multiplies by both. This grounds the trees and darkens hollows
   and bunker faces without relying on SSAO.
5. **Wet ground.** Under Wet weather, darken albedo and lower roughness on grass and sand, so the ground looks soaked
   and catches highlights. Add puddle patches in low spots if cheap (from the heightmap's local minima).

**Done when:** close views at the ball (fairway, rough, green, fringe, bunker) are clearly different surfaces with no
visible tiling; edges look natural up close and unchanged from the tee; divots and ball marks appear and clear; AO is
visible under trees and in hollows; Low is no slower than today.

## Phase 5: Water

**Goal:** ponds and creeks that look like water on every preset, not only where SSR works (High and Ultra).

1. **Depth.** Color and clarity by depth: clear near the bank where you see the bed (`pond_bed`), dark and opaque in
   the middle. Depth comes from the difference between the pond's level surface and the carved bed (`Terrain` knows
   both), baked into a texture at load, or from the depth buffer where the preset allows.
2. **Shoreline.** A thin band of foam or ripple along the water's edge (from the coverage texture's distance to the
   edge), plus wet, dark banks; `TerrainGround` already darkens banks, so build on it.
3. **Reflections that don't depend on SSR.** Fresnel reflection of the sky (the Phase 3 sky, so clouds show in ponds)
   on every preset. A cheap fake for the tree line, such as the skirt and treeline color reflected at the horizon, so
   ponds aren't sky-blue in front of woods. Keep SSR on High and Ultra on top.
4. **Surface.** Keep `water_normal`. Make wind affect ripple strength and direction (`CourseWind`), and make rain on
   Wet add ring ripples.
5. **Splash.** `Impacts.cs` already splashes; check it fits the new surface (ring color and foam).

**Done when:** the pond views from Phase 0 show depth, shoreline and reflections on Low through Ultra; rain shows on the
surface in Wet weather.

## Phase 6: Props and life

**Goal:** the course feels lived-in. **No golfer model.** Don't add a player character on the tee.

1. **New props** (made in Blender with the Phase 2 pipeline, or modeled in code if simple):
   - **Benches and ball washers** at tees, placed beside the tee box away from the line of play.
   - **A clubhouse and a cart barn**, placed from OSM building footprints where mapped (`building=*` inside or beside the
     course outline). Extrude each footprint to a sensible height with a roof, giving a generic clubhouse look. Keep
     them simple. (They were scenery only at first; a ball comes off them now, see development.md.)
   - **Optional:** trash cans, a water cooler, a starter's hut, cart path signs.

   Every prop sits outside the line of play and must not change physics. If one must block a ball, that is a rules
   change; ask first.
2. **Tee markers** (already there): improve their models if they look placeholder next to the new trees.
3. **Movement:**
   - The flag waves with the wind's strength and direction (`Flagstick.cs`), and droops in calm air.
   - Leaves blow off trees now and then in stronger wind.
   - A few birds fly as distant flocks, high over the trees now and then, with a sound from `SoundSynth` if fitting.
     They're cheap: a handful of animated cards or tiny meshes, and never between the camera and the ball.
4. **Placement data.** Anything placed by rule (benches beside tees, buildings from OSM) goes into `CourseWorld`
   behind a helper like the existing `AddTeeMarkers` and `AddRakes`.

**Done when:** each prop shows on Deer Run where it should, and none sits on a line of play; the flag moves with the
wind; birds and blowing leaves appear now and then without distracting.

## Phase 7: Delivering large assets from the cloud

**Recommendation: yes, it's feasible, and most of the system already exists.** `CourseStore` already downloads course
zips from a GitHub release, checks their SHA-256, unpacks them beside the real folder, proves they load and only then
swaps them in, with a 300 MB cap. Extend that rather than building something new. **Confirm this design with the owner
before starting the phase.**

Design:

1. **Two kinds of pack.**
   - **Course packs** (as now, per course): `course.json`, `map.osm`, `ground.dem`, `trees.csv.gz`, plus Phase 1's
     `horizon.dem` and `horizon-cover.*`.
   - **Scenery packs** (new, shared by every course): tree species, props and ground textures. A course's `course.json`
     lists the scenery packs it uses and at what minimum version, for example `"scenery": ["trees-southeast@3",
     "turf@2"]`. Trees and textures are then downloaded once, not once per course.
2. **Format.** Build scenery packs as **Godot resource packs (`.pck`)** with `godot --headless --export-pack`, from a
   separate small Godot project under `tools/scenery/`, and load them with `ProjectSettings.LoadResourcePack`. That keeps
   Godot's imported, GPU-compressed textures (BPTC/S3TC on desktop, ASTC on iPad), so build one pack per platform. The
   packs hold data only: no C# scripts, which a pack can't carry into an existing .NET assembly, and which iOS wouldn't
   allow anyway. Loading raw `.glb` with `GLTFDocument` at run time also works, but textures then arrive uncompressed
   and import more slowly; keep it as a fallback idea only.
3. **When to download.** Don't fetch on every load. Fetch once, cache in the data folder (beside downloaded courses),
   and re-fetch only when the catalog lists a higher version. Start the download when a course is picked in New Round,
   or from Get More Courses, with progress shown on `LoadingScreen`. If it isn't done, or fails, when the round starts,
   play with the fallbacks (ground rule 4) and swap in the real assets next time. 100 to 300 MB over a home connection
   is tens of seconds to a few minutes, too slow to wait for on every round, which is why the cache matters.
4. **Catalog.** Add scenery packs to `catalog.json` (raise its format number; older apps then refuse it cleanly, as
   `CourseCatalog` already does), each with file, bytes, SHA-256, platform and version. Reuse `CourseStore`'s
   hash-check, unpack and swap path. Add Core tests for the new catalog entries and for resolving a course's scenery
   dependencies.
5. **Hosting.** Stay on GitHub release assets for now: it's free, already wired up through `tools/publish-courses.ps1`
   and allows files up to 2 GB. If bandwidth or size grows, move to an S3-compatible bucket with free egress (Cloudflare
   R2) behind the same catalog URL; the app only needs the catalog's address to change. Extend
   `tools/publish-courses.ps1` (or add `publish-scenery.ps1`) to build and upload the packs.
6. **Repository.** Generated binaries (models, atlases, textures) aren't committed to git. The generator scripts and
   parameter files are. Build and publish outputs as release assets. Small textures the app needs without a download
   (the fallbacks) stay in `assets/` as now.
7. **Online play.** Render assets never feed `CourseFingerprint` (ground rule 2), so players with different scenery
   packs, or none, can still play each other.

**Done when:** a fresh install with no scenery packs plays Deer Run with the fallbacks, downloads the packs in the
background, and shows the new trees and textures on the next load; a corrupted download is rejected by its hash and
retried; Core tests cover the catalog and dependencies; `docs/development.md` explains publishing scenery packs.

## The iPad

The owner isn't upgrading the iPad's graphics now. Keep it as it is:

- The iPad build (`GG_IOS`, see "The iPad build" in `docs/development.md`) keeps today's procedural trees, flat apron
  and HDRI sky. Gate the new work on a platform check as well as `Graphics.Current`.
- Options for later, cheapest first:
  - Phase 1's skirt at its coarsest level (cheap everywhere).
  - Phase 2's LOD1 and impostors only, with no LOD0 and no cast shadows from impostors.
  - Phase 3's 2.5D cloud layer with a low radiance size.
  - ASTC scenery packs from Phase 7.

  Build an iPad pack only when the owner asks.

## Out of scope

Don't do these unless the owner asks:

- **Time of day** (moving the sun). The owner chose not to.
- **Tree-line impostor cards on the horizon.** Phase 1 is terrain and land-cover color only.
- **A golfer model on the tee**, or any player character.
- **TAA, FSR2 or other temporal upscalers.** They blur the moving camera; see the comment in `Graphics.cs`.
- **SDFGI and volumetric fog.** Fog was tried and grayed the view.
- **Moving to another engine.**
- **Any change to physics, course rules or `CourseFingerprint`.**
