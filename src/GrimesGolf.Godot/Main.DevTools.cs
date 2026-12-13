using System.Collections.Concurrent;
using Godot;
using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Square;
using GrimesGolf.Core.Storage;
using GrimesGolf.Physics;

namespace GrimesGolf.Game;

/// <summary>Development switches: demo shots, scripted swings, screenshots and one-off tuning changes.</summary>
public partial class Main
{
    // ---- development tools -------------------------------------------------------------------

    private string? _screenshotPath;
    private int _demoShotsLeft;
    private double _devClock, _screenshotAt = 4, _nextDemoAt = 1.5;
    private bool _sceneryOnly;

    private void SetupDevTools(string[] args)
    {
        string? Arg(string name) => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..];
        // On-screen shots (HIT SHOT, the power slider, D for a demo shot) are for development and testing only: a debug build, and
        // --screen-shots, or a switch that hits shots by itself (--demo-shots, --hit-at, --tune) or stands in for a monitor (--fake-monitor, --auto-play).
        _screenShots = OS.IsDebugBuild() && args.Any(a => a is "--screen-shots" or "--fake-monitor" or "--auto-play"
            || a.StartsWith("--demo-shots") || a.StartsWith("--hit-at") || a.StartsWith("--tune=") || a.StartsWith("--fake-monitor="));
        _hud.SetScreenControls(_screenShots);
        _screenshotPath = Arg("--screenshot");
        if (double.TryParse(Arg("--screenshot-delay"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) _screenshotAt = d;
        // --shot=mph,launch,direction,spin,axis: the shot --demo-shots and D hit on the course, in place of one sized for it.
        if (Arg("--shot") is { } shot && shot.Split(',') is { Length: 5 } s)
            _devShot = new RangeShot(Number(s[0]), Number(s[1]), Number(s[2]), Number(s[3]), Number(s[4]), null, null, IsDemo: true);
        // --snap-after-shot=2.5: the screenshot this long into the shot (as it lands, say), not once it's over.
        if (Arg("--snap-after-shot") is { } snap) _snapAfterShot = Number(snap);
        if (int.TryParse(Arg("--demo-shots"), out var n)) _demoShotsLeft = n;
        if (args.Contains("--monitor-drawer")) _hud.ToggleDrawer();
        // --monitor-ui: the layout and status used with a monitor connected (to check how it looks without one).
        if (args.Contains("--monitor-ui"))
        {
            _hud.SetMonitorLive(true);
            _hud.SetBattery(85, "");
            _hud.SetReady("Ready — hit!", new Color(0.18f, 0.54f, 0.32f));
        }
        // --ball=-1.6,-1.2,-1.3,ready: the ball position panel with this ball (inches), and --stick=1.5: the alignment panel with this reading.
        if (Arg("--ball") is { } ball && ball.Split(',') is { Length: >= 3 } b)
            _hud.SetBall(new Core.Square.BallPosition(Number(b[0]), Number(b[1]), Number(b[2])), ready: b.Length > 3);
        if (Arg("--stick") is { } stick)
        {
            _hud.Alignment.Open();
            _hud.Alignment.ShowReading(new Core.Square.StickEvent(Core.Square.StickStatus.Stable, Number(stick), 0, 0, 0));
        }
        if (Arg("--aligned") is { } aligned) { _alignedAngle = Number(aligned); _alignedAt = DateTime.Now; ShowAlignment(); }
        // --fake-drop-at=20: the fake R10's link drops at this time (seconds after start), to check reconnecting.
        if (double.TryParse(Arg("--fake-drop-at"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var drop))
            GetTree().CreateTimer(drop).Timeout += () => { Log("--fake-drop-at: the fake R10's link drops"); _fakeR10?.Drop(); };
        if (args.Contains("--tuner")) _tuner.Toggle();
        if (args.Contains("--green-read")) SetGreenOverlay(true, true);
        if (args.Contains("--settings")) _openSettingsAtStart = true;
        if (args.Contains("--menu")) _openMenuAtStart = true;
        // --history (or --history=practice): open History over the main menu (to check how it looks).
        if (args.Contains("--history") || Arg("--history") is not null)
            GetTree().CreateTimer(0.5).Timeout += () => { OpenHistory(); if (Arg("--history") == "practice") _hud.History.ShowPractice(); };
        // --get-courses (or --get-courses=alabama): open Get More Courses over the main menu, with this typed in its search box.
        if (args.Contains("--get-courses") || Arg("--get-courses") is not null)
            GetTree().CreateTimer(0.5).Timeout += () => { OpenCourseStore(); _hud.Store.Search(Arg("--get-courses") ?? ""); };
        _showScorecardForScreenshot = args.Contains("--scorecard");
        // --ball-closeup: hold the camera right beside the ball (to check how it looks).
        _ballCloseUp = args.Contains("--ball-closeup");
        // --no-hud: the 3D view alone, and --no-flyover: straight to the tee (for graphics screenshots).
        if (args.Contains("--no-hud")) _ui.Visible = false;
        if (args.Contains("--no-flyover")) _settings = _settings with { HoleFlyover = false };
        // --scenery-only: no ball, shot line or tee markers in the screenshot (the main menu's pictures of the courses).
        _sceneryOnly = args.Contains("--scenery-only");
        // --view=X,Z,up,heading,pitch: hold the camera at this course point (wu), this far above the ground, looking
        // along this course heading (degrees, 0 = +X) and pitched this much (degrees, negative = down).
        if (Arg("--view") is { } view && view.Split(',') is { Length: 5 } vp) _devView = vp.Select(Number).ToArray();
        // --landing-view: press Zoom just before the screenshot (to check how the landing ring looks).
        _landingViewForScreenshot = args.Contains("--landing-view");
        // --reconnecting: show the banner a dropped monitor gets (to check how it looks without a monitor).
        if (args.Contains("--reconnecting")) _hud.SetBanner("Launch monitor disconnected — reconnecting…");
        // --loading-screen and --celebrate=Birdie: show the loading screen, or a hole's score announcement (to check how they look).
        if (args.Contains("--loading-screen"))
            _hud.Loading.Open(CourseLibrary.All[0].Name, Brand.CourseLogo(CourseLibrary.All[0].Name.Split(" (")[0]), "Building the course…");
        if (Arg("--celebrate") is { } score)
            GetTree().CreateTimer(Math.Max(0.1, _screenshotAt - 1.3)).Timeout += () =>
                _hud.CelebrateScore(score.ToUpperInvariant() + "!", "Ann  ·  3 strokes on hole 7", UiTheme.Accent, sparks: true);
        // --crowd=roar (applause, groan, boo): every crowd on the course reacts just before the screenshot (L2: to see it).
        if (Enum.TryParse<CrowdReaction>(Arg("--crowd"), true, out var reaction))
            GetTree().CreateTimer(Math.Max(0.1, _screenshotAt - 1.5)).Timeout += () => _course?.Crowds?.ReactAll(new CrowdCall(reaction, 1));
        // --players=Ann,Bob,Cat:L  and  --text-size=Large: for this run only (not saved).
        if (Arg("--players") is { } players)
            _settings = _settings with
            {
                Players = players.Split(',').Select(p => p.EndsWith(":L") ? new Golfer(p[..^2], true) : new Golfer(p)).ToList(),
            };
        if (Enum.TryParse<TextSize>(Arg("--text-size"), true, out var size))
        {
            _settings = _settings with { TextSize = size };
            ApplyDisplaySettings();
        }
        // --graphics=Ultra: this run only (not saved), to compare the presets.
        if (Enum.TryParse<GraphicsQuality>(Arg("--graphics"), true, out var quality))
        {
            _settings = _settings with { Graphics = quality };
            ApplyGraphics();
        }
        // --game=Scramble, --holes=Back9, --tees=White, --wind=Breezy, --weather=Wet: the game setup for this run only (not saved).
        if (Enum.TryParse<GameType>(Arg("--game"), true, out var game)) _game = _game with { Type = game };
        if (Enum.TryParse<HoleSet>(Arg("--holes"), true, out var holes)) _game = _game with { Holes = holes };
        if (Enum.TryParse<WindStrength>(Arg("--wind"), true, out var wind)) _game = _game with { Wind = wind };
        if (Enum.TryParse<Weather>(Arg("--weather"), true, out var weather)) _game = _game with { Weather = weather };
        if (Enum.TryParse<TeeColor>(Arg("--tees"), true, out var tees)) _game = _game with { Tees = tees };
        _settings = _settings with { Game = _game };
        // --hit-at=2,8.5: press HIT SHOT at these times (seconds after start).
        if (Arg("--hit-at") is { } at)
            _hitPresses = new Queue<double>(at.Split(',').Select(t => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture)));
        if (Arg("--tuner-tab") is { } tab) _tuner.ShowTab(tab);
        // --replay=folder (or --replay=latest): load a shot recorder capture on the range (HIT SHOT / --hit-at flies its shots).
        if (Arg("--replay") is { } replay)
            GetTree().CreateTimer(0.2).Timeout += () =>
            {
                string? folder = replay == "latest" ? CaptureFolders().FirstOrDefault() : ProjectSettings.GlobalizePath(replay);
                if (folder != null) LoadCapture(folder); else Log("--replay: no captures found.");
            };
        // --landmark-editor: place the course's landmarks (debug builds only: see LandmarkEditor). No fly-over, so it opens at once.
        _landmarkEditorWanted = OS.IsDebugBuild() && args.Contains("--landmark-editor");
        if (_landmarkEditorWanted) _settings = _settings with { HoleFlyover = false };
        // --tune=key=value: after the demo shots, change one tuning value and replay the last shot.
        if (Arg("--tune") is { } tune && tune.Split('=') is [var key, var value] && PhysicsTuning.Parameters.Any(p => p.Key == key) &&
            double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
            _devTune = (key, v);
    }

    /// <summary>
    /// --ball-by-tree: the ball just past the tree nearest this hole's line (90–285 yd out), on the side toward the
    /// pin, so the tree stands between the ball and the camera behind it (to check that it thins out).
    /// </summary>
    private void PutBallByTree()
    {
        if (_match?.Current is not { } round || _courseDef?.StandingTrees is not { } trees) return;
        var hole = round.Hole;
        var line = hole.Pin - hole.Tee;
        double Off(P2 p) => Math.Abs((p - hole.Tee).X * line.Z - (p - hole.Tee).Z * line.X) / line.Length;
        var tree = trees.Where(t => t.At.DistanceTo(hole.Tee) * Units.WorldToYards is > 90 and < 285).OrderBy(t => Off(t.At)).FirstOrDefault();
        if (tree == null) { Log("--ball-by-tree: no tree near this hole."); return; }
        var toPin = hole.Pin - tree.At;
        var ball = tree.At + toPin * ((tree.Crown / 2 + 2) / toPin.Length);
        var s = round.Save();
        round.Restore(s with { Ball = ball, Strokes = Math.Max(s.Strokes, 1) });
        _player.PlaceBall(RestingBall(round));
        PrepareNextShot(snapCamera: true);
        Log($"--ball-by-tree: ball at {ball.X:0.0},{ball.Z:0.0}, past a {tree.Height * Units.WorldToFeet:0} ft tree.");
    }

    /// <summary>--ball-on-green: the ball 6 yd short of the pin, on the green (to check the flag, the grid and the putting view).</summary>
    private void PutBallOnGreen()
    {
        if (_match?.Current is not { } round) return;
        var hole = round.Hole;
        var line = hole.Pin - hole.Tee;
        var ball = hole.Pin - line * (6 * Units.YardsToWorld / line.Length);
        var s = round.Save();
        round.Restore(s with { Ball = ball, Lie = Lie.Green, Strokes = Math.Max(s.Strokes, 1) });
        _player.PlaceBall(RestingBall(round));
        PrepareNextShot(snapCamera: true);
    }

    private static double Number(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    private bool _landmarkEditorWanted;
    private LandmarkEditor? _landmarkEditor;

    /// <summary>
    /// A development run reads each course's landmarks from the checkout's <c>tools/landmarks/&lt;id&gt;.json</c> where
    /// there is one, in place of the copy in its <c>course.json</c>, so the landmark editor's work (or a hand edit)
    /// shows without making the course again. Not in an exported app, which always reads what the course carries.
    /// </summary>
    private static void ReadLandmarksFromCheckout()
    {
        if (OS.HasFeature("template") || !OS.IsDebugBuild()) return;
        string folder = Path.GetFullPath(ProjectSettings.GlobalizePath("res://../../tools/landmarks"));
        if (!Directory.Exists(folder)) return;
        CoursePack.LandmarksSource = id =>
        {
            string file = Path.Combine(folder, id + ".json");
            try { return File.Exists(file) ? File.ReadAllText(file) : null; }
            catch (IOException) { return null; }
        };
    }

    /// <summary>--landmark-editor: once a mapped course is up, the editor over it.</summary>
    private void OpenLandmarkEditor()
    {
        if (!_landmarkEditorWanted || _landmarkEditor != null || !_courseMode || _loading || _course == null || _courseDef is not { SharedLayout: true } course) return;
        if (course.Frame is not { } frame) { Log("--landmark-editor: this course has no latitude and longitude to place landmarks by."); _landmarkEditorWanted = false; return; }
        var pack = CourseLibrary.All[_courseIndex].Pack;
        _landmarkEditor = new LandmarkEditor(pack, course, frame, _camera, _camera.Held ?? _camera.GlobalTransform, ApplyLandmarks,
            shown => _ui.Visible = !shown && !OS.GetCmdlineUserArgs().Contains("--no-hud"));
        AddChild(_landmarkEditor);
    }

    /// <summary>The course built again with these landmarks (its trees in play too), from the hole being played.</summary>
    private void ApplyLandmarks(CourseLandmarks marks)
    {
        if (_courseDef == null || _match == null) return;
        _courseDef = _courseDef with { Landmarks = marks };
        _match.Trees = _courseDef.Obstacles;
        StartHole(_match.HoleIndex, fresh: false);
    }

    private (string Key, double Value)? _devTune;
    private double[]? _devView;
    private RangeShot? _devShot;
    private double? _snapAfterShot;
    private double _shotClock;

    /// <summary>
    /// --ball-at=x,z[,aimX,aimZ]: the ball at this course point (its lie whatever the ground is there), aimed at the
    /// second point if given; with --shot, to hit a chosen shot from a chosen spot (into the sea, at a grandstand).
    /// </summary>
    private void PutBallAt(string spec)
    {
        if (_match?.Current is not { } round || spec.Split(',') is not { Length: 2 or 4 } v) return;
        var ball = new P2(Number(v[0]), Number(v[1]));
        var s = round.Save();
        round.Restore(s with { Ball = ball, Lie = round.Hole.LieAt(ball), Strokes = Math.Max(s.Strokes, 1) });
        _player.PlaceBall(RestingBall(round));
        PrepareNextShot(snapCamera: true);
        if (v.Length == 4) { _aimHeading = HoleRound.Heading(ball, new P2(Number(v[2]), Number(v[3]))); UpdateAim(snapCamera: true); }
        Log($"--ball-at: ball at {ball.X:0.0},{ball.Z:0.0} ({HoleRound.LieName(round.Lie)}), aiming {_aimHeading * 180 / Math.PI:0} deg.");
    }
    /// <summary>--scorecard: open the scorecard just before the screenshot.</summary>
    private bool _showScorecardForScreenshot, _openMenuAtStart, _ballCloseUp, _landingViewForScreenshot;
    private Queue<double>? _hitPresses;

    /// <summary>Hits the requested demo shots one after another, then takes the screenshot and quits.</summary>
    private void RunDevTools(double delta)
    {
        if (_ballCloseUp) _camera.CloseUp(_player.BallPosition);
        if (_devView is { } dv && _camera.Held == null && _courseMode && _courseDef != null)
        {
            var at = new P2(dv[0], dv[1]);
            float ground = (float)(_courseDef.Terrain?.HeightAt(at) ?? 0);
            var basis = new Basis(Vector3.Up, (float)(-dv[3] * Math.PI / 180)) * new Basis(Vector3.Right, (float)(dv[4] * Math.PI / 180));
            _camera.Held = new Transform3D(basis, Scenery.ToGodot(at, ground + (float)dv[2]));
        }
        OpenLandmarkEditor();
        if (_screenshotPath == null && _demoShotsLeft == 0 && _hitPresses == null) return;
        _devClock += delta;
        if (_snapAfterShot is { } snap && _screenshotPath != null && _player.IsPlaying && (_shotClock += delta) >= snap)
        {
            GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"Saved screenshot to {_screenshotPath}");
            _screenshotPath = null;
            GetTree().Quit();
            return;
        }
        if (_hitPresses is { Count: > 0 } presses && _devClock >= presses.Peek())
        {
            presses.Dequeue();
            HitPress();
        }
        bool busy = _player.IsPlaying || _outcome != null || _camera.Flying;
        if (_demoShotsLeft > 0 && !busy && _devClock >= _nextDemoAt && _player.IdleSeconds > 0.5)
        {
            _demoShotsLeft--;
            Demo();
            _nextDemoAt = _devClock + 0.5;
            return;
        }
        if (_devTune is { } t && _demoShotsLeft == 0 && !busy && _player.IdleSeconds > 0.5)
        {
            _devTune = null;
            ActivePhysics.Apply(ActivePhysics.Tuning.With(t.Key, t.Value));
            Replay();
            return;
        }
        // (A hole flyover doesn't hold up the screenshot, so one can be taken part-way through it.)
        if (_screenshotPath != null && _demoShotsLeft == 0 && !_player.IsPlaying && _outcome == null && _devClock >= _screenshotAt && _player.IdleSeconds > 1.2)
        {
            if (_landingViewForScreenshot) { _landingViewForScreenshot = false; ToggleLandingView(); _screenshotAt = _devClock + 3; return; }
            if (_showScorecardForScreenshot) { _showScorecardForScreenshot = false; _hud.ShowScorecard(true); _screenshotAt = _devClock + 0.3; return; }
            if (_sceneryOnly) { _sceneryOnly = false; _player.Visible = false; _course?.HideTeeMarkers(); _screenshotAt = _devClock + 0.3; return; }
            string path = _screenshotPath;
            _screenshotPath = null;
            GetViewport().GetTexture().GetImage().SavePng(path);
            GD.Print($"Saved screenshot to {path}");
            if (_tuner.Visible)
            {
                string tunerPath = Path.ChangeExtension(path, null) + "-tuner.png";
                _tuner.GetTexture().GetImage().SavePng(tunerPath);
                GD.Print($"Saved tuner screenshot to {tunerPath}");
            }
            GetTree().Quit();
        }
    }
}
