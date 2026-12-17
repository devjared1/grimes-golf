# Browser play: plan

## Status (2026-12-10)

| # | State |
|---|---|
| S1 | Built, and passing against the fake monitors. **Square: works** (iPad, Bluefy, public relay: three shots, 2026-12-10). **R10: works** (iPhone, Bluefy, public relay: a real shot, the same day, with the Square in the same lobby on an iPad and the two taking turns). Chrome on Android not yet tried. |
| S2 | **Answered by B4's video rather than the script.** The game's video played on an iPhone in Bluefy on 5G, away from home, with STUN only: no TURN server was needed on that network, and a press on the page showed in the video in well under a second. Still to measure: fps cost, and other phone networks. |
| B1 | **Done.** The tunnel, both remote links, and `RemoteHost`: a seat per page, whose turn it is told to every page, and the gate that takes shots and buttons only from the player who is up. Tested through the in-process relay, and for answers that are lost, late or doubled. |
| B2 | **Done.** (Chrome on Android is untried and optional: most players will be on an iPhone or iPad, in Bluefy.) The page has a full-screen view of the video with the turn and the buttons in a small window that drags, tried on an iPhone. The page joins the lobby, bridges the monitor, shows whose turn it is and has the buttons (aim, club, mulligan, flag, camera and views). Checked in headless Chrome against the probe with two pages, and by hand through the public relay with a real Square connected (every button arrived, 2026-12-10). Video is B4. |
| B3 | **Built; not yet played with a real monitor.** New Round's Player List has a Remote players switch beside Add (development builds only, like Play Online), with the link friends open and the video setting in a row under the heading. A page that joins becomes a player in the list and in the round being played; the monitor of the player up is the only one that can hit and the one sent the club and hand; the page's buttons run the game's commands. Checked with the game, the relay and a headless Chrome page: join, turn banner, aim buttons, Ready light. A shot from a remote monitor into the game is the next thing to try. |
| B4 | **Built, and watched on a phone on cellular data** (iPhone, Bluefy, 5G; under a second behind; no TURN). With Remote players on, the game starts ffmpeg and MediaMTX itself, captures its own window and the page plays it as WebRTC, the handshake going through the relay. Game Setup has a Video row (Off / 720p / 1080p). Checked with the game, the relay and a headless Chrome page: 1280x720 playing a second after joining. The video has the game's sound (measured in the stream; not yet listened to on a phone). **Not done:** a TURN server to point at (the setting is there, with no screen for it). |
| B5 | **Built; the phone's side not yet tried on a phone.** A player keeps their place through a page reload, the relay restarting and the game itself restarting mid-round: all three tried with the real game, a local relay and a headless Chrome page, and each came back by itself onto the same row, under the same lobby code. Not yet tried: a real phone going to sleep and waking, and a real monitor dropping and coming back, with the new page. |
| B6 | Not started. |
| C1-C4 | Not started. Path 2 (a rented GPU machine). |

The costs come from third-party price pages, the session limits from NVIDIA's notes and the press; they're starting
points to check, not quotes.

### Found while building S1 and S2

- **ffmpeg has no WASAPI loopback input**, so "game sound through WASAPI loopback" (Video, below) can't be done
  with ffmpeg alone. B4 needs another route: the game capturing its own audio bus and piping it to ffmpeg is the
  likely one. S2 streams video only.
- **Desktop Duplication (`ddagrab`) sent no frames on this PC** when tried from a script, with nothing in the
  game running; `gdigrab` gave a steady 30 fps. The script tries `ddagrab` first and falls back after 10 s. Whether
  `ddagrab` works with the game on screen is one more thing for S2 to answer.
- **A browser won't read the R10's serial number** (it's on Web Bluetooth's blocklist), so a remote R10 shows no
  serial. Nothing depends on it.
- **Bluefy on an iPhone connects to a real R10** (S1 step 1, 2026-12-10, R10 firmware 4.50): the chooser offered
  it by name, every characteristic was found (both MultiLink channel pairs), every read worked including the serial
  number, and all the subscriptions were accepted. Bluefy names characteristics differently (upper case, `2A19` for
  the standard ones), so the page now puts them in one form. Shots through the game's session (step 2) not yet tried.
- **An iPhone or iPad lists the Square as "BlueZ 5.54"**, the name inside the monitor, not the `SquareGolf(0d3c)` it
  advertises (seen in Bluefy's chooser and in LightBlue, 2026-12-10). A name filter doesn't find it in Bluefy, so
  the page lists every device there and says which one to pick.
- **The game's Square session works through an iPad** (S1 step 2, 2026-12-10: Bluefy 3.9.3, iPadOS 18.7, the relay
  behind a public Cloudflare tunnel, Square firmware 1.10.29). It armed, followed the ball sensor and gave three
  shots. Two things showed up:
  - Club numbers came 670 to 930 ms after the ball's, and a session waited 800 ms, so the first shot went out
    without them. A session over the tunnel now waits 2 s (`RemoteSquareLink.ClubWait`).
  - The tunnel dropped once for four seconds. The page rejoined the lobby and the session came back by itself, on
    the second try (the monitor dropped the first new connection after a few seconds; not explained).
- **The game's R10 session works through an iPhone, beside a Square on an iPad** (2026-12-10: one lobby, two pages,
  the public relay). The R10 registered, woke, armed and gave a shot with ball and club numbers; the Square's shot
  counted on its turn and the turn passed. Three things showed up:
  - The R10 went back to sleep three seconds after being woken (it was being carried into place) and stayed asleep:
    the second wake-up came inside the 10 s the session leaves between tries, and nothing tried again. Fixed in
    `R10Session`: the keep-alive's check now wakes one that is still asleep. Not a tunnel fault; the same would
    happen over Windows Bluetooth.
  - The R10 heard the Square's shot (it went to Recording at the same moment) and reported nothing from it. Two
    monitors in one room is not how this will be used, but the turn gate is what would stop a stray shot counting.
  - The Cloudflare quick tunnel dropped again (three times in an evening, each "no recent network activity" in
    cloudflared's log, each a few seconds). Every time both pages and both sessions came back by themselves. A quick
    tunnel is for trying things; the deployed relay shouldn't have this.
- **Video as built (B4):** the game captures its own window, encodes with the
  graphics card's H.264 encoder (the processor's if there is none) and follows the window when it moves. MediaMTX
  takes offers on `127.0.0.1` only. Both programs are tied to the game with a Windows job object: a first test left
  them running after the game had exited. With STUN, MediaMTX offered this PC's public address by itself.
- **Fixed after the phone test:** the video is now a capture of the game window itself (ffmpeg's `gfxcapture`,
  which needs ffmpeg 8.0 or later), so it shows the game whatever is in front of it; an older ffmpeg, or a PC where
  that fails, falls back to the window's part of the screen and says so in the log. Remote players' names are kept
  in `RemotePlayers` in settings.json and taken off the player list when the game next starts; one who comes back
  after remote players were switched off and on mid-round gets their own row again, not "Name 2".
- **Sound:** the game listens to its own master audio bus and pipes it to ffmpeg, which sends it as Opus beside the
  picture: only the game's sound, never the PC's. The page starts muted, as browsers insist, with a Sound button;
  going full screen turns it on. (Stamping the piped sound with its arrival time, as the picture is, made ffmpeg
  send none of it.)
- **The relay is on Fly.io** (`fly deploy --ha=false` from `src/GrimesGolf.Relay`), in place of the quick tunnel.
- **Looked into and left:** a player who joins mid-round is up straight away if the others have already teed off,
  which is the rule for anyone still on the tee, not a fault. Remote players stay in development builds, like Play
  Online, until a round has been played with a real remote monitor (B6). Nobody has a TURN server yet, so it has
  no screen.
- **Drops (B5).** Who a player is no longer hangs on the relay's number for their page, which a relay restart
  hands out afresh (the second browser back would have been taken for the first). The browser names itself in its
  hello, and the game keeps that name beside the row it plays (`BrowserPlayers` in settings.json). The lobby's code
  and this PC's secret for it are kept too (`BrowserLobby`) until remote players are switched off, so:
  - **the page reloads, or the phone sleeps:** the same browser, back on its row. After a reload the monitor has to
    be chosen again (a browser only lets a tap do that); after a sleep the page reconnects as soon as it's in front
    again, and drops a connection the relay has gone quiet on without waiting to be told.
  - **the relay restarts:** the game asks for its code back and gets a new lobby under it; pages keep trying.
  - **the game restarts mid-round:** carrying the round on opens the same lobby again by itself, and each page that
    finds it gets its row back with the round as it was. A page waits half an hour for a lobby it was in.
  - **a player's page stays away:** the game waits for them and says how to play on without them (Menu > Add /
    Remove Players). It doesn't skip them by itself.
  - **a player changes browser more than once:** the relay's four are the PCs that are there, not every one that
    ever joined. When a lobby is full, the one that has been gone longest gives up its place to someone new.
- **ffmpeg for the export:** `get-tools.ps1 -Ffmpeg` downloads a pinned LGPL build (BtbN's, checked against its
  SHA-256) with its licence and a note of where its source is, and `export.ps1` puts all three beside the game. It
  has the graphics cards' encoders, window capture and Opus; with no x264 in it, a PC with no graphics-card
  encoder falls back to OpenH264. The game runs it as a separate program. The pin is a month-end build, which
  BtbN keeps for two years: it needs moving on before late 2028.
- **The two programs aren't in the installer:** they'd add about 66 MB to it for everyone. The game downloads them (87 MB,
  once) the first time Remote players is on with video, into `video-programs\` in the data folder; friends can join and
  play meanwhile, and the line under the Remote players row says how far it is (`VideoPrograms.cs` in Core,
  `Main.VideoPrograms.cs`). They're run, so the zip's size and SHA-256 are in the code and no other zip is taken.
  `tools\streaming\pack-tools.ps1` makes the zip, with the licences in it, and with `-Upload` puts it on the `streaming`
  release: that has to be done before a version of the app that asks for it goes out. New programs mean a new zip
  (`-Version`) and its numbers in `VideoPrograms.cs`; the old zips stay up for the apps already out. To try it: serve
  `dist\streaming` and run a debug build with `--video-programs=http://127.0.0.1:8798/`.
- **TURN:** the relay gives a page in a lobby the TURN servers to use (`GET /ice?code=`): Cloudflare's, with a
  name and password made for the day from a key set on the relay (docs/deploying-the-relay.md). With no key set
  there are none. `?turn=only` on the page's address sends the video that way regardless, to check it. Only the
  page uses them: the game's video server needs none to be reached through one. (`TurnUrl`, `TurnUser`,
  `TurnPassword` in settings.json, or `--turn=` for a run, still give the game and its pages a TURN server of your own.)
- **Writes aren't waited for.** Each would cost a relay round trip, so they go out in order, a few to a message,
  and one that fails drops the connection. Reads and subscriptions are waited for.

## Context

Someone without a Windows PC or an iPad wants to play. Godot 4 can't export a C# project to the web yet, so the game
itself can't run in a browser. Instead, **the game runs on a PC with a GPU and is streamed to the browser as video**.
The browser also reads the player's own launch monitor over Web Bluetooth and passes it to that PC.

Two places to run the game:

- **Path 1, your PC hosts:** your desktop runs the round and streams it. You play at your own sim as usual, and 1-2
  friends join from a browser at their houses, hitting into their own monitors.
- **Path 2, a rented GPU machine:** the same thing in the cloud, started when a group wants a round and stopped
  after. Nobody needs a PC at all.

Path 2 is Path 1 plus two things: running with nobody at the keyboard, and starting and stopping on demand. So
Path 1 is built first, and nothing in it is thrown away.

## Approach

**The browser is a Bluetooth bridge, a gamepad and a video screen. The game does everything else.**

```
 Friend's house                                   Your PC (Path 1) or a rented GPU machine (Path 2)
┌────────────────────────────┐                   ┌─────────────────────────────────────────────┐
│ Chrome (Android, Mac,      │   wss, relay      │ Grimes Golf                                 │
│ Chromebook, Windows)       │◄─────────────────►│  RemoteSquareLink / RemoteR10Link           │
│  Web Bluetooth ◄──► monitor│  GATT bytes,      │   → the existing Square / R10 sessions      │
│  gamepad buttons           │  commands, turn,  │   → ShowShot, as for a local monitor        │
│  <video>                   │  video signalling │  ffmpeg (window capture, GPU encode)        │
│                            │◄═════════════════ │   → MediaMTX → WebRTC                       │
└────────────────────────────┘  WebRTC video     └─────────────────────────────────────────────┘
```

- **Bluetooth is tunnelled, not ported.** The page connects to the monitor and forwards raw GATT writes and
  notifications over the relay. On the game's side, a `RemoteSquareLink : ISquareDeviceLink` and a
  `RemoteR10Link : IR10Link` stand in for the Windows links, so the existing, tested `MonitorSession` and
  `R10Session` run unchanged: the Square's club and hand, the R10's handshake, keep-alive, wake-up and shot decoding,
  and the shot checks in `RangeShot.FromLaunchMonitor`. The page stays about 200 lines of protocol-free JavaScript,
  and a new monitor needs nothing new in the browser beyond its UUIDs.
- **The remote player is a hot-seat player.** They're a seat in an ordinary round on the streaming PC, whose shots
  come from their own monitor link. No `MatchSnapshot`, no second `Match`, nothing animated in the browser: everyone
  watches the one screen, which hot-seat turns already make natural.
- **Controls are the game's own commands.** The page's buttons send `Main.Command` values (aim, club, mulligan,
  flag, scorecard, camera), and menu navigation as the gamepad's `ui_*` actions. A whole round can already be played
  with a gamepad, so one mapping covers every screen without touching the UI.
- **Video is off the shelf.** ffmpeg captures the game window and encodes it on the GPU (`h264_nvenc`, `h264_amf`
  or `h264_qsv`); MediaMTX turns that into WebRTC. Browsers play WebRTC with a few hundred ms of delay, which golf
  doesn't notice.
- **The relay carries everything but the video**, including the video's WebRTC offer and answer. Nothing on your PC
  is opened to the internet.

### What's decided here, and you may want to change

1. **Remote seats live in hot-seat rounds, not in Play Online.** Mixing a browser player into an online round (two
   sims plus a browser) is possible later; v1 keeps the two apart.
2. **Tunnel the GATT bytes rather than port the protocols to JavaScript.** The cost is a relay round trip
   (about 50-300 ms) inside the monitor protocols, whose timeouts are 0.8-10 s (`MonitorSession.cs:196`,
   `R10Session.cs:40-44`). S1 checks it holds.
3. **The page is served by the relay** (`/play`), so it's on HTTPS (Web Bluetooth requires it) and on the same
   origin as the WebSocket.
4. **Chrome only.** Safari has no Web Bluetooth. Bluefy (an iPhone browser with Web Bluetooth) is worth a try
   but not promised.

## Structure

| Location | Contents |
|---|---|
| `src/GrimesGolf.Online/Remote/` (new, no Godot) | `RemoteMessages.cs` (the page's protocol), `GattTunnel.cs` (one page's monitor: connect, subscribe, read, write, notifications), `RemoteHost.cs` (a seat and a tunnel per page, the turn, the gate on shots and buttons; later video signalling), `RemoteSquareLink.cs`, `RemoteR10Link.cs` |
| `src/GrimesGolf.RemoteProbe/` (new, dev tool) | A console that hosts a lobby and runs the monitor sessions through a page, with lag added (S1) |
| `src/GrimesGolf.Relay/wwwroot/play/` (new) | `index.html`, `play.js` (lobby, Web Bluetooth bridge, buttons, WHEP video), `play.css` |
| `src/GrimesGolf.Relay/Program.cs` | Static files for `/play`. The relay's limit of 4 PCs to a lobby (the host and 3 pages) fits Path 1; Path 2's four pages and a host need it raised to 5 (`RelayOptions.MaxPcsPerLobby`) |
| `src/GrimesGolf.Godot/` | `Main.Remote.cs` (new: the lobby, a monitor session per remote player, the turn gate, the buttons); small hooks in `Main.Monitor.cs`, `Main.Shots.cs`, `Main.AutoPutt.cs` and `Main.OpenConnect.cs`; a "Remote players" row in Game Setup (`MainMenu.Setup.cs`) |
| `src/GrimesGolf.Godot/Streaming/` (new) | `GameStream.cs` starts and watches ffmpeg and MediaMTX and restarts them; `ChildProcesses.cs` makes sure neither outlives the game. (`WhepClient.cs`, which passes offers to `127.0.0.1`, is in `Online/Remote/`) |
| `tools/streaming/` (new) | `s2-video.ps1` (S2); `get-tools.ps1` (the pinned MediaMTX download, and optionally a copy of this PC's ffmpeg) for development runs and `tools/export.ps1` |
| `tools/cloud/` (new, Path 2) | Machine image script, start/stop service |
| `tests/GrimesGolf.Online.Tests` | The remote links against `FakeR10Device` and a fake Square over an in-memory relay, with added delay |

## Key design

### Lobby and seats

- **Turning it on.** The Player List's heading gets a switch, left of Add: **Remote players**. On creates a relay lobby (the same
  `create` envelope Play Online uses, `RelayOptions.Protocol` 1) and shows its 5-character code and a link,
  `https://<relay>/play#CODE`, in a row under the heading (a press copies it), with the video setting at its right.
- **Joining.** The friend opens the link. A window asks for the lobby code (if the link didn't have it), their name
  and their monitor, all kept in the browser for next time; **Connect** closes it once the monitor is chosen and the
  lobby joined. The page's settings button changes the name later, and the game renames their row. The page joins the lobby,
  says `RemoteHello{Name, LeftHanded, Monitor: "square" | "r10"}`, and the game adds a seat marked "remote" to the
  Player List. The host can rename, reorder or remove it; seat order still sets teams.
- **Seats and monitors.** Today there's one `_session` (about 30 uses in `Main.*`). It becomes this PC's monitor
  plus one session per remote seat. Each shot carries the seat it came from, and `ShowShot` counts it only when that
  seat is up. A shot from the wrong monitor gets a toast on both screens ("It's Sam's turn"), as the online plan
  already wanted for local monitor shots (`Main.Monitor.cs:314`, which has no turn check today).
- **The club and hand go to the right monitor.** What `SendPlayerToConnector` and the Square's club selection do for
  the local monitor now happens for the monitor of the player up, through its remote link.

### The page's protocol (over the relay's `send` / `msg`)

| Direction | Message | Notes |
|---|---|---|
| page → game | `hello{name, page, leftHanded, monitor, conn}` | Built. `conn` is the monitor connection it still holds (0 after a reload). `page` is a name the browser made up for itself and keeps in `localStorage`: the same browser is the same player. (The relay's own token, also kept, makes a rejoin the same peer number, but only until the relay restarts) |
| game → page | `connect{conn}` / `disconnect{conn}` | Built. The game numbers each connection to the monitor; the page connects once the player has picked it (a tap, the first time) |
| page → game | `gatt{conn, connected, error, chars}` | Built. The characteristics found and what each can do, or that the monitor dropped |
| game → page | `sub{id, char}` / `read{id, char}` / `write{id, char, chunks, withResponse}` | Built. The session's subscriptions, reads and writes; bytes are base64 |
| page → game | `done{id, ok, error, bytes}` | Built. The answer to each of those |
| page → game | `notify{conn, char, bytes}` | Built. Every notification, in order |
| page → game | `press{command}` | Built. A `Main.Command` by name. Taken only from the player who is up, and only the ones in `RemoteCommands.Allowed` (aim, club, mulligan, flag, camera, landing view, grid, heat map, scorecard): never Tuner, Demo, Restart, Settings or the replay controls |
| game → page | `turn{up, yours, club, hole, strokes, ready}` | Built. Drives the "Your turn" banner and switches the buttons on. No `up`: no round is being played. Sent to every page on any change, and to a page when it arrives |
| game → page | `say{text}` | Built. A line for the player: "It's Sam's turn." when a shot or a button came out of turn |
| game → page | `video{on, ice}` | Built. There is video to watch, and the STUN and TURN servers to use for it. Sent on any change and to a page when it arrives |
| both | `whep{id, sdp}` / `whep{id, sdp or error}` | Built. The page's WebRTC offer (with its addresses already gathered) and the answer, which the game gets from MediaMTX at `127.0.0.1:8889/game/whep`. No separate ICE messages |

Order matters inside the GATT stream, and the relay keeps it (one connection, one send loop). The R10's 20-byte
chunks are batched per relay message to keep the count down.

### Web Bluetooth

- **Square Omni:** `requestDevice({filters: [{services: [86601001-…]}]})`, then the `Cmd` and `Evt` characteristics
  and the three read-only ones in `SquareUuids`. Only one app can hold a Square, so the Square app on that phone
  has to be closed.
- **Garmin R10:** a real one advertises with no name, so it's found by manufacturer data, Garmin's company `0x0087`
  (`filters: [{manufacturerData: [{companyIdentifier: 0x0087}]}]`), with the MultiLink, measurement, battery and
  device-information services as `optionalServices`. Its MultiLink characteristics need a bond: Chrome should raise
  the OS pairing prompt on the first read, with the R10 in pairing mode (solid blue). S1 confirms it on Android,
  macOS and a Chromebook.
- **Keeping it alive:** the page holds a screen wake lock while connected, since Android drops Bluetooth from a
  sleeping tab.

### Video

- **Capture:** ffmpeg's `ddagrab` (Desktop Duplication) on the game's monitor, or `gdigrab` on the window, at
  1280×720 30 fps, H.264 on the GPU with no B-frames, a keyframe every 2 s, about 3 Mbps. 1080p (about 6 Mbps) is a
  setting. Game sound comes through WASAPI loopback, as Opus.
- **Serving:** ffmpeg publishes to MediaMTX over RTSP on `127.0.0.1`. MediaMTX encodes nothing itself: one encode,
  one copy sent to each viewer. So viewers cost upload bandwidth, not GPU.
- **Getting through NATs:** media goes peer to peer using STUN. Where both ends are behind strict NATs it needs a
  TURN server: coturn on the relay's machine, or a hosted one. S2 measures how often that happens on a phone on
  cellular data.
- **The host's own screen** stays what it is; the stream is a copy of it. On Path 2 there's no one looking at the
  screen, so it renders to a virtual display.

### Turns and timing

Golf is forgiving: the shot reaches the game in about 0.1 s, and the friend sees the ball fly a few hundred ms after
you do. The only place it shows is "Ready": the game sends `Turn{Ready}` once the ball is set and the player is up,
and the page turns the banner green. The existing waits for a dropped player (60 s) and a dropped monitor (120 s)
from the online plan apply to remote seats, then the player is skipped for that hole.

## Path 1: your PC hosts

- **Players:** you plus 1-2 remote players to start, up to the game's 4 seats.
- **The limit is your upload.** At 720p, each viewer is about 3 Mbps up, so 2 viewers is about 6 Mbps. Add your
  own Play Online traffic if any. A **Stream quality** setting (720p / 1080p, 30 fps) lets you trade it.
- **Cost:** the relay you already run, plus a TURN server for the friends who need one. The GPU's encoder runs
  beside the 3D work and costs a few fps at most.
- **What you need running:** the game, which starts ffmpeg and MediaMTX itself when Remote players is on and stops
  them after. Nothing to install separately: the game downloads both the first time.
- **Firewall:** Windows asks once to let MediaMTX use the network. No ports to forward.

## Path 2: a rented GPU machine

- **Players:** 4 per round (the game's limit), all remote, all watching one stream. Groups beyond that each need
  their own copy of the game.
- **Rounds per machine:** unknown until C1 benchmarks it. A guess is 1-3 on an NVIDIA T4 at Medium graphics.
  Data-center GPUs have no cap on simultaneous encodes; GeForce cards are capped by the driver (reported as 5).
- **Cost, roughly, for a 4-player round of 3 hours:**

  | Item | Estimate |
  |---|---|
  | AWS g4dn.xlarge (T4), Windows, on demand | about $0.71/h (about $0.53/h before the Windows licence), so about $2.10 |
  | Data out: 4 viewers × 3 Mbps × 3 h, about 16 GB | about $1.50 at about $0.09/GB, less within any free allowance |
  | **Per round** | **about $3.50-4.50** |

  Spot machines cost much less. If one is taken back mid-round, the round is saved after every shot, so it resumes
  on the next machine.
- **Nobody at the keyboard.** Whoever created the lobby is its **captain**: their page also gets the menu buttons
  (course, Game Setup, Start, Next Hole, End), sent as gamepad `ui_*` actions. Everyone else only gets the buttons
  for their own turn.
- **Starting and stopping.** A small service beside the relay: **New round** on `/play` boots the machine from a
  prepared image (a few minutes for Windows), the game starts with `--remote-host`, creates the lobby and reports
  its code. The machine stops when the round ends or after 15 min with nobody connected. That stop is the cost
  guard; a monthly spending cap at the cloud provider is the backstop.
- **Who may start one.** Not the public: an invite word in the relay's settings, so strangers can't run up a bill.
- **Windows or Linux.** The server needs no Bluetooth, so Linux would save the Windows licence. But the Square
  session code is in `GrimesGolf.Bluetooth`, which builds today only for Windows and iOS, and a Linux build of the
  game has never been run. Start on Windows; a Linux image is its own experiment later.

## Milestones

Sizes are relative, as in the online plan.

| # | Scope | Main files | Size |
|---|---|---|---|
| S1 | **Experiment: Bluetooth.** A throwaway page that connects a Square Omni and an R10 from Chrome on Android (and a Mac and a Chromebook if at hand) and logs notifications. Then the same with a C# console on the other end over a local relay, with 300 ms added, running `MonitorSession` and `R10Session` through the tunnel until shots arrive. | throwaway | 2 |
| S2 | **Experiment: video.** ffmpeg capturing the game into MediaMTX on your PC; played on a phone on cellular data. Measure delay, fps cost, and whether TURN was needed. | throwaway | 1 |
| B1 | Remote links and page protocol, no Godot: `RemoteSquareLink`, `RemoteR10Link`, `RemoteHost` against the fakes over an in-memory relay | `Online/Remote/*`, tests | 3 |
| B2 | The page: join, monitor bridge, turn banner, buttons | `Relay/wwwroot/play/*`, `Relay/Program.cs` | 3 |
| B3 | Seats with their own monitors, the turn gate, club and hand to the right monitor | `Main.Monitor.cs`, `Main.Shots.cs`, `Main.Remote.cs`, Game Setup, `Hud*` | 4 |
| B4 | Video: start and stop ffmpeg and MediaMTX, WHEP over the relay, TURN, Stream quality setting | `Godot/Streaming/*`, `tools/streaming/*`, `tools/export.ps1` | 3 |
| B5 | Drops: page reloads, phone sleeps, monitor drops, relay restarts; rejoin by token | `RemoteHost.cs`, `play.js` | 2 |
| B6 | Real test: 18 holes with a friend at their house, their Square or R10 on Chrome | docs, `README.md`, `ROADMAP.md`, user guide | 2 |
| C1 | Benchmark on a rented T4: fps and encode with 1, 2 and 3 copies of the game | `tools/cloud/*` | 1 |
| C2 | Unattended: `--remote-host`, virtual display, captain's menu buttons | `Main.Remote.cs`, `play.js` | 3 |
| C3 | Start/stop service, invite word, idle stop, spending cap | `tools/cloud/*`, relay | 3 |
| C4 | Real test: a 4-player round with nobody at a PC | docs | 1 |

**Order.** S1 and S2 first: if either fails, stop and rethink before B1. B1-B6 don't depend on Play Online's M4-M7,
only on the relay (M2) being deployed. C1 can run any time after S2, to know what Path 2 costs before building it.

## Running the experiments

### S1: Bluetooth

1. **Can the browser talk to the monitor at all?** Start the relay and open the page with no lobby code:

   ```
   dotnet run --project src/GrimesGolf.Relay --no-launch-profile --urls http://localhost:5080
   ```

   On this PC, open `http://localhost:5080/play/` in Chrome, pick the monitor and tap **Connect**. It lists
   the characteristics, reads what it can and logs every notification. On an Android phone the page has to be on
   `localhost` or HTTPS: plug the phone in with USB debugging on and run `adb reverse tcp:5080 tcp:5080`, then open
   the same address on the phone. (Or deploy the relay and use its `https://…/play/`.)
2. **Do the game's sessions run through it?** With the relay still running:

   ```
   dotnet run --project src/GrimesGolf.RemoteProbe -- --lag 300
   ```

   It prints a lobby code and a link. Open the link, tap **Connect**, and hit shots: the console shows the
   session's log, `READY` and each `SHOT`. Try `--lag 0` and `--lag 1000` too. With two pages in the lobby they take
   turns: the page of the player up goes green, a shot from the other is refused, and each button shows as
   `PRESSED`.

What to note for each of the Square and the R10, on Android (and a Mac and a Chromebook if at hand): whether the
chooser offers the monitor, whether the R10's pairing prompt appears and sticks, whether shots arrive at each lag,
and anything in the page's log (**Copy** copies it).

### S2: video

```
tools\streaming\s2-video.ps1 -Public -Clock
```

Start the game first. The script prints an address for your own network and, with `-Public`, an `https` one that
works from a phone on cellular data (the page and the handshake go through a Cloudflare quick tunnel; the video
goes straight from the PC to the phone). Note the delay (photograph the PC's clock and the phone's together), the
game's fps with and without it, and whether the video starts on cellular: if the page loads and the video never
does, that connection needs TURN.

### B3: a round with a remote player

With the relay running (or deployed), start the game from the editor or with

```
godot --path src/GrimesGolf.Godot -- --remote-players --relay=ws://localhost:5080/ws
```

(or switch **Remote players** on in New Round's Player List, which uses the relay address saved by Play Online). The
lobby's code and link are logged, shown under the row, and the link is copied. Open it on the friend's device, tap
**Connect**, and the friend appears in the player list; start a round, or they are added to the one being
played. For video, run `tools\streaming\get-tools.ps1` once (it fetches MediaMTX; ffmpeg has to be on the PATH, or add `-Ffmpeg` to fetch that too); the
game's log and the line under the Remote players row say whether it's streaming. What B3 doesn't do yet: wait for or skip a player whose page has gone (B5), the alignment stick for a remote
Square, and a remote player whose row is renamed (the page then sits in the lobby without playing).

## Traps to handle

- **Off-turn shots.** A friend practising between turns would otherwise play into someone else's turn. The turn
  gate drops them and says why on their page.
- **Two monitors told different clubs.** The Square follows the club the game sends it. Each monitor gets the club
  only when its player is up, and the remote one is re-sent on rejoin.
- **Auto-putting** (`Main.AutoPutt.cs`) switches the monitor into putting; it has to address the monitor of the
  player up.
- **Things that would break the round from a browser:** Tuner, Demo, Restart, Settings and the replay controls.
  The command filter never accepts them from a page.
- **The phone sleeping.** Android kills Bluetooth in a background tab. The page says so and holds a wake lock.
- **A stale R10 bond.** The R10's address can change and leave a dead bond (`garmin-r10-protocol.md`); the page
  needs the same "put it in pairing mode and pair again" advice as the user guide.

## Verification

- **B1:** a scripted round's shots, from `FakeR10Device` and a fake Square, through the tunnel with 0, 300 and
  1000 ms added, give the same shots as a direct link; dropped and reordered relay frames are survived or reported.
- **B2:** the page against a local relay with Chrome's Bluetooth emulation, and against real monitors (Android optional).
- **B3:** a hot-seat round with one local and one remote seat: off-turn shots refused on both sides, clubs sent to
  the right monitor, a scorecard identical to the same shots played locally.
- **B4:** on a phone on cellular data: delay under 0.5 s, no more than a few fps lost on the host.
- **B6 and C4:** a whole round with no one touching the host's keyboard for the remote players.

## Known limits

- iPhone and iPad Safari can't do Web Bluetooth. (iPad owners have the native build.)
- Remote players see the host's camera, not their own.
- Video quality is only as good as the slowest connection allows.
- Path 2 is a paid, always-reachable service that someone has to keep an eye on.

## References

- [Godot: exporting for the web](https://docs.godotengine.org/en/4.7/tutorials/export/exporting_for_web.html)
  (C# web export not supported)
- [MediaMTX](https://github.com/bluenviron/mediamtx) (RTSP in, WebRTC/WHEP out)
- [NVENC application note](https://docs.nvidia.com/video-technologies/video-codec-sdk/13.1/nvenc-application-note/index.html)
  and [consumer GPU session limits](https://www.tomshardware.com/news/nvidia-increases-concurrent-nvenc-sessions-on-consumer-gpus)
- [g4dn.xlarge prices](https://calculator.holori.com/aws/ec2/g4dn.xlarge/us-east-1) (third-party; check the AWS
  calculator)
