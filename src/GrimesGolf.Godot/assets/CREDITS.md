# Asset credits

All assets here are CC0 (public domain): no attribution is required, but it's recorded for reference.

| File | Source | License |
|---|---|---|
| `sky/kloofendal_48d_partly_cloudy_puresky_4k.hdr` | [Poly Haven: Kloofendal 48d Partly Cloudy (Pure Sky)](https://polyhaven.com/a/kloofendal_48d_partly_cloudy_puresky), by Greg Zaal | CC0 |
| `ground/grass_color.jpg`, `ground/grass_normal.jpg` | [ambientCG: Grass 005](https://ambientcg.com/view?id=Grass005) (2K, Color and NormalGL) | CC0 |
| `ground/sand_color.jpg`, `ground/sand_normal.jpg` | [Poly Haven: Aerial Sand](https://polyhaven.com/a/aerial_sand) (2K, diffuse and normal GL) | CC0 |
| `ground/fine_color.jpg`, `ground/fine_normal.jpg` | [ambientCG: Grass 001](https://ambientcg.com/view?id=Grass001) (1K, Color and NormalGL) | CC0 |
| `ground/sandface_color.jpg`, `ground/sandface_normal.jpg` | [ambientCG: Ground 080](https://ambientcg.com/view?id=Ground080) (1K, Color and NormalGL) | CC0 |
| `ground/desert_color.jpg`, `ground/desert_normal.jpg` | [Poly Haven: Sandy Gravel 02](https://polyhaven.com/a/sandy_gravel_02), by Dario Barresi (1K, diffuse and normal GL) | CC0 |
| `ground/straw_color.jpg`, `ground/straw_normal.jpg` | [Poly Haven: Forest Ground 03](https://polyhaven.com/a/forrest_ground_03), by Rob Tuytel (1K, diffuse and normal GL) | CC0 |
| `ground/dune_color.jpg`, `ground/dune_normal.jpg` | [Poly Haven: Coast Sand 01](https://polyhaven.com/a/coast_sand_01), by Rob Tuytel (1K, diffuse and normal GL) | CC0 |
| `ground/marsh_color.jpg`, `ground/marsh_normal.jpg` | [Poly Haven: Grass Ground](https://polyhaven.com/a/grass_ground), by Charlotte Baglioni (1K, diffuse and normal GL) | CC0 |

Each course's `horizon.dem` and `horizon.cover` (the land around it) are fetched by `tools/fetch-horizon.ps1`. In the
lower 48 they come from the USGS 3D Elevation Program and the USGS Annual National Land Cover Database; in Alaska from
3DEP and the CEC North American Land Change Monitoring System 2010 land cover; in Hawaii from 3DEP and NOAA C-CAP
regional land cover. All of those are public domain. Outside the United States, and where those have gaps (out at sea,
over a border), the data comes from two sources that must be credited, and the course then shows the credit under the
hole's name, after the map's (it is stored in `horizon.cover`):

- **Copernicus DEM GLO-30**: "© DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under
  COPERNICUS by the European Union and ESA; all rights reserved." Free to use and redistribute under the Copernicus DEM
  licence.
- **ESA WorldCover 2021** (CC BY 4.0): "© ESA WorldCover project 2021 / Contains modified Copernicus Sentinel data
  (2021) processed by ESA WorldCover consortium." Its classes are mapped onto NLCD's (tables in `tools/GeoRaster.cs`).

The course tools' import check (`CourseTool scorecard`, see `docs/development.md`) compares each course with its
published scorecard from [OpenGolfAPI](https://opengolfapi.org): "© OpenStreetMap contributors (ODbL 1.0) via
OpenGolfAPI". It's saved beside the course as `scorecard.json`, with that credit in it. Where the card fits the course
(matched surely, and looking like it), the game shows its tee names, yardages, ratings and slopes (Game Setup's tees,
the hole card and the scorecard), with the line "Yardages, rating and slope © OpenStreetMap contributors (ODbL 1.0)
via OpenGolfAPI" beside them and in the course's credits on the hole card; a published course carries a copy of the
card in its `course.json`. The game never plays from it.

A course with a sea beside it also keeps the coast as a surveyed line in its `horizon.cover` (fetched by
`CourseTool shore`; see `Shore.cs`), which puts the sea's edge where the shore is:

- **NOAA Continually Updated Shoreline Product (CUSP)**, National Geodetic Survey, in the United States: public domain
  (U.S. government). Not required, but credited as a courtesy: such a course shows "Shoreline: NOAA National Geodetic
  Survey, Continually Updated Shoreline Product" under the hole's name, stored with the line.
- **OpenStreetMap's coastline** (© OpenStreetMap contributors, ODbL) elsewhere, or where CUSP has no line: covered by
  the map's own credit, which every course already shows.

Each course's `ground.dem` and `trees.csv.gz` come from the USGS 3D Elevation Program (its elevation service and its
lidar), public domain. Where 3DEP has no lidar over a course (or only a much older survey), and where its elevation
service has only coarse data, they come from NOAA instead (`tools/fetch-canopy.py`), public domain too (U.S.
government) and credited as a courtesy in the first line of the course's `trees.csv.gz`, as 3DEP's survey is:

- **NOAA Office for Coastal Management, Digital Coast lidar** (the public bucket `noaa-nos-coastal-lidar-pds`): "Lidar:
  NOAA Office for Coastal Management, Digital Coast (dataset N, year)". Its ground returns are also the course's
  ground where the elevation service is coarse.
- **NOAA C-CAP High Resolution Land Cover** (1 m tree canopy, NOAA's image service), where no lidar covers a course:
  "Tree canopy: NOAA Office for Coastal Management, C-CAP High Resolution Land Cover". Those trees are estimated (placed
  over the canopy, heights a regional default), and the file says so.

`home/*.jpg` (the home screen's pictures) are screenshots of the app itself, one hole from each of five courses (taken
with `--scenery-only`, see `Main.cs`): the courses are mapped from OpenStreetMap (© OpenStreetMap contributors, ODbL)
with USGS 3DEP elevation and trees, as the courses themselves are.

The sky on Medium and up is drawn by a shader (`SkyDome.cs`); the Kloofendal photograph above is the Low preset's and the iPad's sky. The built-in trees are generated in code (`TreeFactory.cs`); the modeled ones are described below.

`sounds/*` (club strikes, the ball landing on each kind of ground, a tree, the cup and the crowd) are from the "Golf
Simulator Audio Starter Pack": original procedural synthesis, not field recordings and with no third-party samples
(48 kHz, 16-bit, mono), free to use and modify with no attribution requested. `SoundClips` (in `SoundSynth.cs`) says
which clip is which sound. The Ready chime is made in code (`SoundSynth.cs`).

## Tree models (`scenery/trees/<pack>`, not kept in git)

Made by `tools/trees/build.ps1` (see `tools/trees/README.md`): every tree, leaf texture and far-off picture is
modeled and rendered by the scripts there with [Blender](https://www.blender.org), from the numbers in
`tools/trees/species`. Nothing is taken from elsewhere except the bark photos:

| File | Source | License |
| --- | --- | --- |
| `bark/furrowed.jpg` | [ambientCG Bark001](https://ambientcg.com/view?id=Bark001) (color map) | CC0 |
| `bark/plated.jpg` | [ambientCG Bark014](https://ambientcg.com/view?id=Bark014) (color map) | CC0 |
| `bark/stringy.jpg` | [ambientCG Bark012](https://ambientcg.com/view?id=Bark012) (color map) | CC0 |
| `bark/smooth.jpg` | [ambientCG Bark007](https://ambientcg.com/view?id=Bark007) (color map) | CC0 |
| `bark/eyed.jpg` | [ambientCG Bark005](https://ambientcg.com/view?id=Bark005) (color map) | CC0 |
| `bark/papery.jpg`, `bark/areoles.jpg` | Drawn by `tools/trees/barkgen.py` | Our own |
