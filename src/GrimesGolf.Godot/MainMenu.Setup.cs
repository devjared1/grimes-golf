using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// New Round's Game Setup, under the player list: the game (stroke play, scramble, best ball, match play), which holes
/// and from which tees, the weather (wind, altitude, temperature and rain) and the course (fairway speed, green firmness and speed). Each
/// choice is a row of buttons (one press with a gamepad), with a line saying what the game and holes mean for the
/// players picked. Opens with the last setup used.
/// </summary>
public partial class MainMenu
{
    private Label _typeNote = null!, _holesNote = null!;
    private Label? _puttNote;
    private List<(bool Value, Button Button)> _puttButtons = new();
    /// <summary>The house rule (everyone auto-putts), and whether the connected launch monitor can't read putts (then it's auto-putting whatever the rule).</summary>
    private bool _autoPuttRule, _cantPutt;
    /// <summary>Putting was picked in Game Setup: true = auto-putting.</summary>
    public event Action<bool>? PuttingPicked;
    private Label? _remoteNote;
    private Control? _remoteSection;
    private List<(bool Value, Button Button)> _remoteButtons = new();
    private bool _remoteOn, _remoteAvailable;
    private GrimesGolf.Core.Storage.RemoteVideo _remoteVideo = GrimesGolf.Core.Storage.RemoteVideo.P720;
    private Action? _syncRemoteVideo;
    /// <summary>The video for remote players was picked in Game Setup.</summary>
    public event Action<GrimesGolf.Core.Storage.RemoteVideo>? RemoteVideoPicked;
    private string _remoteText = "";
    /// <summary>Remote players was switched on or off in Game Setup.</summary>
    public event Action<bool>? RemotePicked;
    private GameSetup _setup = GameSetup.Default;
    private IReadOnlyList<Golfer> _golfers = Array.Empty<Golfer>();
    private readonly Dictionary<int, IReadOnlyList<Hole>> _holes = new();
    private readonly Dictionary<int, double> _altitudeFeet = new();
    /// <summary>Each loaded course's holes as played from each set of tees.</summary>
    private readonly Dictionary<int, IReadOnlyDictionary<TeeColor, IReadOnlyList<Hole>>> _teed = new();
    private List<(TeeColor Value, Button Button)> _teeButtons = new();
    private readonly Dictionary<GameType, Button> _typeButtons = new();
    private Button _courseAltitude = null!;
    /// <summary>Puts every row's buttons back to match <see cref="_setup"/>.</summary>
    private readonly List<Action> _syncRows = new();

    /// <summary>Game Setup, filling what the player list leaves of the column. It scrolls if it doesn't fit (large text, four players).</summary>
    private void BuildSetupCard(VBoxContainer column)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, SizeFlagsVertical = SizeFlags.ExpandFill };
        var card = SetupCard("Game Setup", out var v, out _);
        card.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        v.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(card);
        column.AddChild(scroll);

        var types = Row(v, "Game type", Enum.GetValues<GameType>(), GameSetup.Name, () => _setup.Type, t => _setup = _setup with { Type = t },
            t => t switch
            {
                GameType.Scramble => "Everyone in a team hits; the team plays the best shot",
                GameType.BestBall => "Everyone plays their own ball; a team counts its best score on each hole",
                GameType.MatchPlay => "Hole by hole: the lower score wins the hole; most holes won wins",
                _ => "Everyone plays their own ball; the lowest total wins",
            });
        foreach (var (t, b) in types) _typeButtons[t] = b;
        _typeNote = Note(v);
        Row(v, "Holes", Enum.GetValues<HoleSet>(), GameSetup.Name, () => _setup.Holes, h => _setup = _setup with { Holes = h });
        _teeButtons = Row(v, "Tees", Enum.GetValues<TeeColor>(), t => t.ToString(), () => _setup.Tees, t => _setup = _setup with { Tees = t },
            t => t switch
            {
                TeeColor.White => "The middle tees: about 7% shorter than the blue ones",
                TeeColor.Red => "The forward tees: about 20% shorter than the blue ones",
                _ => "The back tees: the course at its full length",
            });
        _holesNote = Note(v);

        v.AddChild(new HSeparator());
        v.AddChild(UiTheme.Caption("Putting"));
        _puttButtons = Row(v, "Putting", new[] { false, true }, auto => auto ? "Auto-putt" : "Putt out", () => _autoPuttRule || _cantPutt,
            auto => { _autoPuttRule = auto; PuttingPicked?.Invoke(auto); },
            auto => auto ? "Nobody putts: once a ball is on the green the game putts it out, as a good club golfer would"
                         : "Everyone putts, with the gimme circle from Settings");
        _puttNote = Note(v);

        // Friends joining from a browser with their own launch monitors (docs/browser-play-plan.md).
        var remote = new VBoxContainer { Visible = _remoteAvailable };
        remote.AddThemeConstantOverride("separation", 6);
        remote.AddChild(new HSeparator());
        remote.AddChild(UiTheme.Caption("Remote players"));
        _remoteButtons = Row(remote, "From a browser", new[] { false, true }, on => on ? "On" : "Off", () => _remoteOn,
            on => { _remoteOn = on; RemotePicked?.Invoke(on); },
            on => on ? "Opens a lobby: friends open the link in Chrome, connect their own launch monitor and take their turns in this round"
                     : "Only the players at this PC",
            RefreshRemote);
        Row(remote, "Video", Enum.GetValues<GrimesGolf.Core.Storage.RemoteVideo>(),
            q => q switch { GrimesGolf.Core.Storage.RemoteVideo.P720 => "720p", GrimesGolf.Core.Storage.RemoteVideo.P1080 => "1080p", _ => "Off" },
            () => _remoteVideo, q => { _remoteVideo = q; RemoteVideoPicked?.Invoke(q); },
            q => q switch
            {
                GrimesGolf.Core.Storage.RemoteVideo.P720 => "Remote players watch this screen: about 3 Mbps of your upload for each of them",
                GrimesGolf.Core.Storage.RemoteVideo.P1080 => "Sharper: about 6 Mbps of your upload for each remote player",
                _ => "No video: remote players see only whose turn it is",
            }, RefreshRemote);
        _syncRemoteVideo = _syncRows[^1];
        _remoteNote = Note(remote);
        _remoteNote.MouseFilter = MouseFilterEnum.Pass;
        v.AddChild(remote);
        _remoteSection = remote;
        RefreshRemote();

        v.AddChild(new HSeparator());
        v.AddChild(UiTheme.Caption("Environment"));
        Row(v, "Wind", Enum.GetValues<WindStrength>(), w => w.ToString(), () => _setup.Wind, w => _setup = _setup with { Wind = w },
            w => w switch
            {
                WindStrength.Light => "2-7 mph", WindStrength.Breezy => "7-13 mph", WindStrength.Windy => "13-21 mph",
                _ => "No wind",
            } + "; it changes a little from hole to hole");
        var altitude = Row(v, "Altitude", Enum.GetValues<AltitudeSetting>(), GameSetup.Name, () => _setup.Altitude, a => _setup = _setup with { Altitude = a },
            _ => "Thinner air higher up: the ball flies further");
        _courseAltitude = altitude[0].Button;
        Row(v, "Weather", Enum.GetValues<Weather>(), w => w.ToString(), () => _setup.Weather, w => _setup = _setup with { Weather = w },
            w => w switch
            {
                Weather.Hot => "95 °F: warm air is thinner, the ball carries further",
                Weather.Cold => "45 °F: cold air is denser, the ball carries less",
                Weather.Wet => "Rain: soft, wet ground; the ball plugs and rolls out less",
                _ => "Mild and dry",
            });

        v.AddChild(new HSeparator());
        v.AddChild(UiTheme.Caption("Course"));
        Row(v, "Fairways", Enum.GetValues<FairwaySpeed>(), f => f.ToString(), () => _setup.Fairways, f => _setup = _setup with { Fairways = f },
            f => f switch { FairwaySpeed.Slow => "Lush: the ball stops quickly", FairwaySpeed.Fast => "Firm and dry: lots of run-out", _ => "Normal run-out" });
        Row(v, "Green firmness", Enum.GetValues<GreenFirmness>(), g => g.ToString(), () => _setup.Greens, g => _setup = _setup with { Greens = g },
            g => g switch { GreenFirmness.Soft => "Approach shots stop and spin back", GreenFirmness.Firm => "Approach shots bounce and release", _ => "Normal" });
        Row(v, "Green speed", GameSetup.Stimps, s => $"{s:0}", () => _setup.Stimp, s => _setup = _setup with { Stimp = s },
            s => $"Stimp {s:0}: {(s <= 8 ? "slow" : s <= 10 ? "medium" : s <= 11 ? "quick" : "tournament fast")}");
    }

    private static Label Note(VBoxContainer into)
    {
        var l = UiTheme.Text("", 14, UiTheme.Muted);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(400, 0);
        into.AddChild(l);
        return l;
    }

    /// <summary>A caption and a row of buttons, one per value, exactly one of them down. <paramref name="changed"/> runs after a pick (New Round's notes by default).</summary>
    private List<(T Value, Button Button)> Row<T>(VBoxContainer into, string caption, IEnumerable<T> values, Func<T, string> name,
        Func<T> current, Action<T> pick, Func<T, string>? tip = null, Action? changed = null) where T : notnull
    {
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", 6);
        var c = UiTheme.Text(caption, 16, UiTheme.Ink);
        c.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        c.CustomMinimumSize = new Vector2(124, 38);
        c.VerticalAlignment = VerticalAlignment.Center;
        h.AddChild(c);
        // The buttons wrap when large text leaves too little width for them.
        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        h.AddChild(flow);
        var group = new ButtonGroup();
        var buttons = new List<(T, Button)>();
        foreach (var value in values)
        {
            var b = new Button { Text = name(value), ToggleMode = true, ButtonGroup = group, ThemeTypeVariation = "TabButton",
                                 CustomMinimumSize = new Vector2(66, 34), TooltipText = tip?.Invoke(value) ?? "" };
            b.AddThemeFontSizeOverride("font_size", 16);
            var v = value;
            b.Toggled += on => { if (on && !EqualityComparer<T>.Default.Equals(current(), v)) { pick(v); (changed ?? RefreshSetupNotes)(); } };
            flow.AddChild(b);
            buttons.Add((value, b));
        }
        into.AddChild(h);
        _syncRows.Add(() =>
        {
            foreach (var (value, b) in buttons) b.SetPressedNoSignal(EqualityComparer<T>.Default.Equals(current(), value));
        });
        return buttons;
    }

    /// <summary>Esc / B: from a game's setup back to the games, from any other page back to the menu.</summary>
    public void Back()
    {
        if (_setupPage.Visible && _pinLeft.Visible) ShowGames();
        else ShowHome();
    }

    /// <summary>
    /// The putting house rule, and whether the connected launch monitor can't read putts (a Garmin R10): then Game
    /// Setup's Putting row is locked to auto-putt. Fine to call every frame.
    /// </summary>
    public void SetPutting(bool autoPuttRule, bool monitorCantPutt)
    {
        if (autoPuttRule == _autoPuttRule && monitorCantPutt == _cantPutt) return;
        (_autoPuttRule, _cantPutt) = (autoPuttRule, monitorCantPutt);
        RefreshPutting();
    }

    /// <summary>Whether Game Setup offers remote players at all.</summary>
    public void SetRemoteAvailable(bool available)
    {
        _remoteAvailable = available;
        if (_remoteSection != null) _remoteSection.Visible = available;
    }

    /// <summary>Remote players as they stand: on or off, and the line under the row (the lobby's code and link, who has joined).</summary>
    public void SetRemote(bool on, string note, GrimesGolf.Core.Storage.RemoteVideo video)
    {
        (_remoteOn, _remoteText, _remoteVideo) = (on, note, video);
        RefreshRemote();
    }

    private void RefreshRemote()
    {
        if (_remoteNote == null) return;
        foreach (var (value, b) in _remoteButtons) b.SetPressedNoSignal(value == _remoteOn);
        _syncRemoteVideo?.Invoke();
        _remoteNote.Text = _remoteText.Length > 0 ? _remoteText
            : "Off. On opens a lobby for friends to join from a web browser, each hitting into their own launch monitor.";
    }

    private void RefreshPutting()
    {
        if (_puttNote == null) return;
        bool auto = _autoPuttRule || _cantPutt;
        foreach (var (value, b) in _puttButtons)
        {
            b.SetPressedNoSignal(value == auto);
            b.Disabled = _cantPutt && value != auto;   // locked: the choice stays lit, the other can't be picked
        }
        _puttNote.Text = _cantPutt ? "Locked to auto-putt: the connected launch monitor (Garmin R10) can't read putts. The game putts out once your ball is on the green."
                       : auto ? "Nobody putts: the game putts out once a ball is on the green. No gimme circle."
                       : "Putts are played, with the gimme circle from Settings.";
    }

    /// <summary>What the chosen game and holes mean here: the teams, or why the game can't be played; how long the round is.</summary>
    private void RefreshSetupNotes()
    {
        RefreshPutting();
        int n = Math.Max(1, _golfers.Count);
        foreach (var (type, b) in _typeButtons)
        {
            string? problem = GameSetup.Problem(type, n);
            b.Disabled = problem != null && type != _setup.Type;
            b.TooltipText = problem == null ? b.TooltipText.Split("\n(")[0] : $"{b.TooltipText.Split("\n(")[0]}\n({GameSetup.Name(type)} {problem})";
        }
        var playing = _setup.TypeFor(n);
        var sides = Match.SidesFor(playing, n);
        string Side(IReadOnlyList<int> s) => string.Join(" & ", s.Select(p => p < _golfers.Count ? _golfers[p].Name : $"Player {p + 1}"));
        string teams = sides.Count == 1 ? Side(sides[0]) : string.Join(" vs ", sides.Select(Side));
        _typeNote.Text = GameSetup.Problem(_setup.Type, n) is { } why
            ? $"{GameSetup.Name(_setup.Type)} {why}: with {n} player{(n == 1 ? "" : "s")} it's played as stroke play."
            : playing switch
            {
                GameType.Scramble => $"{teams}. Everyone in a team hits from the same spot, then the team plays the best shot.",
                GameType.BestBall => $"{teams}. Everyone plays their own ball; each hole counts the team's best score.",
                GameType.MatchPlay => $"{teams}. {(sides[0].Count > 1 ? "Each team's best score on a hole" : "The lower score on a hole")} wins it; most holes won wins the match.",
                _ => n == 1 ? $"{teams}: every stroke counts." : $"{teams}: every stroke counts, the lowest total wins.",
            };

        if (_holes.TryGetValue(_selected, out var all))
        {
            var teed = _teed.GetValueOrDefault(_selected);
            var holes = _setup.Pick(teed?.GetValueOrDefault(_setup.Tees) ?? all);
            // Each tee button says how long these holes are from there.
            foreach (var (color, button) in _teeButtons)
                button.Text = teed?.GetValueOrDefault(color) is { } from ? $"{color}  {_setup.Pick(from).Sum(h => h.LengthYards):#,0} yd" : color.ToString();
            string which = holes.Count == all.Count ? "" : holes.Count <= 6 ? $" ({string.Join(", ", holes.Select(h => h.Number))})" : $" ({holes[0].Number}-{holes[^1].Number})";
            _holesNote.Text = $"{holes.Count} hole{(holes.Count == 1 ? "" : "s")}{which}  ·  Par {holes.Sum(h => h.Par)}  ·  {holes.Sum(h => h.LengthYards):#,0} yd";
        }
        else
        {
            _holesNote.Text = "Loading the course…";
            foreach (var (color, button) in _teeButtons) button.Text = color.ToString();
        }
        _courseAltitude.Text = _altitudeFeet.TryGetValue(_selected, out var ft) ? $"Course ({ft:#,0} ft)" : "Course";
    }

    /// <summary>A course's holes and height above sea level (ft), once it's loaded, for Game Setup.</summary>
    public void SetCourseHoles(int index, IReadOnlyList<Hole> holes, double altitudeFeet, IReadOnlyDictionary<TeeColor, IReadOnlyList<Hole>>? teed = null)
    {
        _holes[index] = holes;
        if (teed != null) _teed[index] = teed; else _teed.Remove(index);
        _altitudeFeet[index] = altitudeFeet;
        if (index == _selected && OnSubPage) RefreshSetupNotes();
        if (index == _pinCourse && _pinLeft.Visible) RefreshPinHoles();
    }
}
