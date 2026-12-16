# More data sources for course making

A list of data sources came up (from the sources Zomma Golf credits): OpenStreetMap, OpenGolfAPI, USDA NAIP, USGS 3DEP,
NOAA Digital Coast and SatlasPretrain. This is what the course tools take from each now, and a plan for the rest.

## What's used now

| Source | Used? | For |
| --- | --- | --- |
| **OpenStreetMap** | Yes, the backbone | Every hole's layout: tees, fairways, greens, bunkers, water, cart paths, woods, buildings (`map.osm`, by Overpass: `find-course.ps1`, `overpass-local.ps1`). Every building footprint round the course (`fetch-buildings.py` → `buildings.json`, D4) |
| **USGS 3DEP** | Yes, twice | Ground elevation (`fetch-elevation.ps1` → `ground.dem`; lidar-grade about 1 m where flown) and the trees (`fetch-canopy.py`: canopy height from the lidar point clouds → `trees.csv.gz`), and the buildings' heights and the buildings OSM lacks from the same point clouds' class 6 (`fetch-buildings.py` → `buildings.json`, D4). Also the land around in Alaska (`fetch-horizon.ps1`) |
| **NOAA Digital Coast** | Yes | C-CAP land cover is the land around in Hawaii (`fetch-horizon.ps1 -Source hawaii`, `GeoRaster.Cover.FromCcap`). The coastal lidar for trees and coarse ground where 3DEP has none or is old, and C-CAP's 1 m canopy for estimated trees where there's no lidar (`fetch-canopy.py`) |
| **OpenGolfAPI** | For checking, and shown | Each course's published scorecard (`scorecard.json`, by `CourseTool scorecard`), to check the import, and its tee names, yardages, ratings and slopes in the game where it fits (D1) |
| **USDA NAIP** | No | |
| **SatlasPretrain** | No | |

The land around in the lower 48 comes from the NLCD (MRLC), abroad from Copernicus GLO-30 and ESA WorldCover, and in
Alaska from the CEC's 2010 land cover, none of which are on the list.

## The Zomma Golf comparison

The suggestion was to fetch Zomma's `geo.json` for each of our courses and compare. That isn't workable as it stands:

- `https://zommagolf.com/courses/ak/anchorage-golf-course/geo.json` (and the course page and `/terms`) answer
  automated requests with **403 Forbidden**. Their robots.txt allows assistants to read the site but says bulk reuse
  of the data is "not a use we grant" and points at terms that couldn't be read. Downloading it for 400+ courses
  shouldn't happen without their say-so.
- Their geometry is almost certainly OpenStreetMap again (they credit it first), so a comparison would mostly measure
  how much newer their copy of OSM is than ours.

What gets the same answer without them:

1. **Compare against today's OSM.** Each course's `map.osm` is a snapshot from when it was made. A `tools/osm-diff.ps1`
   fetches the box again and reports per hole what was added, moved or deleted since (greens, bunkers, tees,
   fairways), so courses whose mapping has improved can be remade. Cheap, and the likeliest real gain.
2. **Compare against OpenGolfAPI** (below): its scorecards are independent of the geometry, which is what finds holes
   that are wrong rather than just old.
3. If a comparison with Zomma itself is still wanted, ask them for an export or an API key; their robots.txt names
   an `/api/mcp` path, which suggests they have one.

## Plan for the unused sources

In order of value for the effort.

### D1. OpenGolfAPI: scorecards to check the import (small)

**What it has:** every US course (about 16,800), with hole-by-hole par, yardage per tee, tee ratings and slopes,
architect, and NOAA climate normals; geometry from OSM. ODbL 1.0 (the same as OSM; credit "© OpenStreetMap
contributors (ODbL 1.0) via OpenGolfAPI"). Reads need no key (`https://api.opengolfapi.org/v1/courses/search?q=…`,
spec at `/openapi.json`). Rate limits aren't stated: requests go one at a time, cached, with a generic user agent.

**Use:**

- This is the ROADMAP's **import check** ("compare the OpenStreetMap import log with the course's published
  scorecard and flag mismatched pars or yardages, or holes that are probably out of order"), without needing an AI
  or a hand-found scorecard. A `CourseTool scorecard <id>` matches the course (name + location), fetches its card,
  and reports per hole: par (ours vs. theirs), length from each tee (ours measured along the line of play), and holes
  whose lengths fit a different number better (out of order).
- Fill what OSM leaves out: tee names and colors, yardages for the tee picker, the course rating and slope for the
  handicap side of scoring.
- Climate normals as the default weather for a course (wind and temperature by month) once weather follows the place.
- Stores what it used beside the course (`scorecard.json`), so the check and the game don't need the API again.

**Done when:** every local course has a report; the ones with pars that disagree are listed for a look; `course.json`
can carry tee yardages and rating/slope from it.

**Progress (December 2026):** `CourseTool scorecard` is built (see "Checking a course against its scorecard" in
`docs/development.md`; the comparison is `Scorecard.cs`, tested in `ScorecardTests`). The report over the 419 local
courses is `docs/scorecard-check.md`, and what it flagged has been gone through (the report's last part says what was
decided on each course, and why):

- 410 matched and checked; 9 matched only loosely, and OpenGolfAPI has no right card near for them.
- Pars: 84 courses (258 holes) disagreed at first. About a quarter of the holes were cards with pars that can't be
  right, which the check now leaves out; 54 courses had wrong par tags on the map, now fixed (`tools/hole-fixes`); 21
  courses (90 holes) are left, mostly wrong cards.
- Order: five courses fit their card with the nines swapped. The map was wrong at DuPont Championship, Caves Valley and
  Buffalo Dunes (fixed), the card at Great River and Forest Ridge. Grand Bear's 3 and 4 were swapped (fixed), and both
  Pinehurst courses' numbers weren't read (fixed in the import). 122 courses are still flagged; the walks from green to
  tee say the map's order is right, so nearly all are lengths that match by chance.
- 30 cards (39 at first) don't look like our course, mostly OpenGolfAPI giving one card for a club of several courses,
  or mixing up two cards.
- Holes played backwards: fixed in the import, 222 holes on 53 courses (see `docs/scorecard-check.md`).
- Left over: Atkinson and Souris Valley have a par-3 course's holes mixed in.
- Hole lengths agree well where the card is right: ours are 3 yd shorter than the back tees on the median, 17 yd apart
  on average.

The game now shows the card where it fits (items 3 and 4; see "The scorecard in the game" in `docs/development.md`):
338 of the 410 cards pass (matched surely, not doubtful, numbered as ours), and each of our blue, white and red tees
takes the card's tee set that fits it, with its name (and its tee markers' color), rating and slope, and its yardage on each hole where it agrees
with ours. It shows on Game Setup's tee buttons, the hole card and the scorecard, with the credit. The published zip
couldn't take `scorecard.json` (every app so far refuses a zip with a file it doesn't know, and the catalog has no
per-course minimum app version), so a published course carries the card in its `course.json` under `scorecard`,
which every version passes over if it doesn't know it; no zip change was needed. The app now also passes over unknown
files in a zip rather than refusing it, for later. Neither the file nor the copy is in the fingerprint. Climate normals are saved in
`scorecard.json` for when weather follows the place. OpenGolfAPI allows 500 requests a day without a key: the run
took about 470 (one state list per state, then one card per course), so a full refresh from nothing is a day's
allowance.

### D2. NOAA Digital Coast: the shoreline and coastal lidar (medium)

**Use:**

- **Shoreline vectors** (NOAA's Continually Updated Shoreline Product, or the medium-resolution shoreline) to cut the
  sea's edge. The sea is found today from 30 m land cover, which is why the shore next to a tee is blocky. A real
  shoreline line, clipped against the land cover, gives a smooth edge in play and in drawing (`SeaSheet.Find` takes
  the line where it has one; the fingerprint changes for the ~160 sea courses).
- **Coastal topobathy lidar** where 3DEP has none or is old (parts of Hawaii, island courses, some coasts). The same
  Entwine/LAZ path `fetch-canopy.py` already reads, pointed at NOAA's bucket, for elevation and trees.
- **C-CAP high-resolution (1 m) land cover** where it exists: tree canopy and impervious cover at 1 m, for the trees on
  courses without lidar and for the land just outside the course boundary.

**Done when:** the Mauna Kea, Pebble Beach and Kiawah shorelines follow the coast within a few meters in a screenshot;
the sea test (`SceneryInPlayTests`) covers a shoreline-cut sea.

**Progress (December 2026): the shoreline, the coastal lidar and the 1 m canopy are done.**

- Source: CUSP, read from the zoom-15 vector tiles NOAA's Shoreline Data Explorer draws
  (`nsde.ngs.noaa.gov/cusp/tiles/{z}/{x}/{y}.pbf`): the full survey detail, fetched by tile, and quick to cache. NOAA's
  WFS refuses requests (403), and the one ArcGIS copy found covers New York only. The medium-resolution shoreline is
  too coarse to beat the cover's 30 m cells. OpenStreetMap's `natural=coastline` (Overpass) stands in outside the US
  and where CUSP has nothing. Breakwaters, jetties, groins and piers are left out.
- Stored: in `horizon.cover`, after the cells and the credit (a `SHORE1` section: source, credit, box, lines as
  1e-7° steps). Older apps stop reading before it. Load never fetches. Without the section, the sea is the cover's
  as before. `CourseTool shore` adds it (`make-course.ps1` runs it for new courses).
- Play and drawing: `ShoreField` (4 wu grid over the ground and 250 wu round it) gives `Sea` a distance from the line.
  The one `SeaSheet` stops 8 wu inland of the line instead of 60 wu from the cover's shore. The ocean's surf and edge
  follow it. Tee clearance is taken from it. The line moves the cover's shore at most 90 wu.
- Local courses: of the 160 with a sea, 71 got a CUSP line. 89 got none: most of those "seas" are big lakes and
  rivers, which CUSP and OSM coastline don't cover. No course was outside the US. The fingerprint changed for 58
  courses. The other 13 with a line keep theirs, because the line stays farther from the course than the field reaches.
- Checked by eye: Mauna Kea 3, Cypress Point 16 and Kiawah 18. At Mauna Kea the band of checkered foam offshore is
  gone, and the bay by the 3rd tee follows the coast. At Cypress the surf runs along the beach and the foot of the
  cliffs, instead of in patches mid-water. At Kiawah the stepped foam among the dune trees is gone. Two things are
  left as they were. Kiawah's wide beach stays dry at the drawn sea level, since the ground there is above the water
  sheet. Kiawah's trees in the water are the tree layer's.
- Fixed since: the line is high water, the modeled ground's sea the tide the lidar was flown at. At Kiawah 18 the
  sand at the line is 1.7 wu above the sheet, a 65 wu dry flat in front of it. Where a line runs over a beach (some 80
  wu of it gentler than 0.12), the one sheet is now raised to the height a quarter of the beach's line points are below
  (never lowered, at most 2.5 wu: `SeaSheet.BeachHeight`). The water reaches the line in play and drawn alike; cliffs
  and rocks keep the survey's level. Of the 58 local courses with a line, 23 were raised (Kiawah 1.5 wu, Seminole 1.9,
  Chambers Bay and Samoset the most, 2.5). The new in-bounds water is beach seaward of the line, inside the course's
  outline. No surveyed tree now stands in the sheet's water or within 2 wu of it (`Course.InSea`, on `StandingTrees`,
  so what is drawn and what a ball meets agree; named trees stay). The trees the scenery plants on a course with no
  survey (Kiawah's, which were the ones in the water) keep 12 wu off it. Before, 766 surveyed trees on 25 courses stood
  in a sheet's water, lakes' included (144 at each Lawsonia course, 79 at Golden Nugget, 68 at Coeur d'Alene, 63 at
  Mauna Lani). The fingerprint changed for 26 courses: the 23 raised, and Cypress Point, Harbour Town and Hokuala,
  whose landmarks change their trees and so make the standing trees part of it.
- Checked by eye since: Kiawah 18 again, Pebble Beach 7 and 18 (made locally for the check, not published), Seminole
  14, Whistling Straits 7, Bandon Dunes 4, Monterey Peninsula Shore 9, Maidstone 15, Mauna Lani 10, Kiva Dunes 2. The
  shore follows the coast on all of them. Noted then, and since fixed (below): the beach above the water is drawn as the course's rough (the
  modeled ground has no sand color for a beach); seen from high above, the surf's foam breaks into squares (the
  noise it's cut from is too fine to draw from there); offshore, some courses show a straight seam in the water's
  color (Whistling Straits, Seminole, as at Mauna Kea); and where there's no survey, the planted woods run right up
  to the beach on bluffs that are grass and gorse (Bandon).
- **Those notes, and the lakes** (December 2026):
  - **Inland lakes and rivers: done.** `CourseTool shore` falls back to OpenStreetMap's water areas (`--source=water`)
    where neither CUSP nor the coastline has a line. Of the 80 courses with a lake or river for a sea, 32 got a line;
    the rest have none mapped near enough and keep the cover's shore (none of them loses in-bounds ground to it).
    A lake's sheet lies 0.2 wu above the survey's water, not 0.5, with no tide, beach or surf. Seven courses lost
    ground in bounds. Most of their wet area is the lake itself, inside the mapped boundary; the dry ground lost went
    from 19,712 to 2,640 m2, and the water inland of the shore from 54,080 to 8,768 m2. Victoria National has no sea: its
    water was a pond's sheet, fixed under D4.
  - **Beach sand: done.** The low, gentle sand between a surveyed coast and the dunes (`SeaSheet.IsBeach`) is drawn as
    sand and plays as waste. Its edge is a little stepped from straight above (Mauna Kea).
  - **Foam from high above: done.** The noise softens into its average before it is too fine to draw.
  - **Offshore: done.** The straight seam and the squared corner of surf were the edge of the box the tees' clearance
    was worked out in; it now lets go smoothly. The ring of surf was round a false islet (up to a dozen cover cells, nowhere over
    1 wu above the water), now dropped. Checked at Mauna Kea, Whistling Straits and Seminole.
  - **Planted woods on bluffs: nothing to change.** Every coastal course with a NOAA line has a tree survey now, so none
    is planted.

The lidar and the 1 m canopy:

- Counted first: of the 418 local courses, 141 had no `trees.csv.gz` and 31 had only coarse elevation (the 3DEP
  service's 10 m or 1/3 arc-second models over most of the box). The biggest cause was ours, not a missing survey: the
  USGS bucket names 91 of those courses' surveys differently from The National Map (`USGS_LPC_<unit>_LAS_<year>`).
  `fetch-canopy.py` now reads the bucket's own list. 17 more had lidar only from NOAA, and 33 had none at all.
- Sources: NOAA's Digital Coast lidar as Entwine point tiles in the public bucket `noaa-nos-coastal-lidar-pds`
  (`entwine/geoid18/<id>/ept.json` and the other datums), found from NOAA's STAC list of them
  (`entwine/stac/noaa_item_collection.json`, 1,003 sets, nearly all in UTM). NOAA's footprint service needs a token,
  so the outlines come from that list. It's taken where 3DEP has no survey or NOAA's is six or more years newer. For
  the canopy: C-CAP's high resolution canopy image service
  (`coast.noaa.gov/arcgis/rest/services/Landcover/CCAP_High_Resolution_Canopy/ImageServer`; 1 tree canopy, 2 scrub).
  The statewide downloads are zips of up to 2.5 GB that can't be read in part, so they aren't used.
- Ground: where the service is coarse, the survey's ground returns go into `ground.dem` (the service's heights
  elsewhere, eased together, the lidar moved to meet the service's: the median shift was under a world unit).
- Estimated trees: where no lidar covers a course, one tree per patch of C-CAP canopy and one every 7 wu in woods,
  heights a regional default, marked `# estimated:` in the file's comments. The same fills the part of the box a lidar
  survey has no points in (Hokuala's NOAA set covers only 52% of it, and stops short of the 3rd hole).
- Local courses (`update-lidar.ps1`): 120 changed, each with a new version and fingerprint. 80 got trees from 3DEP,
  25 from NOAA (7 of them where NOAA's survey is much newer: Fishers Island, Friar's Head, National Golf Links,
  Sebonack, Kiawah, Inverness, Royal New Kent), 8 estimated from C-CAP. 28 got the lidar's ground: 21 of them along
  with their trees, 7 courses that already had trees.
- The 28 left without trees then have them now, but for Black Mesa (10 of these have no lidar, 18 do):
  - 18 from 3DEP, whose sets are in the bucket though The National Map doesn't list them, or lists a newer one that
    isn't: found by their bounds (`usgs_by_bounds`). Coral Canyon's covers 3% of the box; WorldCover fills the rest.
  - 10 estimated from ESA WorldCover's 10 m tree cover, C-CAP having none there: both at Las Campanas, Stock Farm, Shoal
    Creek, Fields Ranch East, Hawktree, Black Mesa and the three around Rapid City and Hot Springs. Black Mesa's few all
    lie beyond the course, so it is as it was and its scenery plants its own. Estimated heights are a regional guess.
  - Stock Farm's trees can't be measured from the first returns less the elevation model: its one published survey has
    0.007 points per square world unit over the course.
  - Dancing Rabbit and Firekeeper have lidar now, so their coarse ground could come from it too (`update-lidar.ps1`
    does that for courses whose elevation is coarse). Not done.
- 24 more courses had trees on only part of them, their survey stopping part way across (Aronimink had none on its holes;
  Merion East, Muirfield Village, Stanwich, English Turn and others). Aronimink's come from another survey that covers it;
  the other 23 have lidar where there is some, and estimates from C-CAP or WorldCover for the rest.
  - Estimated trees stray into play (woods drawn to 10 m, crowns over a fairway), so in these and the 28 above those on a
    fairway, green, tee, bunker or water were taken out (the 23 only), and those within 12 m of a hole's line (all). This
    was done once, to the local `trees.csv.gz` files: **`fetch-canopy.py` doesn't do it, so fetching again brings them back.**
  - The earlier estimated courses with the most trees near their lines (20 to 40 per km of hole; a lidar course's median
    is 6) were cleared the same way, within 12 m: Sugarloaf, Taconic, Hokuala, Salish Cliffs and Sunday River.
- Not used: NAIP (D3), which would place the estimated trees better.
- Checked by eye: Mid Pines 1, Hokuala 3, Sugarloaf 1 and Pinehurst No. 2's 1st, before and after. Each fairway is
  lined by its woods instead of planted trees. The tees stay clear, since `Course.StandingTrees` clears every tree
  near a tee at load, whatever its source.

### D3. USDA NAIP: aerial photographs (medium to large, in steps)

**What it has:** public-domain aerial photographs of the lower 48, 0.6 m (recent years) in red, green, blue and
near-infrared, flown every two to three years. Free on AWS and Microsoft's Planetary Computer as cloud-optimized
GeoTIFFs.

**Use, in order:**

1. **Trees where there's no lidar.** Some courses have no lidar survey, or one too old to trust (the first step is
   counting them). Vegetation index from the
   near-infrared (NDVI) plus texture finds canopy; tree tops are spaced by canopy size. Also a second opinion on lidar
   that predates construction (trees cut since show as grass in the photo).
2. **Checking OSM's shapes.** Bunkers (bright sand), water (dark, near-infrared low) and greens (smooth, high NDVI)
   found in the photo, compared with OSM's polygons; a report of shapes that are missing, moved or the wrong size.
   This is the same kind of report as `osm-diff`, and it finds mistakes no newer copy of OSM would.
3. **Colors of the ground.** The color of the rough, native areas and waste ground per course (sampled from the photo
   by surface) instead of one color per region: desert courses tan, links courses straw.
4. **A picture for the course list and the map** (the hole view in the menu), cropped to the course boundary.

**Done when:** step 1 adds trees to the courses without lidar, checked by screenshot against the photo; step 2's
report runs over every local course.

### D4. More from USGS 3DEP (small)

Already the main source. Two cheap extras from the point clouds `fetch-canopy.py` downloads anyway:

- **Buildings** (lidar class 6) with their heights: the clubhouse, houses along the fairway and the halfway house as
  boxes of the right size, where OSM has only a footprint or nothing.
- **Hydro-flattened water levels:** the lake and pond surfaces' heights from the lidar, so water sits at its real
  level instead of the lowest ground point of the polygon.

**Progress (December 2026): buildings with their heights are done.** `tools/fetch-buildings.py` writes each course's
`buildings.json` (see "Buildings and their heights" in development.md).

- Sources: the course's own lidar survey (the one its trees came from, 3DEP or NOAA's), class 6 and class 2 returns
  read down to about 2 points a square world unit (1 lost 49 of Bay Hill's 899 measurements), and OpenStreetMap's
  `building=*` footprints. `map.osm` keeps only the golf features (0 to 5 buildings a course), so the footprints round
  the course are asked of the Overpass API (generic user agent, cached a month). Nothing new to credit: OSM is credited
  already, and NOAA's survey credit is written into the file.
- Heights: above the median ground 1.5 to 6 wu outside the footprint, from the building returns more than 0.7 wu inside
  it. The eave is their 5th percentile, the top their 98th. Evidence: on Bay Hill's 1,526 pitched roofs, the 5th
  percentile is the eave the roof's slope runs down to (median 0.03 wu below it; the 10th is 0.14 above, the 2nd 0.16
  below); the 98th is 0.12 below the highest return (the 99th and max take chimneys and trees). At The Park West Palm
  (693 pitched, 283 flat by their tags) the flat roofs' spread is 0.37 wu, the pitched 1.35, with a dip in the
  histogram near 1: a top within 1 wu of the eave is a flat roof. Where the lidar has under 8 returns or 30% cover in
  a footprint, OSM's `height` / `building:levels` (3 wu a storey) / `roof:shape=flat` are used; else the game guesses
  as before.
- Buildings OSM lacks: 1 m cells of building returns, closed over a cell's gap, in connected pieces of 40 square wu or
  more, 2.5 wu tall or more, not on an OSM footprint. Each is outlined as its smallest rectangle (any way round) where
  it fills 72% of it, else that rectangle with up to two empty corners notched out (L and T shapes). Traced outlines
  were tried first and looked ragged. The game leaves out any whose middle is on a tee, green, fringe, fairway, bunker
  or water.
- Stored: `buildings.json` beside the course, and in a published course in its zipped `course.json` under `buildings`
  (as the scorecard is), so the zip keeps its six files and older apps download it as before and pass over the key.
  It's part of the fingerprint since buildings came into play (below). A course's next version carries it (`update-buildings.ps1 -RaiseVersion`); no
  version was raised here.
- Drawn: `Props.Buildings`, three meshes (walls, trim, roof) per 250 wu tile, each building its own wall and roof
  colour. Measured heights give the eave and ridge; a flat roof gets a parapet; the ridge runs along the building's
  long side. Trees from the scenery and native scatter keep off the footprints.
- Local courses (`update-buildings.ps1`, all 419): 416 have a `buildings.json` (3 have no building near them). 97,519
  OSM buildings written (69 at Newport, run by hand), 19,934 of them measured by the lidar and 6,458 from their tags;
  9,896 more found by the lidar alone (the most at TPC Sawgrass, 1,523, and Medinah, 556). Counting each club once
  (392): 90,984 OSM buildings, 15,748 measured, 6,196 found. Only 78 courses (66 clubs) have a survey with buildings
  classified. 307 courses' surveys have none (Newport's among them): 3DEP's base specification doesn't ask for class
  6, and the root nodes of Oakland County's, Ohio's and King County's surveys hold classes 1, 2, 7, 9, 17, 18 and 20
  only. 34 courses have no survey at all. So most courses got OSM's footprints round them (where before they had
  none), heights from tags where OSM has them, and the game's guess otherwise.
- Checked by eye, before and after: Bay Hill 10, 12 and 18 (houses along the fairways, none before) and 9 (the lodge
  by the tee). Tested in `BuildingSurveyTests` and `CourseStoreTests` (the zip keeps its six files, the installed
  course draws the buildings from the manifest).
- What was left then is done (below).

**Progress (December 2026): the buildings' follow-ups.**

1. **A ball comes off buildings: done.** Walls and roofs are solid where they're drawn, and the buildings that play are
   in the fingerprint ("Buildings and their heights" in development.md has the rules). Checked over all 419 courses:
   three shots off each of 7,488 tees (22,464), none ended in a building and 17 met one. One lidar-found building
   stood on the line in front of a tee (East Lake's 5th, likely a stand up when it was flown): those are left out now.
   Tee benches and ball washers stay scenery. The roofs' edges are mitered too: a gap showed along every hip.
2. **Joined buildings: done.** The 6,716 square wu piece at Bay Hill was ten houses in a row. A big piece is cut along
   the valleys between its roofs. Scored by finding the mapped houses as if they weren't mapped: at Bay Hill, of 1,773,
   211 were in a piece with another house before and 23 after, and 42 are cut in two (none before); at Medinah, of 829,
   29, 6 and 41.
3. **NOAA's credit: done.** It shows with the course's other credits.
4. **Speed: done.** Whether a survey classifies buildings is asked of 300,000 points spread over it, once a survey. All
   39 surveys in use that do have 110 building returns or more in that; the root node alone (tried first) has none in
   several of them. Anchorage went from 81 s to 5, and under 1 once its survey is known.
   (Since item 5 such a survey is read after all, for the roofs: Anchorage takes about 35 s.)
5. **Surveys without class 6: the tool does it; the courses aren't rerun.** The roofs are among the unclassified
   returns, so a mapped footprint is measured from its single returns where they cover it and lie in planes. Checked by
   hiding the classes at Bay Hill, Medinah and TPC Sawgrass: 93 to 96% of the buildings class 6 measures are measured,
   the eave within 0.5 wu for 90 to 99% of them, the top for 91 to 97%. On nine courses whose surveys have no class 6
   it measures most of the mapped buildings (857 of 1,064 at Winged Foot, 1,400 of 2,417 at San Francisco, all 15 at
   Wissahickon), and San Francisco's 857 with a height tag agree within 1.5 wu for 89%. Five of them were looked at in
   the game. Buildings OpenStreetMap lacks aren't looked for this way.
- Rerun for the splitting (`update-buildings.ps1 -RaiseVersion`): the 70 courses with a lidar-found building of 250
  square wu or more. 47 changed (versions raised), no mapped building among them; 9,867 lidar-found buildings became
  10,811, and those over 1,000 square wu went from 453 to 303. The biggest left at Medinah are real (warehouses).
- Left: running `update-buildings.ps1` over the courses whose surveys have no class 6 (item 5: some 340 courses, 20 to
  75 s each, and their fingerprints and versions change); a very big building can have a sliver cut off it; a joined
  row's houses are rectangles that can overlap a little.

**Progress (December 2026): water at its real level is done.** No new data: `ground.dem` is 3DEP's hydro-flattened
model, so a lake is already flat at its water's height inside its outline; the lidar's class 9 returns weren't needed.

- Measured first (`CourseTool ponds`, over the 419 local course folders: 3,658 ponds with ground under them, 3,282 of
  them lying level). 305 are too small to look for a flat in (under 6 grid points 3 wu inside the outline). 1,564
  have a clear one (60% of those points within 0.02 wu of one height, no more than a quarter of the outline below it).
  For 1,452 of those the flat and the old level agree to 0.3 wu: the median flat is 0.10 above the old level, the
  freeboard, since most outlines are drawn at or inside the water's edge.
- Where they disagree (112), the flat is mostly higher (91): the outline strays onto lower ground for a stretch (a
  dam's face, an outflow, a spillway), or the smoothing rounded a steep bank down (about half of them: the bank as
  sampled is at the flat, smoothed it was up to 1.5 wu lower, Lassing Pointe's 18th). Most of the lift is under 1 wu;
  a few need 2.5 to 5 (the Alotian Club's lake, whose outline runs 60 wu down its outflow to a tee; Judge, Oakmont,
  Shoal Creek, Paynes Valley). 21 flats are lower: water well below its banks (Baker Hill 1.75 wu, Silvies Ranch 1.0).
  82 ponds with a clear flat lay on the slope instead of level, most because a few points inside (an island, a dock,
  a bank cell) stood more than 3 wu above the old level.
- The rule (`Terrain.ShapePond`): the level is the flat, read from the ground as sampled before the smoothing, where
  it's clear, disagrees with the bank by more than 0.3 wu and is no more than 2 wu above the lowest bank. Otherwise
  it's the old rule, exactly, so every pond without a flat (small ponds, ponds dug since the survey, lidar-ground
  courses whose ponds were interpolated over) and every pond whose flat agrees keeps its level and its course its
  fingerprint. A flat above part of the outline has that stretch of bank raised to 0.1 wu above the water, full
  height for a grid cell out and eased back over 4 wu or more (`Terrain.RaiseBanks`), so the water never shows as a
  sheet standing above a low bank and the ground just outside the outline, dry in play, is never under it. Nothing is
  raised inside other water (a creek, a lower pond). Raising the bank was chosen over lowering the water (which is what
  was wrong) and over capping the level at the bank (the old rule again); lifts over 2 wu are where the outline isn't
  the lake's shore at all, so the flat isn't used there. With a flat, up to 2% of a pond may stand more than 3 wu above
  the water and still be carved down.
- Result: 104 ponds take their flat (83 up, 21 down; most within 1 wu), 56 that lay on the slope are now level (most
  of them big lakes: RTJ Grand National's, Deacon's Lodge's, White Bear's, seven at Victoria National), none lost its
  level. The fingerprint changed for 100 course folders (listed in the commit); the other 319 keep theirs.
  Tested in `PondLevelTests` (a reservoir whose outline overshoots the dam, a flat that agrees, water low in a cut, a
  pond with no flat, one too small for one).
- Checked by eye, before and after: Medinah 17 (the lake was 1.9 wu below its banks, with dark walls of carved bank
  all round; it now meets them), Amana Colonies 18 (the lake by the green was draped grey over the slope; it's now
  level water), Mauna Lani 1 (the fishpond by the shore sat below the sea, which flooded it, foam and all; it's now
  level, a metre up, with a strip of raised bank between it and the sea), Victoria National 15 and Baker Hill 18.
- Three things that showed up afterwards, fixed (December 2026):
  - **A creek leaving a raised pond** (Medinah 17): the creek, a ground-following water polygon, wasn't raised with the
    bank (nothing inside other water was), so it ran on 1 wu and more below the pond's water right up to the outline,
    and the elevation data's channel ran on under the lake: a step down off the water's edge, with a crescent of
    carved bed under it. Now ground-following water across a raised stretch of bank is raised to the water's level
    (not above), eased back down its course over 8 wu per wu of lift (its banks with it, so they stay above it), and
    the bed just inside the outline at its mouth shelves down as the carving does elsewhere, filled where the channel
    was lower. (The dark faces this left along the shore were the bed's color
    showing above the water; since December 2026 the bed is colored only below it. A dark sliver 1 to 2 wu wide is
    left at Medinah 17's creek mouth.)
  - **Foam on a pond at Victoria National 15:** not the sea (Victoria National has none drawn); the lake's level sheet
    ran on past the modeled ground's edge over the land around, whose coarse heights lie at about the water's level,
    so it showed there as a triangle of shallow water with shore foam. The sheet is now drawn only over the modeled
    ground. Where there is a sea (Mauna Lani 1), it isn't drawn over or under a pond that lies level, which had shown
    its surf through the fishpond, and a ball's splash in the pond is at the pond's level, not the sea's. Neither changes
    a fingerprint.
  - **Tees against a pond below its water:** `LevelTees` levels a pad at the mean of the ground under it, which beside
    a pond whose level went up to its flat (or whose outline runs onto the tee's own bank) left 19 pads on 16 courses
    within 0.2 wu of the water, 10 of them under it (Oak Tree National's by the 12th 0.48 wu, The Honors Course's 9th
    and 15th, Mauna Lani's 10th). A pad whose flat margin comes within 2 wu of a pond that lies level is now built at
    least 0.2 wu above its water (`TeeGround.PondFreeboard`); a neighbor that touches it shares its level. `CourseTool
    ponds` lists any left (none).
  - The fingerprint changed for 37 course folders (16 with a tee raised, the other 21 for a creek's mouth alone: Augusta Country
    Club, Baltimore Country Club (2), Blackwolf Run (2), Boothbay Harbor, Cherokee Hills, Country Club of Birmingham
    (2), Davenport, Hart Ranch, Kiawah Ocean Course, Mauna Lani, Meadowbrook, Medinah (3), Nemacolin Shepherd's Rock
    (2), Oak Tree National, Peachtree, Plainfield, Sage Valley, Samoset, Shadow Glen, Somerset Hills, Souris Valley,
    Teton Pines, The Honors Course, The Ledgend, The Misquamicut Club, The Stanwich Club, Twin Warriors, Valhalla,
    Wade Hampton, Wissahickon, Wolf Creek); no pond's level changed. Tested in `PondLevelTests` and
    `SceneryInPlayTests`.
  The three things first left here (the creek's dark crescent, surf over a pond, tees below a pond) are the three fixed
  above.

### D5. SatlasPretrain (research; last)

SatlasPretrain (Allen Institute for AI) is a large labelled set of Sentinel-2 and NAIP images for training models,
with published model weights and global outputs (tree cover among them). It isn't course data in itself. Its use here
would be training or fine-tuning a model to segment golf features (greens, bunkers, fairways, tees) from NAIP for
courses OSM maps badly, and so making new courses where nobody has traced the holes. That's a project of its own;
it waits until D3's NAIP reading exists and there's a list of courses that need it. Its license needs checking
before any use (the project page could not be read when this was written).

## Credits and licenses

| Source | License | Credit needed |
| --- | --- | --- |
| OpenGolfAPI | ODbL 1.0 | "© OpenStreetMap contributors (ODbL 1.0) via OpenGolfAPI"; share-alike if a derived database is published (the courses we publish already carry OSM's) |
| NOAA Digital Coast | Public domain (U.S. government) | Courtesy credit to NOAA |
| USDA NAIP | Public domain | Courtesy credit to USDA FPAC |
| USGS 3DEP | Public domain | Already credited |
| SatlasPretrain | To check | |

New credits go in `assets/CREDITS.md` and, for data stored in a course, the course's own credit line the way
`horizon.cover` carries its source.

## Order

1. D1 (scorecards) and `osm-diff`: a few days together; they answer "which of our courses are wrong".
2. D2's shoreline: fixes the one visible flaw left from the last round.
3. D3 steps 1–2, then D4.
4. D3 steps 3–4 as time allows (D2's lidar and 1 m canopy are done).
5. D5 only if a list of badly mapped courses worth making comes out of the above.
