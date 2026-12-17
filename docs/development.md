# Development guide

Running Grimes Golf from source, the switches for testing, how the code is organized, and where the course data
comes from. For the tools to install, see [System requirements](../README.md#to-build-from-source).

## Contents

- [Build and test](#build-and-test)
- [Running from source](#running-from-source)
- [Command-line switches](#command-line-switches)
- [Comparing physics with GSPro](#comparing-physics-with-gspro)
- [Making a release build](#making-a-release-build)
- [The iPad build](#the-ipad-build)
- [Code layout](#code-layout)
- [Course data](#course-data)
- [Graphics](#graphics)
- [Online play on one PC](#online-play-on-one-pc)

## Build and test

```bash
dotnet build GrimesGolf.sln
```

```bash
dotnet test tests/GrimesGolf.Tests
```

```bash
dotnet test tests/GrimesGolf.Physics.Tests
```

```bash
dotnet test tests/GrimesGolf.Online.Tests
```

`GrimesGolf.Tests` covers the Square and Garmin R10 protocols (the R10 from framing to a whole session against a
simulated device, with fixtures from the projects in [the protocol notes](garmin-r10-protocol.md#sources)), course rules, rounds and scoring (against the hand-made holes in
`tests/GrimesGolf.Tests/TestCourse.cs` and against Deer Run). `GrimesGolf.Online.Tests` needs the .NET 10 SDK: it
hosts the relay in-process, plays scripted 18-hole rounds over an in-memory relay, and one round over real sockets.

## Running from source

Open `src/GrimesGolf.Godot` in the Godot 4.7 .NET editor and press Play, or build and run it from a terminal:

```bash
dotnet build src/GrimesGolf.Godot
```

```bash
godot --path src/GrimesGolf.Godot
```

## Command-line switches

Switches go after `--` (for example `godot --path src/GrimesGolf.Godot -- --range`). None are needed to play.

**For everyone:** `--autoconnect` connects even with auto-connect off, `--range` skips the main menu for the range,
`--course` skips it for the course (the unfinished round, if there is one), `--hole=N` starts on hole N.

**On-screen shots** (HIT SHOT, the power / shape / spin controls, `D` for a demo shot) exist only for development and testing: a
released build never has them, and a debug build only with `--screen-shots`, or with a switch that hits shots by itself
(`--demo-shots`, `--hit-at`, `--tune`) or stands in for a monitor (`--fake-monitor`, `--auto-play`). Without one of them,
no shot can be hit unless a launch monitor (or a GSPro connector) sends it.

**For development.** These runs skip the main menu and start on the range unless `--course` is given. Runs that hit
shots by themselves (`--demo-shots`, `--hole`, `--hit-at`, `--tune`) don't save or resume anything.

| Switch | What it does |
|---|---|
| `--screen-shots` | Turns on the on-screen shot controls and `D` (see above), for driving the game by hand without a monitor |
| `--demo-shots=N` | Hits N demo shots |
| `--hit-at=2,8.5` | Presses HIT SHOT at those times (seconds after start) |
| `--screenshot=file.png` | Saves the window and quits (after `--screenshot-delay=seconds`, default 4, or once the demo shots finish) |
| `--monitor-drawer`, `--settings`, `--menu`, `--new-game`, `--practice`, `--games`, `--pin-setup`, `--scorecard` | Opens that screen (`--new-game` is New Round, `--practice` Practice Options, `--games` the Games page, `--pin-setup` Closest to the Pin's setup; the scorecard just before the screenshot) |
| `--closest-to-pin` | Starts a Closest to the Pin game on the first course's first par 3. With it: `--pin-players=N` (1-6, default 3), `--pin-shots=N` (default 2) and `--pin-row` (all shots in a row); `--demo-shots=N` then plays N shots |
| `--history`, `--history=practice` | Opens History on the Rounds (or Practice) tab |
| `--putting-green`, `--chipping-green` | Starts on that practice green. With them: `--practice-spot=N` and `--practice-hole=N` (from 1) put the ball on that spot and aim at that hole, and `--practice-ball=X,Z` puts it at that point (feet from the middle of the green, X toward the back; `--demo-shots=1` then putts or chips it) |
| `--home-player`, `--home-player=clubs` | Opens the home player panel (with the club distances open). It's otherwise only asked for on a normal run with no player saved |
| `--monitor-ui` | Uses the layout and status for a connected monitor (no on-screen shot controls, lie card in the shot panel, leaderboard, "Ready — hit!" at 85% battery), to check it without one |
| `--ball=-1.6,-1.2,-1.3,ready`, `--stick=1.5`, `--aligned=1.2` | With `--monitor-ui`: shows the ball position panel with this ball (inches; the panel is hidden for now, see `ShowBallZone` in `Hud.Course.cs`), the alignment panel with this reading, or this alignment as already set |
| `--reconnecting`, `--loading-screen`, `--celebrate=Birdie` | Shows the reconnecting banner, the loading screen, or a hole's score announcement |
| `--players=Ann,Bob,Cat:L` | Players for this run (`:L` = left-handed) |
| `--text-size=Large`, `--graphics=Ultra` | Display settings for this run |
| `--no-hud`, `--no-flyover` | For graphics screenshots: hides the whole UI, and skips the hole flyover |
| `--view=X,Z,up,heading,pitch` | Holds the camera at this course point (wu; X north, Z east), this far above the ground, looking along this course heading (degrees, 0 = +X) and pitched this much (negative = down), to compare the same view before and after a change |
| `--game=Scramble`, `--holes=Back9`, `--tees=White`, `--wind=Breezy`, `--weather=Wet` | Game setup for this run (game: Stroke, Scramble, BestBall, MatchPlay; tees: Blue, White, Red) |
| `--green-read` | Turns on the green heat map and grid (the grid is on by default; this adds the heat map) |
| `--ball-on-green` | Puts the ball 6 yd short of the pin (needs `--course`), to check the flag, the grid and the putting view |
| `--landing-view` | Presses Zoom just before the screenshot, to check how the landing ring looks |
| `--ball-closeup` | Holds the camera right beside the ball, to check how it looks (with `--graphics=Medium`: High and Ultra blur anything this near) |
| `--tuner`, `--tuner-tab=Lies` | Opens the physics tuner (the screenshot also saves it as `file-tuner.png`), on a tab (`Flight`, `Lies`, or a surface such as `Green`) |
| `--tune=flight.drag=1.2` | Changes one tuning value after the demo shots and replays the last one |
| `--replay=latest`, `--replay=folder` | Loads a shot recorder capture on the range (HIT SHOT or `--hit-at` flies its shots); see [Comparing physics with GSPro](#comparing-physics-with-gspro) |

**Online play (debug builds only):**

| Switch | What it does |
|---|---|
| `--relay=ws://127.0.0.1:5080/ws` | Fills in the relay address |
| `--host-online`, `--join-online=CODE` | With `--relay`: hosts a lobby at start (the code is logged) and begins the round once a friend is in and everyone is ready, or joins one. With `--auto-play` on both, a round plays itself |
| `--data=user://host` | Keeps this copy's settings and rounds in their own folder (two copies on one PC) |
| `--no-bluetooth` | Doesn't start Bluetooth |
| `--open-connect`, `--open-connect=9921` | Accepts GSPro connectors (Open Connect) for this run, whatever the settings say, on port 921 or the one given; `tools/send-openconnect-shot.ps1 -Port 9921` sends it a test shot |
| `--fake-monitor` | HIT SHOT stands in for a launch monitor; `--fake-monitor=sessions/2026-11-04_120000.jsonl` plays a saved session's shots instead |
| `--fake-monitor=r10`, `--fake-monitor=square` | A stand-in monitor that shows up in the drawer and connects like a real one (no Bluetooth needed); HIT SHOT (`Space`) hits the shot set up with it. The R10 one runs the real R10 protocol code against a simulated device, and saves its traffic to `monitor-logs\` like a real one; the Square one goes through the Square shot conversion but not its Bluetooth packets |
| `--fake-drop-at=20` | With `--fake-monitor=r10`: the link drops at this time (seconds after start), to check reconnecting |
| `--auto-play` | The fake monitor hits by itself whenever it's this copy's turn |

**Courses and updates (debug builds only):**

| Switch | What it does |
|---|---|
| `--catalog=http://127.0.0.1:8765/` | Get More Courses reads from here instead of GitHub (the trailing `/` is needed) |
| `--get-courses`, `--get-courses=alabama` | Opens Get More Courses over the main menu, with this typed in its search box (to check how it looks) |
| `--check-update` | Runs the update check, which otherwise only exported builds do |

## Comparing physics with GSPro

`src/GrimesGolf.ShotRecorder` is a console tool that records shots while you hit them in GSPro, flies each one
through our physics, and lines our carry, total, apex and offline up against GSPro's.

It sits between Square's own GSPro connector and GSPro. The connector sends each shot to the recorder's port; the
recorder passes every byte on to GSPro untouched (GSPro on this PC, Open Connect port 921) and records the messages
both ways. GSPro's replies say which club is in hand, so the club comes along too. (Listening in on the Bluetooth
link beside the connector doesn't work: Windows won't share it.)

1. Start GSPro. On the range, turn wind off and use normal conditions: our side flies every shot in still air at
   sea level, landing on fairway.
2. Start the recorder:

   ```bash
   dotnet run --project src/GrimesGolf.ShotRecorder -- record --note="7 iron, mat"
   ```

3. In Square's connector, set a custom GSPro address of `127.0.0.1`, port `9210`, and connect it (to the monitor
   and to "GSPro", which is now the recorder). The recorder says "Square's connector connected" and "Passing it on
   to GSPro". `--port=` and `--gspro=host:port` change either end. Set the connector back to the default afterwards,
   or GSPro won't get shots without the recorder running.
4. After each shot, our numbers appear. Type GSPro's as `carry total apex offline`, for example `152 168 85 R4`
   (apex in feet, or `28y` for yards; `-` leaves a value out). `#3 152 168 85 R4` fills in or corrects shot 3,
   `list` shows everything so far with averages per club, and `q` stops.

Each run is a folder under `%APPDATA%\Square Range 3D\captures\`: `packets.jsonl` (every Open Connect message, or
with `--drive` every Bluetooth packet, timestamped and undecoded, plus notes), `gspro.csv` (the numbers you typed; edit it freely, and the last line for a shot wins) and
`comparison.csv` (everything, one row per shot).

To try a tuning against shots already recorded, fly them again with no monitor needed:

```bash
dotnet run --project src/GrimesGolf.ShotRecorder -- compare --tuning=src/GrimesGolf.Godot/tuning/startup.json
```

With no capture given it takes the latest one; `--tuning=defaults` uses the engine's defaults. By default both
commands use the game's start-up tuning. `record --drive --club=I7` connects to the monitor over Bluetooth and
arms it itself, recording the raw packets both ways (nothing goes to GSPro). Use that when nothing else is
connected (close Square's connector first); type `club W3` to change club.

To search for tuning values that match GSPro, run `fit` (several capture folders can be given; the latest by
default):

```bash
dotnet run --project src/GrimesGolf.ShotRecorder -- fit --only=ground
```

It fits the flight (drag, lift, spin decay, drag tilt) to carry and apex, then the fairway's and the green's bounce
and roll to how far each ball runs out, and writes `fitted-tuning.json` into the capture folder. Your own tuning
isn't changed. GSPro isn't copied where it plays unlike the real thing:

- On the fairway, full wedges (9000 rpm and up) check, with up to 3 yards of spin-back, instead of releasing.
- Irons release 4 to 5 yards on the fairway, not GSPro's 10.
- On the green, full wedges spin back 1 to 5 yards, pitches (4000 to 7000 rpm) release 2 to 6 yards, and irons
  release 2 to 8 yards.

`--only=air`, `--only=ground` or `--only=green` runs one stage.

### Publishing tuning without an app update

Exported builds (Windows and iPad, when "Check for updates" is on) fetch
`https://github.com/devjared1/grimes-golf/releases/download/tuning/default.json` at start-up. It's a normal tuning
file with a `"version"` number added at the top level. When that version is higher than the last one the PC applied
(kept in `tuning-version.txt` in the data folder), the app **replaces** the PC's `tuning/startup.json` with it and
switches to it straight away (not during online play; then it waits for the next start). The same version, a lower one,
a failed download, or a file that isn't valid tuning changes nothing, so a player's own tweaks last until you next
publish.

To publish: copy a preset (for instance a fitted one), add `"version": N` with N one higher than last time, and upload
it as `default.json` to the `tuning` release (create it once as a pre-release, like `courses`; re-upload with
`gh release upload tuning default.json --clobber`). To try one first, a debug build takes
`--fetch-tuning=<https url>`; it writes into the tuning folder of what's running, so use an exported copy.

To watch the shots, use **Replay a Capture** in the range menu (or `--replay=latest`). It lists recent captures.
N or HIT SHOT flies the next shot, and Shift+N goes back one. Each shot flies with the physics as it is now, and
GSPro's numbers show beside ours once the ball stops. With the tuner open, F5 flies the same shot again, so a
tuning change can be watched on the shot it was meant for. Replayed shots aren't saved to your history.

## Making a release build

`./tools/export.ps1` exports the Windows build to `dist\Grimes Golf` and
puts a **Grimes Golf** shortcut on the desktop. The preset is `src/GrimesGolf.Godot/export_presets.cfg`; the
version comes from `application/config/version` in `project.godot` and is shown in the top bar. It needs the Godot
export templates for the editor's version (Editor > Manage Export Templates, or unzip the `.tpz` into
`%APPDATA%\Godot\export_templates\4.7.2.stable.mono`) and uses `src/GrimesGolf.Godot/GrimesGolf.Godot.sln`.
Physics presets go in `tuning\` and courses in `courses\` next to the exe (existing presets are kept on re-export);
saved data stays in `%APPDATA%`.

### Publishing a release

1. Raise `config/version` in `src/GrimesGolf.Godot/project.godot`. Online play needs everyone on the same version.
   After moving to a new Godot or .NET version, also run `./tools/make-notices.ps1`, which remakes the license notices
   the installer ships.
2. Run `./tools/release.ps1`. It runs the tests, exports the app and makes `dist\GrimesGolf-Setup-<version>.exe`
   (with [Inno Setup 6](https://jrsoftware.org/isinfo.php): `winget install JRSoftware.InnoSetup`). Try the installer.
3. Commit and push, then run `./tools/release.ps1 -Publish`. It needs the [GitHub CLI](https://cli.github.com),
   signed in, and refuses if anything is uncommitted or unpushed. It tags the commit `v<version>` and creates the
   release, and copies of the app then offer it from the main menu.

The installer is per user (`%LOCALAPPDATA%\Programs\Grimes Golf`), so it needs no administrator password and the
tuner can still save presets beside the exe. It isn't code-signed, so Windows SmartScreen warns about it.

### Adding a course

1. Find it: `./tools/find-course.ps1 "Course name"` says how much of each match is mapped and prints the next command.
   Without `golf=hole` lines a course can't be played, so check the count first. It asks the public Overpass servers,
   which are often too busy and make it wait or give up. `./tools/overpass-local.ps1` runs one of your own in Docker
   instead, with the golf of the United States (an hour to set up, mostly the 11.5 GB download; `-Refresh` gets newer
   data). Then add `-Server http://localhost:12345/api/interpreter`, or set `OVERPASS_URL` to it. For a course outside
   the United States leave `-Server` off, or set the server up for that region (`-Region europe/france`).
2. Make it: `./tools/make-course.ps1 -Id ... -Name ... -Place ... -Bbox ...` downloads the map, elevation and trees
   into `courses/<id>` (not in git) and prints the holes. The downloads run at the same time, so their lines come
   mixed, each with its step in front (`[map]`, `[ground]`, `[horizon]`, `[trees]`). Outside the United States add
   `-NoElevation -NoTrees`. The white and red tees need nothing from this step: the game works them out from the map
   each time it loads a course (the list marks with `+` the ones it makes because no tee box is mapped there).
   Compare the holes with the course's scorecard: a par that doesn't fit its length is flagged, and fixing it on
   openstreetmap.org and running the command again helps everyone. Each run raises the course's version. To publish a
   course's shape under another name, add `-PublicName`: the map then keeps only what the game plays from, without
   hole names or anything else identifying the club. The downloaded lidar is deleted once the course is made
   (`-KeepLidar` keeps it). To check the holes against the published scorecard without finding it by hand, see
   [Checking a course against its scorecard](#checking-a-course-against-its-scorecard).
3. Try it: `./tools/publish-courses.ps1` writes the zips and `catalog.json` to `dist\courses`. Serve that folder and
   point a debug run at it:

   ```bash
   python -m http.server 8765 --bind 127.0.0.1 --directory dist/courses
   ```

   ```bash
   godot --path src/GrimesGolf.Godot -- --catalog=http://127.0.0.1:8765/ --data=user://courses-test
   ```

4. Publish it: `./tools/publish-courses.ps1 -Upload` adds it to the `courses` pre-release on GitHub (it needs the
   GitHub CLI). It only uploads courses that are new or have a higher version than the live list; everything else stays
   as it is, even if it's not on this PC, and zips nothing lists any more are deleted. `-Remove <id>` takes a course
   off the list. A published course is credited to OpenStreetMap under the ODbL, as the app does for Deer Run.

### Checking a course against its scorecard

`CourseTool scorecard` (`src/GrimesGolf.CourseTool/Scorecards.cs`, the comparison in `Scorecard.cs`) finds the course on
[OpenGolfAPI](https://opengolfapi.org) (every US course, with hole-by-hole par and yardage per tee and the tees'
ratings and slopes; ODbL, credit "© OpenStreetMap contributors (ODbL 1.0) via OpenGolfAPI"), saves its card beside the
course as `scorecard.json` (with where it came from, when, the credit and how sure the match was), and compares it
hole by hole:

```bash
dotnet run --project src/GrimesGolf.CourseTool -- scorecard courses/anchorage-golf-course
dotnet run --project src/GrimesGolf.CourseTool -- scorecard courses/some-course --id <OpenGolfAPI course id>
dotnet run --project src/GrimesGolf.CourseTool -- scorecard courses/some-course --nearby
dotnet run --project src/GrimesGolf.CourseTool -- scorecard --all courses --report docs/scorecard-check.md
```

- **The match** is by name (the words that tell courses apart: "Golf Club" doesn't count) and by distance from the
  middle of our map, among the courses on OpenGolfAPI's list for the course's state. It says how sure it is: high,
  medium, low. Low ones aren't fetched; it prints the guess and its id, and `--id` takes it (or any other id) instead.
  Where OpenGolfAPI has the club twice and the card first matched has no holes, the run tries the next best match.
- **The check**, per hole: our par against the card's; our length (measured the way the game measures a hole, along
  its line from its own tee, which is the back tee) against the card's longest tees, off past 30 yd and 10%; for each
  of the card's tees, its yardage and the nearest of our mapped tees' lengths; and holes probably out of order, whose
  length fits another hole of the same par on the card far better, or a course that fits the card numbered from another
  hole (nines swapped). `--all` writes a summary with the courses whose pars disagree and the worst ones first; what's
  below the report's "written by hand" line (the triage) is kept when it's made again.
- **Cards that are wrong themselves.** A card's pars aren't compared when they're the same for every hole, or add up to
  more than 3 from the par the card rates its own tees at: OpenGolfAPI has many like that. And a card whose lengths fit
  ours hole by hole is our course's, however its pars disagree.
- **Finding the right card.** `--nearby` checks every course on OpenGolfAPI near ours (or named like it) against our
  holes and lists them, the best fit first, with their ids for `--id`. It saves nothing.
- **Requests** go one at a time with a pause between, under a generic user agent, with a wait and retry on errors and
  on 429. Every answer is cached in `courses/.opengolfapi/`, and a course with a `scorecard.json` isn't asked about
  again (`--rematch` matches it again, from the cache where it can, keeping a card chosen with `--id`; `--offline`
  never asks; `--match-only` matches without fetching cards; delete the cache folder to fetch afresh). OpenGolfAPI
  allows 500 requests a day without a key; the run stops asking with a few left, and running it again the next day
  carries on where it stopped.

#### Fixing the order or the par of a course's holes

Where the map numbers the holes wrongly or tags a wrong par, and it can't be fixed on OpenStreetMap from here, the fix
goes in `tools/hole-fixes/<course id>.json` (`HoleFixes.cs` in Core):

```json
{
    "order": [10, 11, 12, 13, 14, 15, 16, 17, 18, 1, 2, 3, 4, 5, 6, 7, 8, 9],
    "par": { "2": 5 },
    "why": "The map has the nines the other way round: ..."
}
```

`order` gives, for each hole as played from 1, the map's number for it, and must name every hole once; `par` goes by the
hole's number as played. `make-course.ps1` puts it in the course's `course.json` as `holeFixes` each time it makes the
course (by hand for a course already made: add it and raise the version). Entries that can't be read are left out; a
course never fails to load over them. Each fix adds a line to the course's import notes. (Numbers the map writes with the
club's course in them, "16 - #2" at Pinehurst, are read without a fix.)

- **Is the map or the card wrong?** The walk from each green to the next tee tells: where it's short all round as mapped
  and long in the card's order, the map is right. Swapped nines don't change the walk, so those need another source (the
  club's card, a tournament's holes, a write-up of a round). A par is only changed where the lengths agree and the change
  brings the course's total to the par its tees are rated at.
- **Older apps** pass over `holeFixes` and play the holes as mapped. Order and par are in the course's fingerprint, so
  they can't play such a course online with an app that has the fix until they update.

#### The scorecard in the game

The game shows a course's card where it fits (`ShownCard.cs` in Core): its tee names, yardages, course rating and
slope. Our own measured lengths stay the fallback everywhere.

- **Which cards.** Only one matched surely (high or medium, or chosen with `--id`), with holes, that doesn't look like
  another course (`Doubtful` in the check) and isn't numbered from another hole. `scorecard <folder>` ends with what the
  game shows from the card, and `--all`'s summary counts them (in December 2026: 338 of the 410 cards, 198 with all
  three of our tees fitted).
- **Which tees.** Each of our tees (blue, white, red), from the back, takes the card's tee set whose yardages are
  typically (the median over the holes) within 8% of ours from that tee, the best fit first, a set named like ours where
  it fits nearly as well, each set once. Its name and rating go with it (the men's rating where a set is rated for
  both). Then each hole shows the set's yardage where it agrees with ours from that tee (off past 30 yd and 10%, as the
  check counts it); a hole it doesn't agree on, and tees nothing fits, show our length.
- **Where.** Game Setup's tee buttons carry the card's names and yardages, with the chosen tees' rating and slope and
  the credit under them; the hole card and the flyover line show the card's yardage for the hole; the scorecard has a
  yardage row named for the tees played, with their rating and slope and the credit under it; and the hole card's
  credits line adds "Yardages, rating and slope © OpenStreetMap contributors (ODbL 1.0) via OpenGolfAPI". The course
  list's tiles keep our lengths (they're read from the map alone, for hundreds of courses).
- **Where it's read from.** `scorecard.json` beside the course if there is one, else the copy in the course's
  `course.json` under `scorecard` (what a downloaded course has: see below). It's worked out when first asked for
  (`Course.Card`), on the loading screen's worker thread.
- **Tee markers** are the color the card names the tees by ("Black", "Royal Blue"; one of each for a combo such as
  "Blue/White"), else the card's color for the set; where neither is a color ("Championship") they stay our blue, white or
  red (`MarkerPaint` in `ShownCard.cs`). Scenery, so not in the fingerprint.
- **Play.** None of it changes play: the holes are played from where they're mapped, and neither the file nor the copy
  in `course.json` is part of the course's fingerprint (`ScorecardTests` checks both).

### Buildings and their heights

`tools/fetch-buildings.py` writes a course's `buildings.json`: every OpenStreetMap building near the course (the course's
`map.osm` keeps only the golf features, so the rest come from the Overpass API, cached for a month in the lidar index
cache), each with its eave and top measured from the lidar's building returns (class 6) where it has them, else from
its `height` / `building:levels` tags, and the buildings the lidar finds that OpenStreetMap doesn't have (houses along
the fairways), outlined as rectangles or notched rectangles (a big piece is first cut along the valleys
between its roofs, at gaps and at narrow necks, so a row of houses the lidar joins comes out as its houses). The survey is the one the course's
trees came from; whether it has any building returns is asked of its octree's top levels first (300,000 points spread
over the survey). In a survey without (most of them) the mapped footprints are measured from the unclassified single
returns instead, where those look like a roof (they cover the footprint and lie in planes), and no others are looked
for; `--unclassified` measures any survey that way, to check it against its class 6. The notes at the top of the script say how the heights are chosen.

```bash
python tools/fetch-buildings.py --course=courses/bay-hill-golf-club
./tools/update-buildings.ps1 -Only bay-hill-golf-club        # or every course; -Skip leaves those done, -RaiseVersion
```

- **When it runs.** `make-course.ps1` runs it after the trees (from the same lidar cache), `update-lidar.ps1` after
  changing a course's trees, and `update-buildings.ps1` over courses already made without fetching their trees again
  (it backs up a `buildings.json` it replaces and writes what it found to `runs.csv` in its backup folder). A failure
  only warns: the course is made without it.
- **In the game.** `CourseBuilding` (Core) carries a footprint and, where known, an eave and top above the ground round
  it; `BuildingSurvey` reads the file and gives each mapped building the heights of the entry on it, and adds the
  others near the course (lidar-found ones not on a tee, green, fairway, bunker or water). `Props.Buildings` draws them:
  a flat roof with a parapet where the top is within a metre of the eave, a hipped roof otherwise, the ridge along the
  building's long side; a building without heights is guessed as before. Trees and scatter keep off them. The lidar's
  credit, where it asks for one (NOAA's), is shown with the course's other credits.
- **In play.** A ball comes off a building. `BuildingShape` (Core) works out its floor, walls and roof from the
  footprint, the heights and the ground, and both `Props.Buildings` (which draws it) and `BuildingField` (which flies
  balls into it, carried by the course's `Obstacles` with the trees and props) use it, so a ball meets the building
  where it's drawn. A ball meeting a wall or a roof bounces off it (`HoleRound`: 0.45 of its speed into the face comes
  back, the face's grip takes some of its speed along it); on its way down it can meet another, and on a roof it rolls
  down or along it, off the eave, and on along the ground (stopping against a wall it runs into). One that comes to
  rest on a roof is dropped clear of the building, free, no nearer the hole (as from a grandstand), or is out of
  bounds if the building is. The message says "Off a building", and it sounds like a prop. A building mapped out over
  the water isn't drawn or played (`Course.SolidBuildings`). Nor is one only the lidar found that stands on a hole's line. Tee benches and ball washers stay scenery: they stand off
  the line of play by design (`CourseProps`), and a ball reaching one is a shank off the tee.
- **The fingerprint.** The buildings that play are in it (`CourseFingerprint`: each footprint and its heights; the
  ground is hashed already), so two PCs online need the same `buildings.json`, as they need the same trees. A course
  with no building keeps the fingerprint it had; every course with one has a new one, so a player on a build from
  before buildings played has a different fingerprint, as between any two builds that play differently.
- **Where it's read from.** `buildings.json` beside the course, else the copy in its `course.json` under `buildings`.

#### Course zips and older versions of the app

Every version of the app up to this one refuses a course zip holding any file but the six it knows (`course.json`,
`map.osm`, `ground.dem`, `trees.csv.gz`, `horizon.dem`, `horizon.cover`), and the catalog has no "needs app version"
field per course: its `format` is for the whole catalog, and raising it takes Get More Courses away from every older
app. So a new file in a zip breaks downloading that course for everyone who hasn't updated. Instead:

- **The card rides in `course.json`.** Every version reads the manifest by the keys it knows and passes over the rest
  (as it does `landmarks`), so `publish-courses.ps1` (`CourseStore.Publish`) writes the card into the zipped
  `course.json` under `scorecard`, only for a card the game would show. Any app can download such a zip; older ones
  just don't show the card. `scorecard.json` itself never goes in the zip, and the local `course.json` isn't changed
  (`make-course.ps1` rewrites it each time; `scorecard.json` beside it survives a remake).
- **Buildings ride the same way.** `buildings.json` goes into the zipped `course.json` under `buildings` (the file as
  it is, if the game can read it); older apps pass over the key and draw the buildings `map.osm` has, as before.
- **To get the card or buildings to players,** raise the course's version (make it again, or raise `version` in its `course.json`)
  and publish: a course at the same version as the live one keeps the live zip.
- **From this version on, the app passes over files it doesn't know** in a zip instead of refusing it (only the six
  names are ever written, so nothing can land outside the folder). That makes a new optional file possible later, but
  only once the apps that refuse are gone: until then, put anything new in `course.json`. A file a course can't be
  played without must never be added this way, as an app that passes over it would play the course without it; that
  needs the catalog's `format` raised (or a new catalog file) so older apps don't offer the course at all.

### Publishing scenery packs

The tree models are too big for git or the installer (about 155 MB), so the app downloads them: a **scenery pack** is
a Godot resource pack (`.pck`) on the same `courses` release, listed under `scenery` in the same `catalog.json`. Packs
are shared by every course.

**Which trees a course gets** is decided by its region (`TreePacks.cs` in Core: `trees-southeast`,
`trees-coastal-south`, `trees-tropical`, `trees-northeast`, `trees-mountain`, `trees-desert`, `trees-pacific`,
`trees-boreal`), worked out each time the course loads, so a course made before a pack existed gets it without being
made again. All of them are made and listed in `tools/scenery/packs.json`. Until a region's own pack is published its courses are drawn with
`trees-southeast`: the app asks for the region's pack, downloads the first pack instead while the catalog lists no
such pack, and draws the first pack while the region's isn't loaded. `make-course.ps1` also writes the region's pack
into `course.json`, each at a version or newer:

```json
"scenery": ["trees-southeast@1"]
```

This app reads only two things from that list: packs that aren't trees (there are none yet), and a higher version
asked of the region's own pack. The rest is for versions of the app from before packs were chosen by region, which
download what a course lists and nothing else.

Each tree pack's files are in a folder of its own, `scenery/trees/<pack>/` in the project and in the pack, so several
can be loaded at once. The exception is `trees-southeast` as published: its files are in `scenery/trees/` itself,
where they were when it was the only pack, because older versions of the app look nowhere else (`"to"` in
`tools/scenery/packs.json` puts them there). `ModelTrees` looks for the first pack in both places, so the copy players
already have keeps working. Don't move it: an older app that downloaded a `trees-southeast` laid out the new way
would find no trees in it.

In the app (`SceneryStore.cs` in Core, `Main.Scenery.cs`):

- When a course is loaded, or installed from Get More Courses, the packs it's drawn with that aren't on this PC (or
  are older than the catalog's) are downloaded in the background into `scenery\` in the data folder, as
  `id-version.platform.pck`. The catalog is looked at once per pack each time the app runs.
- A download is checked against the catalog's size and SHA-256 before it's kept, and tried once more if it doesn't
  match. Nothing waits for it: until a pack is here the first pack's trees are drawn, or with no pack at all the
  built-in trees (as on Low and the iPad), and a pack that arrives is used by the next course loaded.
- The packs already here are loaded when the app starts (`ProjectSettings.LoadResourcePack`), the newest version of
  each. One that can't be read is thrown away and downloaded again. A newer version of a pack already loaded takes
  over the next time the app starts.
- A checkout that has built any trees itself (`scenery/trees/<pack>` in the project, or `scenery/trees` as it was
  laid out before packs had folders) draws those and never downloads. The Windows export leaves `scenery/` out, so an
  installed app always uses the packs.
- Scenery never enters `CourseFingerprint`: players with and without a pack can play each other online.

To build and publish:

1. Build the trees: `./tools/trees/build.ps1` (see [Trees](#trees)), with `-Pack` for a pack other than the first.
   A new pack also needs an entry in `tools/scenery/packs.json`: `"folders": ["scenery/trees/<pack>"]`.
2. Build the pack: `./tools/publish-scenery.ps1` copies the folders `tools/scenery/packs.json` lists for each pack
   into a small Godot project of their own (staged in `dist\scenery-build`), has Godot import and export them, and
   writes the pack and a `catalog.json` to `dist\scenery`. Try it as a course is tried, from a copy of the project
   without `scenery/` (a fresh clone, or with that folder moved away), so the download is what's drawn:

   ```bash
   python -m http.server 8765 --bind 127.0.0.1 --directory dist/scenery
   ```

   ```bash
   godot --path src/GrimesGolf.Godot -- --catalog=http://127.0.0.1:8765/ --data=user://scenery-test --course
   ```

   The first run logs the download and draws the built-in trees; the second logs `Scenery: trees-southeast version 1
   loaded.` and draws the models. To see a pack that isn't the first, play a course of its region (`--course-id=`).
3. Publish it: `./tools/publish-scenery.ps1 -Upload` adds the pack to the live catalog and uploads both. It keeps
   every course and every other pack on the list, and uploads a pack only if its version is higher than the live
   one: to publish a pack again, raise its `version` in `tools/scenery/packs.json`. (Publishing courses keeps the
   packs on the list in the same way.)

The catalog's format number stayed at 1: an app from before scenery packs reads the courses and passes over the
`scenery` list, so it keeps its Get More Courses.

Packs are built per platform, since their textures are compressed for the graphics card: `desktop` (Windows, Linux
and macOS) is the only one so far. An iPad pack would be another preset in `tools/scenery/export_presets.cfg` (ASTC)
and `-Platform`; the iPad build doesn't look for packs yet.

## The iPad build

An experiment so far: the app builds for iPad and nothing more is promised. There's no Mac here, so GitHub Actions
builds it: `.github/workflows/ios.yml` runs `tools/ios-export.sh` on one of GitHub's Macs (free for a public
repository) and keeps an unsigned `.ipa` with the run. Start it from the Actions tab (**iPad build** > **Run
workflow**); it also runs for pull requests that touch the game. A run takes about 7 minutes and the `.ipa` is
about 85 MB. It needs an iPad with an A12 chip or newer, on iPadOS 15 or later.
[Trying Grimes Golf on an iPad](ipad-testing.md) says how to install it from Windows, what to check and how to get
the logs back (the data folder shows in the iPad's Files app).
[Putting Grimes Golf on TestFlight](ipad-release.md) covers the signed build for TestFlight, which needs a paid Apple
Developer account: `.github/workflows/ios-release.yml` makes it, by hand only, and it hasn't been run yet.

What differs from the Windows build:

- **Bluetooth is CoreBluetooth, for Squares and the Garmin R10.** `GrimesGolf.Bluetooth` has a `Windows/` folder (WinRT,
  built only for the Windows target) and an `Apple/` folder (the plain .NET target, which the iPad build uses). The
  Apple one calls `Apple/Native/gg_ble.m`, a small Objective-C wrapper of CoreBluetooth that `tools/ios-native.sh`
  builds into a `libggble.a` for each runtime (Godot builds the game's code for the iPad and both simulators).
  `tools/ios-export.sh` points the game's project file at them (`GG_BLE_LIBS`), which links them into the game's own
  library as a `NativeLibrary`; the C# reaches the functions by platform invoke to `__Internal`, made a
  `DirectPInvoke` so NativeAOT links it directly. (Godot's export says "completed with warnings" even when building
  the game's code failed, and the app is then built without the game: the script stops on any build error it logged.) iOS never shows a Bluetooth address, so a Square's "address" is made from the first six bytes of its
  identifier, which is stable. The Garmin R10 has its own link over the same wrapper
  (`Apple/AppleR10Link.cs`, an `IR10Link` for the portable `R10Session`): it asks the wrapper to find every service and
  characteristic (`gg_ble_connect_all`), then subscribes and writes by characteristic. It has never been run against
  a real R10, and the Objective-C side has only been built by the macOS check in `ios.yml`. The game's project file targets plain .NET for any platform but Windows. Keep
  its `TargetFramework` condition as `!= 'windows'`: the Godot editor tidies the file when it opens the project, and
  deletes one written as `== 'windows'` or `== 'ios'`.
- **Compiled ahead of time.** Godot builds C# for iOS with NativeAOT, which trims code that looks unused and can't
  work JSON types out by reflection as it runs. `CoreJsonContext` (in `GrimesGolf.Core/Storage`) and
  `OnlineJsonContext` (in `GrimesGolf.Online/Protocol`) hold that knowledge instead, generated at build time and
  used only in such a build. **A type saved or sent as JSON has to be listed in one of them**, or the iPad build
  fails where it's used. The workflow's JSON job checks: it publishes `tests/GrimesGolf.AotSmoke` the same way, has
  it save and read back everything, and compares what it wrote with an ordinary build's, byte for byte. Add new
  JSON there too. To run it on Windows (it needs Visual Studio's C++ build tools):

  ```bash
  dotnet publish tests/GrimesGolf.AotSmoke -c Release -r win-x64 -o dist/aot-smoke
  ```

  ```bash
  dist/aot-smoke/GrimesGolf.AotSmoke.exe
  ```

- **Courses and presets inside the app.** There are no folders beside an iPad app, so the build zips `courses/` and
  `tuning/` into `shipped.zip` in the project, the "iOS" preset packs it, and `ShippedFiles.cs` unpacks it into the
  data folder at first start and after an update. (A `shipped.zip` left in the project makes a run from the editor
  do the same.)
- **Renderer.** Forward+, as on Windows (`rendering_method.mobile` in `project.godot`). Run workflow offers
  Mobile instead, to compare frame rates on a real iPad without changing anything.
- **Versions.** The workflow downloads Godot 4.7.2 and its iOS export template (the names are at the top of the
  file: change them when the project moves to a new Godot). It runs on the macOS 26 image because that Godot's
  template only links with Xcode 26.

## Code layout

Launch monitors sit behind `ILaunchMonitorSession` (`GrimesGolf.Core/Monitors/LaunchMonitor.cs`): connection,
readiness, battery, device details, and shots as `LaunchMonitorInput` (the physics engine's device-neutral form),
which `RangeShot.FromLaunchMonitor` turns into the shot every screen uses. Monitor-only features are optional
interfaces the UI checks for: `IBallSensingMonitor`, `IAlignmentMonitor` and `IMonitorClock` (the Square has all
three, the R10 none). The Square is `SquareMonitorAdapter` over the unchanged `MonitorSession`; the R10 is
`R10Session` (platform-free, in `GrimesGolf.Core/Garmin`, over an `IR10Link`: `R10BleLink` on Windows,
`FakeR10Device` in tests and `--fake-monitor=r10`). See the [R10 protocol notes](garmin-r10-protocol.md).
Bluetooth itself is the only code that differs by platform: the scanner is an `IMonitorScanner`, and
`MonitorLinks.cs` in the game makes it and the links, from `GrimesGolf.Bluetooth` on Windows and the iPad (where the project file
defines `GG_BLUETOOTH`, and `GG_IOS` for the iPad) and not at all elsewhere (see [The iPad build](#the-ipad-build)).

The Godot code is split by topic: `Main.cs` (set-up, the "shot finished" event, saving shots), `Main.Monitor.cs`
(Bluetooth, choosing the monitor, auto-connect and reconnecting), `Main.Shots.cs` (shots and the range), `Main.Course.cs` (rounds and
turns), `Main.Menus.cs` (main menu and in-game menu), `Main.Controls.cs` (keyboard, numpad, gamepad and clicker),
`Main.Settings.cs`, `Main.DevTools.cs`, `Main.Practice.cs` (the putting and chipping greens), `Main.ClosestToPin.cs` (Closest to the Pin); and `Hud.cs` (top bar, banner, toasts) with `Hud.Drawer.cs`, `Hud.Range.cs`,
`Hud.Course.cs`, `Hud.Practice.cs`, `Hud.ClosestToPin.cs`, `PinResultsPanel.cs`, `MainMenu.cs` (with `MainMenu.Setup.cs` for New Round and `MainMenu.Games.cs` for Games), `MenuOverlay.cs`, `ShotControls.cs`, `MapOverlay.cs`, `OnlinePanel.cs`,
`SettingsPanel.cs`, `HomePlayerPanel.cs`, `GuestListEditor.cs`, `PlayersPanel.cs`, and `Main.CourseStore.cs` with
`CourseStorePanel.cs` (Get More Courses and the update check).
Multiplayer turn order lives in `GrimesGolf.Core/Course/Match.cs`. The practice greens are made in
`GrimesGolf.Core/Course/PracticeGreens.cs`: each is an ordinary `Course` (one `Hole` per cup, all sharing the green,
over a synthetic `Terrain`) with a spot list and the session's `PracticeStats`, so they're unit-tested without the game
(`tests/GrimesGolf.Tests/PracticeGreenTests.cs`) and played by the same code as a round.
Closest to the Pin's rules are in `GrimesGolf.Core/Course/ClosestToPin.cs` (`ClosestToPinGame`: the shot order, standings and tiebreaks;
`TeeBoxes`: a hole's tee boxes from the tee areas mapped around it, and the hole as played from one; `ClosestToPinSetup`, which
is kept in `settings.json`), tested in `tests/GrimesGolf.Tests/ClosestToPinTests.cs`. In the game each player has a one-hole
`Match` of their own that goes back to the tee for every shot, with strict house rules (no gimmes), and the round that was
loaded waits on the same shelf practice uses.

Online play is `Main.Online.cs` (the game side) and `OnlinePanel.cs` (the lobby); the networking is in
`src/GrimesGolf.Online` and the server in `src/GrimesGolf.Relay`.

Carry/total/apex, bounce and roll come from the app's own physics engine (`src/GrimesGolf.Physics`, see its README:
aerodynamic flight, bounce and roll over the course ground, and the lie model), not from the monitor, so expect them
to differ somewhat from the Square app (and the Garmin Golf app). The engine's coefficients and the lie effects are provisional
and not yet validated against measured shots; every one can be adjusted in the physics tuner (the values and their
defaults are listed in `GrimesGolf.Core/PhysicsTuning.cs`, and `ActivePhysics` feeds them to every simulation the
app runs). Course rules (lies, roll, holing, penalties) live in
`GrimesGolf.Core/Course` and are unit-tested (against hand-made holes in `tests/GrimesGolf.Tests/TestCourse.cs`). Surveyed
trees are in play (balls hit them); trees planted on a course without a survey are scenery only.

The world and UI are built in C# (`RangeWorld`, `CourseWorld`, `ShotPlayer`, `CameraRig`, `Hud`); `Main.tscn` is
just the root.

**Units.** The game is US-only: players see yards (long distances), feet and inches (putts, slopes, heights, spin
offsets) and mph, never metric. Inside the code every length is a **world unit** (wu): course coordinates, heights,
ball paths, the physics engine and the Godot scene all use it, speeds are wu/s and accelerations wu/s². One world
unit is 1.0936 yd (1 yd = 0.9144 wu), so the numbers in the physics and the scene are not rescaled; only the
edges convert, with `Units` in `GrimesGolf.Core/Course/Hole.cs`
(`WorldToYards`, `YardsToWorld`, `FeetToWorld`, `WorldToFeet`, `WorldSpeedToMph`) and `UnitConversion` in
`GrimesGolf.Physics` (the same, plus `InchesToWorld`, `WorldToInches` and `MphToWorldSpeed`). Names say what they hold:
`...Units` is a length in wu (`GimmeUnits`, `RadiusUnits`), `...Wps` a speed in wu/s, `...Yards`, `...Feet` and
`...Inches` are already converted for display. Monitors that report metric lengths (the Square's ball position and
impact point) are converted to inches where the packet is read. Two saved formats keep older field names so existing
files keep working: `GimmeMetres` in settings and rounds (the gimme circle in wu), and the `height_m,crown_m` header
of `trees.csv.gz`; their values are in wu.

## Course data

A course is a folder (`CoursePack.cs`): `course.json` (`id`, `name`, `place`, `description`, `version`, and for a course
with any, its `landmarks`: see [Props and life](#props-and-life)), `map.osm`, and
optionally `ground.dem`, `trees.csv.gz` and the scenery's `horizon.dem` and `horizon.cover`
(see [The land around a course](#the-land-around-a-course)). The app looks in two places: `courses\` beside the exe (in the project,
`src/GrimesGolf.Godot/courses`), which ship with it, and `courses\` in the data folder, which are downloaded. If a
course is in both, the higher `version` wins. To add one, see [Adding a course](#adding-a-course).

### Mapped courses (OpenStreetMap)

`OsmCourse.cs` builds a course from OpenStreetMap data: `golf=hole` lines (ref, par, name), `golf=tee`, `green`,
`fairway`, `bunker`, water hazards / `natural=water`, ditches and streams, cart paths (`golf=cartpath`, or paths
tagged `golf_cart=yes`; about 3 yd wide unless `width` is tagged, and `bridge=yes` ones carry the path over water), woods,
and the `leisure=golf_course` outline (out of bounds).
Holes without a mapped fairway get a generated one; duplicate or missing hole numbers are fixed by routing (the
next tee nearest the last green). What it fixed or generated is printed to the log when the course loads.

Courses often sit side by side, so a box round one catches its neighbors. Only hole lines inside the outline named by
the course's `name` count. If that still leaves more than 18 with some numbers duplicated (a par-3 course inside the
same outline, as at Payne's Valley), the duplicates are settled by which line is nearest the next or previous hole.
Neighbors' greens and bunkers stay as scenery. A real bonus hole mapped without its own number won't be included.

Cart paths are concrete: a ball landing on one bounces higher and runs further (tune it under Physics → Bounce &
roll → Cart path). A ball that stops on a path gets free relief, moved to the nearest point no nearer the hole that's
2 ft clear of every path (room for the stance) and on grass, not in a bunker, on a green or in water.

Deer Run's map is `src/GrimesGolf.Godot/courses/deer-run/map.osm`. To pick up map edits (for example, after tracing
its fairways, ponds and woods on openstreetmap.org), re-download it, and raise `version` in its `course.json`:

```
./tools/fetch-osm-course.ps1
```

Map data © OpenStreetMap contributors, under the [Open Database License](https://opendatacommons.org/licenses/odbl/);
the app shows this credit under the scorecard.

Ground elevation comes from the USGS 3D Elevation Program (about 3 ft lidar-derived DEM, public domain), embedded as
`ground.dem` in the course folder; re-download it with `./tools/fetch-elevation.ps1` (same bounding box
as the map). Where the service has only coarse data, the trees' lidar gives the ground instead (below). It's
resampled to a grid of about 2 yd (`Terrain`), lightly smoothed, and each green is reshaped as a built
surface (its overall tilt capped at 3.5%, a little of its contour kept) so lidar noise doesn't read as bumps.

Ponds and lakes get a level surface over a carved bed (`Terrain.ShapePond`). 3DEP's lidar models are hydro-flattened
(a lake is flat at its water's height), so the level is that flat where the ground has a clear one: at least 6 grid
points more than 3 wu inside the outline, 60% of them within 0.02 wu of one height (`Terrain.Mode`), read from the
ground as sampled, before the smoothing rounds it into the banks, and no more than a quarter of the outline below
it. Where there's no such flat (a pond a few cells across, one dug since the survey, a lidar-ground course whose
ponds were interpolated over rather than flattened), or it agrees with the banks to 0.3 wu, the level is 0.1 wu
below the lowest ground along the outline, as it always was, so those courses keep their fingerprint. A flat above
part of the outline (an outline that strays down a dam's face, or a bank the smoothing lowered) has that stretch of
bank raised to 0.1 wu above the water, eased back into the ground over 4 wu or more (`Terrain.RaiseBanks`; never
inside a pond with its own level, at most 2 wu: beyond, the level is lowered to what 2 wu reaches). A creek running out
over such a stretch (water that follows the ground: a waterway's strip, a pond too sloped to lie level) is raised to
the water's level where it leaves, never above it, and eased back down its course over 8 wu for each wu of lift (at
least 8), its banks with it; just inside the outline the bed at its mouth shelves down from the edge as the carving
has it elsewhere, filled where the elevation data runs the creek's channel on under the lake. So the water flows out
over a lip, where it used to drop off the pond's edge past a crescent of carved bed. With a flat, a pond may have up
to 2% of its inside more than 3 wu above the water (an unmapped island, a dock) and still lie level; without one, any
point that high leaves the water following the ground. A pond's water surface is drawn only over the modeled ground
(the land around past its edge wasn't carved or banked for it), and the sea from the land around isn't drawn over or
under a pond that lies level (`TerrainGround`'s dry mask), whose own level is also where a ball splashes into it
(`Hole.WaterSurfaceAt`). A tee whose level ground (its flat margin) comes within 2 wu of a pond that lies level is built
at least 0.2 wu above the water (`TeeGround.PondFreeboard`, `Terrain.PondFloor`), its neighbors drawn up with it.
Round the pads, a bank the leveling left steeper than `TeeGround.MaxShoulder` (0.6), and steeper than the hill was, is
spread over up to 36 wu of ground (`Terrain.EaseBanks`). Greens never move; sand and ponds give way only to a bank steeper
than 0.85, and a pond's bed stays under its water. `CourseTool tees <folder of courses> [course id]... [--steep <file>]`
reports every course's tees, and with `--steep` each pad with a spot over 100% beside it.
`CourseTool ponds <folder of courses> [course id]... [--tsv <file>] [--fingerprints <file>]` lists every pond the flat
moved, with what the level was worked out from, and any tee still below the water beside it.

The trees come from the same lidar, kept as `trees.csv.gz` in the course folder and read
by `TreeSurvey.cs`; the course keeps the ~9,900 within 165 yd of it, and the scenery plants each one at its height
and crown width (tall, narrow ones mostly as conifers, wide ones as broadleaf), leaving only the camera spot behind
each tee clear. A course without tree data still gets trees planted at random between the holes. Re-make the file
with `./tools/fetch-canopy.ps1` (Python 3 with numpy and `laspy[lazrs]`; `-Install` installs them): it downloads
the 3DEP point cloud over the box from the public USGS Entwine point tiles on AWS (newest survey, cached in
`%LOCALAPPDATA%\SquareRange\ept-cache`, which `make-course.ps1` clears after itself), makes a canopy height grid (highest return minus ground), and finds the
tree tops with their height and crown radius, grouped as single trees, groups of 2-5 and dense woods (one row per
tree; `-Preview` also draws a PNG, in the cache folder, to check it by eye).

The USGS bucket names many surveys differently from The National Map (`USGS_LPC_SC_Charleston_2016_LAS_2019` for
`SC_Charleston_2016`), which left 91 of the local courses without trees until the script read the bucket's own list of
names (cached for a week in `%LOCALAPPDATA%\SquareRange\lidar-index`). Where none of those The National Map lists has
points over the box, it looks for sets by their bounds instead (each set's `ept.json`, read once into
`usgs-ept-bounds.json` there), since the bucket has some The National Map leaves out or names otherwise (Tennessee's 27
County, Kentucky's statewide set). Where 3DEP still has no survey over the box, or
NOAA has one at least six years newer, the lidar is NOAA's: the Digital Coast sets NOAA publishes as Entwine point tiles
in the public bucket `noaa-nos-coastal-lidar-pds`, found from NOAA's catalog of them (`entwine/stac/
noaa_item_collection.json`, 190 MB, read once a month into an index of their outlines in the same folder, about
25 MB). Those are in UTM, which the script works out itself. Their first line credits NOAA (public domain; a courtesy, as for the shoreline). Where
the 3DEP elevation service has only coarse data over the box (cells over 3 wu at most of a grid of points it's asked
about: the 10 m and 1/3 or 1/9 arc-second models), the lidar's ground returns become the ground: `make-course.ps1`
puts them into `ground.dem` where there are any (the service's heights elsewhere, eased together over 10 cells, the
lidar moved up or down to meet the service's heights so the land around and the sea's level still fit). Where no
lidar covers the box at all, the trees are estimated from NOAA C-CAP's 1 m tree canopy (its image service, in the
states it has mapped), or from the tree cover of ESA WorldCover 2021 (10 m, read in pieces from its public files on
AWS; CC BY 4.0, so `TreeSurvey.CreditOf` adds its credit to the course's) where C-CAP has none: one tree for each patch of canopy and one every 7 wu in woods, crowns out to the canopy's edge,
heights a regional default (15 wu in Hawaii, 25 west of the Cascades, 20 in Montana and Idaho, 8 for the Southwest's
pinyon and juniper, 12 in the rest of the dry West, 18 elsewhere). The same
fills the part of the box a lidar survey has no points over, when that's more than 2% of it (NOAA's coastal sets
often stop at the shore or the airport fence). The file says `# estimated:` in its comments (and from which cluster
on, when only some are); the game reads them as any other trees. Trees from any source keep clear of the tees
at load (`Course.StandingTrees`, `TeeGround.TreeClearance`).

Stray returns in the air (birds, noise) would each be a tree, so a canopy cell more than 8 wu above its neighbors
with nothing else half as high within 3 cells is lowered to them (`despike`).

`Course.StandingTrees` also leaves out the trees under a roof: a trunk inside a building's footprint, or in (or within
half its crown, at most 3 wu, of) a grandstand, tent or tower of the landmarks. In the Lowcountry it adds the
palmettos the lidar can't see under the canopy (`Understory`: a palm of 5 to 9 wu under about a third of the big
broadleaves, the same on every copy). Where either changes a course's trees, the standing trees go into its
fingerprint (`Course.TreesChangedAtLoad`). In the desert, which surveyed trees play as palms, as columns (saguaros,
Joshua trees) and, being short, as broadleaves whatever their crowns suggest (`TreeShape.FormOf`) goes into it too.

`./tools/update-lidar.ps1` does the same for courses already made: trees for those without (lidar, else C-CAP, else WorldCover), the
lidar's ground for those whose elevation is coarse. It backs up each course's files first (to
`%LOCALAPPDATA%\SquareRange\course-backups\lidar-<time>` unless `-Backup` says where), marks the conifers, raises the
version, checks the course loads (putting it back if not, or if its fingerprint didn't change because every tree
lies beyond the course's edge), and logs the fingerprint before and after in `runs.csv` there. `-List` only says what
it would do. A survey with (almost) no ground returns classified over the box can't give canopy heights, so the
script moves on to the next survey over it.

### The land around a course

Past the modeled ground (which stops 200 wu beyond the course), the game draws the real land out to the horizon from
two more files in the course folder, both made by `./tools/fetch-horizon.ps1` (same bounding box as the map; it reaches
4 km further on every side):

- `horizon.dem`: 3DEP elevation at about 10 wu cells, in the same format as `ground.dem` (about 1.5 MB for Deer Run).
- `horizon.cover`: what covers that land, from the USGS Annual National Land Cover Database at its 30 m cells
  (`LandCoverGrid` in `Horizon.cs`: forest, pasture, crops, water, towns; about 20 KB).

Outside the lower 48 the script reads other sources (Alaska: 3DEP and the CEC's 2010 North American land cover; Hawaii:
3DEP and NOAA C-CAP; anywhere else: the Copernicus 30 m elevation model and ESA WorldCover from AWS open data), maps
their classes onto NLCD codes (snow and ice are 12, `LandCover.Ice`), and fills gaps in the national data (the sea, a border) from Copernicus and WorldCover.
Abroad, `fetch-elevation.ps1` takes the course's own ground from the Copernicus model too, smoothed, as there's nothing
finer: broad slopes, no humps or hollows.
Those two must be credited, so when either is used the credit goes after the cells in `horizon.cover` and the course
shows it under the hole's name (`LandCoverGrid.Credit`). Downloading and the TIFF reading (Deflate, LZW, predictors,
cloud-optimized windows by HTTP range) are in `tools/GeoRaster.cs`, shared with `fetch-elevation.ps1`; every request
has a timeout and retries, and `-MaxSeconds` (300) bounds the whole run.

`HorizonGround.cs` draws it: a collar that starts from the modeled ground's own edge points and eases into the surveyed
heights over 50 wu (so there's no step where the ground ends), then three rings of cells that double in size (10, 20
and 40 wu; twice that on Low), then flat ground past the survey's edge. Woods are raised by a canopy's height and
shaded as tree crowns; there are no tree models out there. The fog is thin enough for hills a few kilometers off to
show through it.

These files are **scenery only**, but for the sea. Physics never reads the rest of them, they aren't part of
`CourseFingerprint` (a test pins Deer Run's), and a course without them, or with broken ones, loads and plays the same
with the flat apron `TerrainGround.cs` always drew. The iPad build keeps the apron. `make-course.ps1` fetches them for
new courses, and carries on without them if the services don't answer.

**The sea.** Open water in the cover (the sea, a great lake: `Sea` in Core) is drawn as an ocean (`Ocean.cs`), and
where that ocean lies over the course's own ground the ground is water to the ball (`SeaSheet`, found once when the
course loads and shared by play and drawing, so it is in the fingerprint of a course that has one). The cover's 30 m
cells put the shore in steps, so a course with a sea also keeps the coast as a surveyed line, after the cells of its
`horizon.cover` (`Shoreline`; versions of the app from before it stop reading after the cells or the credit, and play
such a course with the cover's sea). Over the modeled ground and 250 wu round it, `ShoreField` turns the line into a
distance from the shore every 4 wu, which `Sea.ShoreAt` and `Sea.At` read in place of the cells: the sheet stops 8 wu
inland of the line (60 from the cover's shore), its surf follows the line, and the tees' clearance is cut from it
smoothly. The line may move the cover's shore at most 90 wu, so a survey's line round a fish pond or up a creek the cover
calls land doesn't make them sea; past 120 wu from any line, and at the field's edge, it eases back into the cover's.
The line is high water, but the modeled ground's sea is the water the lidar was flown over, often at a lower tide: on a
wide beach that leaves a dry flat tens of wu across in front of the line. So where the line runs over a beach (some 80
wu of it on ground gentler than 0.12 over the modeled ground), the one sheet is raised to the sand's height along
the line (the height a quarter of the line's points on the beach are lower than: where the sand there is higher the
water stops a few wu short, which plays better than running on past the line), never lowered and never more than 2.5
wu (`SeaSheet.BeachHeight`), and the water reaches the line in play and drawn alike. Cliffs, rocks and sea walls don't count, so a rocky coast keeps the survey's level. No
surveyed tree stands in the sheet's water or within 2 wu of it (`Course.InSea`, applied to `StandingTrees`, which are
both what is drawn and what a ball meets; named trees stay where they're put), and the trees the scenery plants where
there's no survey keep 12 wu off it, off the beach.
`CourseTool shore <course folder, or folder of courses> [id]...` fetches it (`make-course.ps1` runs it for a new course
with a sea, and it adds one to courses made before): in the United States NOAA's Continually Updated Shoreline Product
(mean high water from lidar and imagery, good to a few meters, Great Lakes included), read from the zoom-15 vector tiles
NOAA's Shoreline Data Explorer draws (`nsde.ngs.noaa.gov/cusp/tiles`); anywhere else, or where CUSP has nothing,
OpenStreetMap's `natural=coastline` from the Overpass API; and for an inland "sea" neither covers, the outlines of
OpenStreetMap's lakes, rivers and reservoirs (`--source=water` asks for those alone). `--only-without` skips courses that
have a line, and `--raise-version` raises the version of each course it writes. Pieces are joined end to end and each line turned to run with
the water on its right by asking the cover which side the sea is on: a closed line (an island, a pond) whole, an open one
a stretch at a time (joined pieces run a beach on up a marsh's creeks, which mustn't outvote it), and what it can't place
is left out. Past the end of a line that stops, the cover's shore takes over again within 40 wu. Requests go
one at a time, with retries and timeouts, and are cached in `%LOCALAPPDATA%\SquareRange\shore-cache`. A course whose
line is NOAA's shows "Shoreline: NOAA National Geodetic Survey, ..." under the hole's name.

A lake the map outlines (`SeaSheet.IsLake`) differs from a coast: the survey has already made it flat at its level, so
its sheet lies 0.2 wu above that rather than 0.5, with no tide and no surf. On a coast, the ground up to 75 wu inland of the
line, gentle and no more than 2.5 wu above the water, is beach (`SeaSheet.IsBeach`): drawn as sand and played as waste
where nothing else is mapped. An islet of a dozen cover cells or fewer, nowhere over 1 wu above the water, is dropped (`Sea.Find`).


## Graphics

The 3D look is built in code (see [the graphics upgrade plan](graphics-upgrade-plan.md) for where it's going and
the rules it keeps: nothing drawn may change where a ball goes). To compare a change, take the same views before and
after:

```bash
godot --path src/GrimesGolf.Godot --windowed --resolution 1600x900 -- --course --hole=8 --graphics=High --no-hud --no-flyover --screenshot=pond.png --screenshot-delay=7
```

Useful views on Deer Run: the tee on hole 1, the tee on hole 2 (trees close by), hole 8 (a par 3 over a pond), hole 3
(looking toward the edge of the property), `--range`, and any of them with `--weather=Wet`. `--view` holds the camera
anywhere else.

### Trees

Up to the horizon's woods, each tree stands where it was surveyed (`trees.csv.gz`), at its measured height and spread.
With the tree models built (`./tools/trees/build.ps1`, which needs Blender; see [tools/trees/README.md](../tools/trees/README.md)),
`ModelTrees.cs` draws the pack of the course's region (`TreePacks` in Core; see
[Publishing scenery packs](#publishing-scenery-packs)). The one pack so far, `trees-southeast`, is seven species of
north Alabama (white oak, water oak, sweetgum, tulip poplar, loblolly and shortleaf pine, eastern redcedar), each in
three builds, chosen per tree by `TreeCatalog` in Core: its kind from
`TreeShape` as before, its species mostly that of the trees around it, its build the one nearest its own proportions.
A tree is the full model up close, a light model further off and a card with a picture of it (from the right side,
lit by baked normals) beyond that; each tree chooses by its own distance in the vertex shader and cross-fades with a
dither. The distances per preset are `Ranges` in `ModelTrees.cs`; leaves and limbs move with the hole's wind.

The models are in git with **Git LFS** (`scenery/trees/<pack>`, several hundred MB; `git lfs pull` fetches them), but not in the installer: the app downloads them as a scenery pack
(see [Publishing scenery packs](#publishing-scenery-packs)). Until it has, and on the Low preset and the iPad, the
trees `TreeFactory.cs` builds in code are drawn. Every model sits inside the shape `TreeShape` flies balls past (the build checks it,
and a test checks the build's copy of the shape), so which tree is drawn changes nothing about play.

On an RTX 4060 at 1080p, hole 8 of Deer Run runs at about 155 frames a second on Medium, 110 on High and 68 on Ultra
with the models (166, 117 and 82 with the built-in trees).

### The sky and the weather

On Medium and up the sky is drawn by a shader (`SkyDome.cs`): a clear sky with a layer of cumulus that has thickness
(flat bases, heaped tops covered in round puffs from a 3D noise, lit from the sun's side and shown several times
brighter than the blue around them, after the cumulus in the photograph). A ray crosses the layer in long steps and
goes on in short ones wherever it meets cloud (`SkyDome.Steps` per preset). Low and the iPad keep the photograph
(`assets/sky`). The sun never moves: there is no time of day.

The clouds overhead are the ones that shade the ground. `cloud_amount` in `Scenery.CloudGlsl` says how much cloud
stands over a spot; the sky draws cloud where it passes the level in the `cloud_cover` global, and `cloud_light` (used
by every ground, grass and tree shader) looks the same amount up along the line to the sun (`cloud_sun`), so a shadow
lies under its cloud and moves with it. `WeatherLook.cs` moves both (`cloud_shadow.xy` is how far the clouds have
drifted): slowly in calm air, faster and the wind's way otherwise.

`WeatherLook` also holds what each weather sets, sky included (the `Look` record: cover, cloud height and depth,
colors, haze, sun, fog): mild is fair-weather cumulus, hot has fewer and higher clouds in haze, cold more and flatter
gray ones, wet a low overcast with the shadows merged into an even dimness. A change of weather comes on over four
seconds. The sky also lights the scene (ambient light and reflections); its lighting map is kept at 256 pixels and
redone a little each frame.

With the tree models and this sky, hole 8 of Deer Run runs at about 140 frames a second on Medium, 100 on High and 64
on Ultra (RTX 4060, 1080p).

### The ground up close

- **Photos per surface.** `Scenery.TurfGlsl` holds the ground's photographs: long grass for the rough, close-mown
  turf (`fine_*`) for fairways, tees, collars and greens, raked sand for a bunker's floor and soft sand
  (`sandface_*`) for its faces. The terrain shader (`TerrainGround`) reads each one only where its surface shows.
- **Ragged edges.** Within about 45 wu of the camera the line between two surfaces follows the grass photo, so
  rough reaches into a fairway blade by blade instead of along a clean curve. Only the picture moves: the lie under
  a ball still comes from the course's shapes. Off on Low (`ground_detail`).
- **Baked shade.** `GroundShade` (Core) works out once per course how much open sky each 2 wu of ground sees:
  hollows and the feet of banks are darker, and so is the ground under each tree's crown. `Scenery.SetGroundShade`
  hands it to every ground shader as the global `ground_shade` (`Scenery.ShadeGlsl`); with no terrain it's white.
- **Wet ground.** The global `ground_wet` (set by `WeatherLook`, 1 in Wet weather, blended as the weather turns)
  darkens turf and sand and makes them shine.
- **Marks.** `GroundMarks` draws a divot where an iron or wedge is struck off fairway, fringe or rough, and a pitch
  mark where a ball falls steeply onto a green: decals, the newest 24, wiped on a new hole. They change nothing
  about how a ball rolls.

### Water

Ponds are level sheets over the carved bed (`Scenery.Water`); creeks are part of the ground and share the ripples
(`Scenery.WaterGlsl`).

- **Depth and the shore.** How deep the water is under a pixel comes from the depth buffer: clear over the shallows
  where the bed shows, dark in the middle, with small waves lapping at the edge and a broken line of foam.
- **Reflection on every preset.** The water makes its own mirror image (`water_mirror`): the sky's colors as the
  weather has them (`sky_zenith`, `sky_horizon`, `sky_cloud`, set by `WeatherLook`), the clouds that are really
  overhead (the same `cloud_amount` the sky and the shadows use), and low down the dark of the woods, so a pond in
  front of trees isn't sky-blue to its far bank. It needs nothing on screen, so Low gets it too; the sun's glint is
  still the engine's.
- **Wind and rain.** The chop grows with the wind and runs before it (`scenery_wind`, shared with the trees), and in
  Wet weather raindrops spread rings (`rain_rings`).

### Props and life

- **Tee furniture.** `CourseProps.BesideTee` (Core) finds a spot for a bench and a ball washer beside each tee: off
  the line of play, behind the front of the tee, on the cart path's side, on grass. `Props` models them in code and
  `CourseWorld.AddTeeFurniture` stands them there. They're scenery: a ball flies through them.
- **Buildings.** `OsmCourse` keeps the footprints of mapped buildings (`building=*`) in `Course.Buildings`, and
  `Props.Building` raises each into a plain house with a hipped roof. A ball comes off them, and they're part of the
  course's fingerprint (see "Buildings and their heights"). `OsmAnonymizer` now keeps the `building` tag; Deer Run's map was anonymized before it did,
  so it has none until its map is fetched again.
- **Landmarks.** A course's own scenery that the map doesn't tell (`CourseLandmarks` in Core): which of its mapped
  bridges are stone arch bridges, and the outlines of its azalea beds. It's hand-made, in latitude and longitude, in
  `tools/landmarks/<course id>.json`; `make-course.ps1` puts it into the course's `course.json` as `landmarks`
  (an app from before landmarks passes over it). `Landmarks.cs` models both in code: a fieldstone bridge on the mapped
  bridge's line (a footbridge is kept in the map only where it's named here), with arches over the water it crosses, a humped turf deck and a low curb each side (the ground
  shader leaves the flat painted bridge out there); and a few hundred bushes in bloom over the rough inside each
  bed, in drifts of pink, clear of tree trunks. Georgia Pines has them at the 12th (three bridges on the creek, a bank
  of azaleas behind the green). Scenery only, and no part of the fingerprint: a ball flies through the bushes, and one
  that stops on a bridge lies on the path at the level of the ground, under the model's deck. To add a bed or move
  one, edit the file and make the course again (or, to try it, paste the file into the `landmarks` of a copy of the
  course in a `--data=` folder).
- **The flag** ripples with the wind's speed and hangs limp in a calm (`Flagstick.SetWind`); a flag nobody gave a
  wind (the range's targets) is the stiff board it was.
- **Leaves and birds** (`CourseLife`, not on Low): in a wind of 8 mph or more a gust of leaves blows past now and
  then, and every minute or so a few birds cross high over the trees, well off to one side and above where a shot
  flies. Birds make no sound yet.

With the ground, the water and the props, hole 8 measures within a few percent of where it was on Low (240 to 260
frames a second from run to run, against 256 before; RTX 4060, 1080p) and the same as before on Ultra.

## Online play on one PC

Run a relay locally:

```bash
ASPNETCORE_URLS=http://127.0.0.1:5080 dotnet run --project src/GrimesGolf.Relay
```

Then two copies of the game (a debug build), one hosting and one joining:

```bash
godot --path src/GrimesGolf.Godot -- --relay=ws://127.0.0.1:5080/ws --data=user://host --no-bluetooth --fake-monitor
```

```bash
godot --path src/GrimesGolf.Godot -- --relay=ws://127.0.0.1:5080/ws --data=user://friend --no-bluetooth --fake-monitor --auto-play
```

In the first, pick Online Round and Host a Lobby; in the second, Join with the code it shows. Plain `ws://` is only
accepted for a relay on this machine or the local network, or in a debug build; real relays use `wss://`.
