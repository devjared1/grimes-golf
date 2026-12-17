# Grimes Golf

A golf simulator for the garage: hit real balls into a net with a **Square Golf Omni** or **Garmin Approach R10**
launch monitor and play real courses in 3D, or practice on a driving range. It has its own ball-flight physics, hot-seat play for up to
four players, team games, and online rounds with friends at their own simulators or on a web page.

Built with Godot 4.7 (.NET) and C#. Windows only, because it talks to the monitor over Windows Bluetooth LE.

> This is an independent project, not made or endorsed by Invant / Square Golf or by Garmin. Neither publishes an
> SDK; the monitor protocols come from community reverse-engineering work (see [Credits](#credits-and-data-licenses)).

## Contents

- [Features](#features)
- [System requirements](#system-requirements)
- [Installation](#installation)
- [Quick start](#quick-start)
- [Online play](#online-play)
- [Building from source](#building-from-source)
- [Project layout](#project-layout)
- [Documentation](#documentation)
- [Known limitations](#known-limitations)
- [Roadmap](#roadmap)
- [Credits and data licenses](#credits-and-data-licenses)
- [License](#license)

## Features

- **Square Golf Omni over Bluetooth LE**: finds and connects to the monitor by itself, follows the player's club and
  hand, and reconnects automatically if the link drops.
- **Garmin Approach R10 over Bluetooth LE** (new, not yet tested on a real R10): connects straight to the R10, with no
  phone app, connector or subscription, and its shots play exactly like the Square's. See the
  [user guide](docs/user-guide.md#garmin-approach-r10) for pairing it.
- **Other monitors through their GSPro connector**: it can stand in for GSPro's Open Connect server, so a Rapsodo
  MLM2PRO or any other monitor with a GSPro connector app sends its shots here (off by default, in Settings).
- **Practice greens**: a big putting green with six holes and a chipping green with four, bunkers and every lie, to
  work on your short game: put the ball anywhere, aim at any hole, and see how your session is going.
- **A launch monitor hits the shots**: without one you can browse the courses, aim and read greens, but nothing can be hit
  from the screen.
- **Real courses**: Deer Run (Moulton, AL), all 18 holes from OpenStreetMap, on lidar elevation (about 3 ft resolution), with its
  ~9,900 real trees at their measured height and spread (oaks, sweetgums, tulip poplars, pines and cedars modeled
  down to the leaf, moving in the wind), and the real hills, woods and farmland around it out to the horizon.
- **A living sky**: clouds drift with the wind and their shadows cross the course under them; hot, cold and wet
  weather each have their own sky.
- **A course that feels lived-in**: a bench and a ball washer by every tee, flags that ripple in the wind and hang
  limp in a calm, leaves on a gust, a few birds over the trees, and the clubhouse where a course's map has one.
- **Water that looks like water**: ponds mirror the sky and its clouds, darken with depth, lap at their banks, roughen
  with the wind and dimple in the rain, on every graphics preset.
- **Ground worth a close look**: close-mown turf, soft bunker faces, shade in the hollows and under the trees, a
  shine in the rain, and the divots and pitch marks your shots leave.
- **Own physics engine**: aerodynamic flight, wind, altitude and weather, bounce and roll by surface, slopes,
  sloping and rough lies, putts that break and lip out. Every value can be adjusted in a physics tuner.
- **Games for 1-4 players**: stroke play, scramble, best ball and match play; full 18, front or back 9, or par 3s;
  house rules for mulligans, gimmes and double-par pick-ups.
- **Made for guests**: large text options, full screen for a TV or projector, and a whole round can be played with a
  gamepad, wireless numpad or presenter clicker.
- **Nothing lost**: the round is saved after every shot and resumes after a crash; every shot and scorecard is kept
  per player.
- **Online play** (new in 1.0.5-beta): a relay server with 5-character lobby codes lets friends at different houses
  play one round together.
- **Remote players** (new in 1.0.5-beta): a friend with a launch monitor joins your round from a web page, with no
  app, and watches it as video.

The full tour of the screens, controls and options is in the [user guide](docs/user-guide.md).

## System requirements

The minimums below come from what the app is built against. Nothing has been benchmarked yet, so performance
figures are guidance, not tested limits.

### To play (every PC)

| | Required | Notes |
|---|---|---|
| Operating system | Windows 10 version 2004 (build 19041) or later, 64-bit; Windows 11 | The Bluetooth code uses the Windows 10 19041 APIs. |
| Graphics | A GPU with Vulkan 1.0 support | Godot's Forward+ renderer. On integrated graphics, use the Low or Medium graphics setting. |
| Display | Any size | Laid out for 1600×900 and scales with the window; full screen works on TVs and projectors. |
| Bluetooth | Bluetooth 4.0 (LE) or later, built in or a USB adapter | Only needed with a launch monitor. Don't pair a Square in Windows settings; a Garmin R10 is paired once, the first time it connects. |
| Launch monitor | Square Golf Omni or Garmin Approach R10, or another monitor through its GSPro connector app | Optional offline (shots can be hit from the screen). The original Square (non-Omni) isn't supported. R10 support is new and untested on hardware. |
| .NET | Nothing to install | The exported build includes the .NET runtime. |
| Input | Mouse and keyboard, or a gamepad, numpad or presenter clicker | |

### To play online

Both roles need everything above, plus (see [Online play](#online-play)):

| | Host (creates the lobby) | Guest (joins with a code) |
|---|---|---|
| Launch monitor | Square Golf Omni or Garmin R10, connected | Square Golf Omni or Garmin R10, connected |
| App version | The build every guest uses (versions must match exactly) | The host's build |
| Relay | Its address. A relay has to be deployed once, by anyone in the group ([how](docs/deploying-the-relay.md)) | The address and the 5-character lobby code, from the host |
| Network | Outbound internet to the relay (port 443 for a `wss://` relay). No port forwarding. | The same |
| Connection quality | A steady connection for the whole round: the host's PC plays every shot, so if it drops the guests wait (after 2 minutes they're offered the main menu, scores kept) | Can drop and rejoin: if their turn comes while they're gone, their players are skipped after 60 s, and play again from the next hole once back |
| PC kept on | Until the round ends. A paused round can be carried on within 12 hours. | Only while playing |
| Players at the PC | 1-3 | 1-3 (at most 4 across the whole lobby) |
| Chooses | Course, game type, holes, conditions, house rules; its physics tuning is used by everyone | Nothing: plays with the host's settings and tuning |

Each shot sends about 16 KB (an estimate), so bandwidth isn't a concern.

### To run the relay server

A small always-on machine with Docker, or a [Fly.io](https://fly.io) account; 256 MB of memory is plenty for a few
friends. See [Deploying the relay](docs/deploying-the-relay.md).

### To build from source

- Windows 10/11 to run and export the game (the code compiles anywhere, but Bluetooth and the export need Windows)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (the game and its libraries)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (the relay server and the online tests)
- [Godot 4.7.2, .NET edition](https://godotengine.org/download), plus its export templates to make a release build
- PowerShell for the scripts in `tools/`; Python 3 with numpy and laspy only to re-make the tree data

## Installation

Download `GrimesGolf-Setup-<version>.exe` from the [releases page](https://github.com/devjared1/grimes-golf/releases)
and run it. It needs no administrator password. To update, run the new version's installer over the old one; the
main menu says when there's a new one. The installer isn't code-signed, so Windows may warn about it: choose
**More info**, then **Run anyway**.

To build one from source instead:

```powershell
./tools/export.ps1
```

This exports the Windows build to `dist\Grimes Golf` and puts a **Grimes Golf** shortcut on the desktop. Pass
`-Godot "C:\path\to\Godot_v4.7.2-stable_mono_win64.exe"` if Godot isn't on the `PATH`, and `-NoShortcut` to skip the
shortcut. To make the installer as well, see [Publishing a release](docs/development.md#publishing-a-release).

Settings, saved rounds, shots and downloaded courses live in `%APPDATA%\Square Range 3D` (the app's earlier name,
kept so existing data stays where it is). Updating or uninstalling doesn't touch them.

## Quick start

1. Turn on the Square Golf Omni and **close the Square phone or tablet app**: only one app can hold the connection.
   Don't pair the monitor in Windows Bluetooth settings; it doesn't pair. With a **Garmin R10**, close the Garmin Golf
   app and turn the phone's Bluetooth off instead; the first time, put the R10 in pairing mode (see the
   [user guide](docs/user-guide.md#garmin-approach-r10)).
2. Start Grimes Golf. It opens on the main menu and connects to the monitor by itself (the status card at the
   bottom of the menu shows when it's ready).
3. Add the players in **Settings** (1-4, with names and left- or right-handed).
4. Pick **Practice**, then **Range**, **Putting Green** or **Chipping Green**, to warm up, or **New Round** to choose a
   course and game, then **Start Round**.
5. Hit the ball. Until a monitor is connected the Ready light says "No launch monitor" and nothing can be hit.

The [user guide](docs/user-guide.md) covers the course screen, game types, house rules, the controls for gamepad,
numpad and clicker, and the physics tuner.

## Online play

Friends at different houses play one round through a small relay server. The host's PC plays every shot; the others
are sent each outcome with the whole match after it and animate that, so scores can't drift apart.

**Status:** in the app since 1.0.5-beta. Two copies of the game on one PC have played through a deployed relay; a round
between two houses with real monitors hasn't been played yet, so expect rough edges. The design and progress are in
the [online play plan](docs/online-play-plan.md).

It needs a relay ([how to deploy one](docs/deploying-the-relay.md)), whose address everyone enters under **Online
Round**; nothing goes over the network until a lobby is opened. For friends on a web page, see
[Remote players](docs/user-guide.md#remote-players). To try online play by yourself, run two copies of the
game on one PC as described in the [development guide](docs/development.md#online-play-on-one-pc).

## Building from source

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

To run the game, open `src/GrimesGolf.Godot` in the Godot 4.7 .NET editor and press Play, or:

```bash
godot --path src/GrimesGolf.Godot
```

Command-line switches for development, the code layout of the game, and how to refresh the course data are in the
[development guide](docs/development.md).

## Project layout

| Path | What it is |
|---|---|
| `src/GrimesGolf.Godot` | The game (Godot 4.7, C#): worlds, camera, HUD, menus, input, online lobby |
| `src/GrimesGolf.Core` | Platform-neutral game logic: courses, rounds, scoring, house rules, the Square and Garmin R10 protocols, the device-neutral monitor interface, the GSPro Open Connect server, saved data |
| `src/GrimesGolf.Physics` | The golf physics engine: impact, flight, wind, bounce, roll, putting ([README](src/GrimesGolf.Physics/README.md)) |
| `src/GrimesGolf.Bluetooth` | The Windows Bluetooth LE scanner and links to the Square and the R10 (the only Windows-specific code) |
| `src/GrimesGolf.Online` | Online play: the relay connection, the messages, the host and guest sessions |
| `src/GrimesGolf.Relay` | The relay server (.NET 10, standalone), with a Dockerfile and `fly.toml` |
| `tests/` | xUnit tests for each of the above |
| `tools/` | The release build, and the scripts that find, make and publish courses |
| `installer/` | The Windows installer script |
| `docs/` | User guide, development guide, relay deployment, design documents |

## Documentation

- [User guide](docs/user-guide.md): screens, game types, house rules, controls, the physics tuner, saved data
- [Development guide](docs/development.md): running from source, command-line switches, code layout, course data, testing online play
- [Garmin R10 protocol notes](docs/garmin-r10-protocol.md): how the app talks to the R10, its sources, open questions and the first hardware test
- [Deploying the relay](docs/deploying-the-relay.md): Fly.io or any Docker host
- [Online play plan](docs/online-play-plan.md): design and status of roadmap 1.2
- [Browser play plan](docs/browser-play-plan.md): playing from a browser, streamed from your PC (in the app) or a rented GPU machine (not started)
- [Graphics upgrade plan](docs/graphics-upgrade-plan.md): the next level for the 3D look (horizon, trees, sky, ground, water, props) and cloud-delivered assets, as a handoff brief
- [Physics engine specification](docs/physics-engine-spec.md) and the [physics README](src/GrimesGolf.Physics/README.md)
- [Roadmap](ROADMAP.md)

## Known limitations

- **Real shots haven't been captured yet.** Bluetooth connection, device info, battery, state and disconnects have
  been run against a real Square (hardware 1.5, LM firmware 1.10.29); shot parsing is covered by tests.
- **Unverified monitor details:** club codes for 5W / 7W / 4H / 3I / LW, the left-handed club face and path signs,
  and impact location.
- **The Garmin R10 hasn't been tried on a real one yet.** Its support is built from community reverse-engineering
  and tested against a simulated R10; pairing from the app, the handshake on current firmware and the left-handed
  signs need a real device (the [protocol notes](docs/garmin-r10-protocol.md#open-questions) list them). The app
  doesn't send the R10 its distance to the tee yet.
- **Physics isn't calibrated.** Carry, total and roll come from the app's own engine, not the monitor, and haven't
  been validated against measured shots, so expect them to differ from the Square app. Every value can be adjusted
  in the physics tuner.
- **Trees are scenery**: balls don't hit them yet.
- **Online play** hasn't been played between two houses yet (see above).
- **GSPro connectors** are tested against the Open Connect spec and messages copied from the connectors' code, not yet
  with a real connector and monitor. Club data beyond club speed (path, face, attack angle) isn't used yet.

## Roadmap

See [ROADMAP.md](ROADMAP.md). Next up: proving it on real hardware (0.8), the 1.0 release checklist, party games
(1.1) and online play (1.2).

## Credits and data licenses

- Map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors, under the
  [Open Database License](https://opendatacommons.org/licenses/odbl/). The app shows this credit under the scorecard.
- Elevation and tree data: [USGS 3D Elevation Program](https://www.usgs.gov/3d-elevation-program) lidar, public
  domain.
- Trees where no lidar covers a course: NOAA C-CAP's tree canopy, public domain, or the tree cover of
  [ESA WorldCover](https://esa-worldcover.org) 2021, © ESA WorldCover project, modified Copernicus Sentinel data
  ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)). The app shows that credit with the map's on those courses.
- Land cover around the course: [USGS Annual National Land Cover Database](https://www.usgs.gov/centers/eros/science/annual-national-land-cover-database), public domain.
- Tree models: made by this repository's own scripts with [Blender](https://www.blender.org) (`tools/trees`); bark
  photos from ambientCG, CC0.
- Sky and ground textures: Poly Haven and ambientCG, CC0 (see
  [assets/CREDITS.md](src/GrimesGolf.Godot/assets/CREDITS.md)).
- Square Golf protocol: the community reverse-engineering notes in `divotmaker/allsquare`.
- Garmin Approach R10 protocol: ported from [gsp-r10-adapter](https://github.com/mholow/gsp-r10-adapter) by mholow
  (MIT, notice in [NOTICE](NOTICE)), cross-checked against [10over](https://github.com/divotmaker/10over)
  (Apache-2.0 / MIT), whose protocol bytes are also used as test fixtures.
- GSPro Open Connect: GSPro's published v1 documentation, and what the `mholow/gsp-r10-adapter` and
  `Duwaynef/MLM2PRO-BT-APP` connectors send and expect. Not affiliated with GSPro.
- Built with [Godot Engine](https://godotengine.org) (MIT).

## License

The code is released under the [MIT License](LICENSE). The map, elevation and texture data listed above keep their
own licenses: in particular, the OpenStreetMap data is under the ODbL, which asks for the credit and for changes to
the data itself to be shared alike.
