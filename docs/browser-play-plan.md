# Browser play: plan

## Status (2026-12-10)

| # | State |
|---|---|
| S1-S2 | Not started: the two experiments that decide whether this goes ahead. |
| B1-B6 | Not started. Path 1 (your PC hosts). |
| C1-C4 | Not started. Path 2 (a rented GPU machine). |

Nothing here has been built or run. The costs come from third-party price pages, the session limits from NVIDIA's
notes and the press; they're starting points to check, not quotes.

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
| `src/GrimesGolf.Online/Remote/` (new, no Godot) | `RemoteMessages.cs` (the page's protocol), `RemoteHost.cs` (seats, turn gate, command filter, video signalling), `RemoteSquareLink.cs`, `RemoteR10Link.cs` |
| `src/GrimesGolf.Relay/wwwroot/play/` (new) | `index.html`, `play.js` (lobby, Web Bluetooth bridge, buttons, WHEP video), `play.css` |
| `src/GrimesGolf.Relay/Program.cs` | Static files for `/play`; the lobby limits for remote seats |
| `src/GrimesGolf.Godot/` | `Main.Remote.cs` (new); per-seat monitor sessions in `Main.Monitor.cs`; a "Remote players" row in Game Setup; the turn gate in `Main.Shots.cs` |
| `src/GrimesGolf.Godot/Streaming/` (new) | Starts and watches ffmpeg and MediaMTX; passes WHEP offers to `127.0.0.1` |
| `tools/streaming/` (new) | Pinned ffmpeg and MediaMTX downloads, `mediamtx.yml` |
| `tools/cloud/` (new, Path 2) | Machine image script, start/stop service |
| `tests/GrimesGolf.Online.Tests` | The remote links against `FakeR10Device` and a fake Square over an in-memory relay, with added delay |

## Key design

### Lobby and seats

- **Turning it on.** Game Setup gets a row: **Remote players: Off / On**. On creates a relay lobby (the same
  `create` envelope Play Online uses, `RelayOptions.Protocol` 1) and shows its 5-character code and a link,
  `https://<relay>/play#CODE`.
- **Joining.** The friend opens the link, types their name and taps **Connect monitor**. The page joins the lobby,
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
| page → game | `RemoteHello{Name, LeftHanded, Monitor, Token}` | Token kept in `localStorage` for rejoining |
| page → game | `Gatt{Op: write, Char, Bytes}` / `GattState{Connected, Error}` | Writes as the game's session asks; base64 |
| game → page | `GattWrite{Char, Bytes, WithResponse}` / `GattRead{Char}` | The session's writes and reads, relayed to the monitor |
| page → game | `Notify{Char, Bytes}` / `ReadResult{Char, Bytes}` | Every notification, in order |
| page → game | `Press{Command}` | Accepted only when it's this seat's turn, and never Tuner, Demo, Restart or Settings |
| game → page | `Turn{UpName, Yours, Club, Hole, Strokes, Ready}` | Drives the "Your turn" banner and the buttons |
| both | `Whep{Offer}` / `Whep{Answer}` / `Ice{...}` | Video signalling, passed to MediaMTX at `127.0.0.1:8889/game/whep` |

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
  them after. Nothing to install separately: `tools/export.ps1` puts both in the export.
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
- **B2:** the page against a local relay with Chrome's Bluetooth emulation, and against real monitors on Android.
- **B3:** a hot-seat round with one local and one remote seat: off-turn shots refused on both sides, clubs sent to
  the right monitor, a scorecard identical to the same shots played locally.
- **B4:** on a phone on cellular data: delay under 0.5 s, no more than a few fps lost on the host.
- **B6 and C4:** a whole round with no one touching the host's keyboard for the remote players.

## Known limits

- iPhone and iPad Safari can't do Web Bluetooth. (iPad owners have the native build.)
- Remote players see the host's camera, not their own.
- Video quality is only as good as the slowest connection allows.
- Path 2 is a paid, always-reachable service that someone has to keep an eye on.
- The R10 has never sent a real shot to this app yet, so R10 remote play waits on that as well.

## References

- [Godot: exporting for the web](https://docs.godotengine.org/en/4.7/tutorials/export/exporting_for_web.html)
  (C# web export not supported)
- [MediaMTX](https://github.com/bluenviron/mediamtx) (RTSP in, WebRTC/WHEP out)
- [NVENC application note](https://docs.nvidia.com/video-technologies/video-codec-sdk/13.1/nvenc-application-note/index.html)
  and [consumer GPU session limits](https://www.tomshardware.com/news/nvidia-increases-concurrent-nvenc-sessions-on-consumer-gpus)
- [g4dn.xlarge prices](https://calculator.holori.com/aws/ec2/g4dn.xlarge/us-east-1) (third-party; check the AWS
  calculator)
