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
    // Remote players (friends joining from a browser with their own launch monitors: docs/browser-play-plan.md), in the Player List card.
    private CheckButton? _remoteSwitch;
    private Control? _remoteBlock;
    private Button? _remoteLink;
    private Label? _remoteNote;
    private readonly List<(GrimesGolf.Core.Storage.RemoteVideo Value, Button Button)> _remoteVideoButtons = new();
    private bool _remoteOn, _remoteAvailable, _remoteCopied;
    private GrimesGolf.Core.Storage.RemoteVideo _remoteVideo = GrimesGolf.Core.Storage.RemoteVideo.P720;
    private string _remoteAddress = "", _remoteText = "";
    /// <summary>The video for remote players was picked in the Player List card.</summary>
    public event Action<GrimesGolf.Core.Storage.RemoteVideo>? RemoteVideoPicked;
    /// <summary>Remote players was switched on or off in the Player List card.</summary>
    public event Action<bool>? RemotePicked;
    private GameSetup _setup = GameSetup.Default;
    private IReadOnlyList<Golfer> _golfers = Array.Empty<Golfer>();
    private readonly Dictionary<int, IReadOnlyList<Hole>> _holes = new();
    private readonly Dictionary<int, double> _altitudeFeet = new();
    /// <summary>Each loaded course's holes as played from each set of tees.</summary>
    private readonly Dictionary<int, IReadOnlyDictionary<TeeColor, IReadOnlyList<Hole>>> _teed = new();
    /// <summary>Each loaded course's scorecard as the game shows it, where it has one that fits (<see cref="ShownCard"/>).</summary>
    private readonly Dictionary<int, ShownCard> _courseCards = new();
    private List<(TeeColor Value, Button Button)> _teeButtons = new();
    /// <summary>The tee buttons' tooltips as built (a course's card adds to them).</summary>
    private readonly Dictionary<TeeColor, string> _teeTips = new();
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
        foreach (var (t, b) in _teeButtons) _teeTips[t] = b.TooltipText;
        _holesNote = Note(v);

        v.AddChild(new HSeparator());
        v.AddChild(UiTheme.Caption("Putting"));
        _puttButtons = Row(v, "Putting", new[] { false, true }, auto => auto ? "Auto-putt" : "Putt out", () => _autoPuttRule || _cantPutt,
            auto => { _autoPuttRule = auto; PuttingPicked?.Invoke(auto); },
            auto => auto ? "Nobody putts: once a ball is on the green the game putts it out, as a good club golfer would"
                         : "Everyone putts, with the gimme circle from Settings");
        _puttNote = Note(v);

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

    /// <summary>
    /// Remote players in the Player List card: a switch in its heading, left of Add; and, while it's on, a row between
    /// the heading and the players with the address friends open on the left (a press copies it) and the video they
    /// get on the right, over a line saying how it's going. Called before the player list is added, so its Add button
    /// lands after the switch and its rows after this one.
    /// </summary>
    private void BuildRemote(HBoxContainer head, VBoxContainer body)
    {
        _remoteSwitch = new CheckButton { Text = "Remote players", Visible = _remoteAvailable, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TooltipText = "Opens a lobby: friends open the link in Chrome, connect their own launch monitor and take their turns in this round" };
        _remoteSwitch.AddThemeFontSizeOverride("font_size", 16);
        _remoteSwitch.SetPressedNoSignal(_remoteOn);
        _remoteSwitch.Toggled += on =>
        {
            if (on == _remoteOn) return;
            _remoteOn = on;
            RemotePicked?.Invoke(on);
            RefreshRemote();
        };
        head.AddChild(_remoteSwitch);

        var block = new VBoxContainer();
        block.AddThemeConstantOverride("separation", 4);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        _remoteLink = new Button { ThemeTypeVariation = "FlatButton", Alignment = HorizontalAlignment.Left, ClipText = true,
                                   TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _remoteLink.AddThemeFontSizeOverride("font_size", 16);
        _remoteLink.AddThemeColorOverride("font_color", UiTheme.Ink);
        _remoteLink.Pressed += () =>
        {
            if (_remoteAddress.Length == 0) return;
            DisplayServer.ClipboardSet(_remoteAddress);
            _remoteCopied = true;
            RefreshRemote();
            GetTree().CreateTimer(1.5).Timeout += () => { _remoteCopied = false; RefreshRemote(); };
        };
        row.AddChild(_remoteLink);
        var caption = UiTheme.Text("Video", 16, UiTheme.Muted);
        caption.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(caption);
        var group = new ButtonGroup();
        foreach (var quality in Enum.GetValues<GrimesGolf.Core.Storage.RemoteVideo>())
        {
            var b = new Button
            {
                Text = quality switch { GrimesGolf.Core.Storage.RemoteVideo.P720 => "720p", GrimesGolf.Core.Storage.RemoteVideo.P1080 => "1080p", _ => "Off" },
                ToggleMode = true, ButtonGroup = group, ThemeTypeVariation = "TabButton", CustomMinimumSize = new Vector2(66, 34),
                TooltipText = quality switch
                {
                    GrimesGolf.Core.Storage.RemoteVideo.P720 => "Remote players watch this screen: about 3 Mbps of your upload for each of them",
                    GrimesGolf.Core.Storage.RemoteVideo.P1080 => "Sharper: about 6 Mbps of your upload for each remote player",
                    _ => "No video: remote players see only whose turn it is",
                },
            };
            b.AddThemeFontSizeOverride("font_size", 16);
            var q = quality;
            b.Toggled += on => { if (on && _remoteVideo != q) { _remoteVideo = q; RemoteVideoPicked?.Invoke(q); } };
            row.AddChild(b);
            _remoteVideoButtons.Add((quality, b));
        }
        block.AddChild(row);
        _remoteNote = UiTheme.Text("", 14, UiTheme.Muted);
        _remoteNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        block.AddChild(_remoteNote);
        body.AddChild(block);
        _remoteBlock = block;
        RefreshRemote();
    }

    /// <summary>Whether the Player List card offers remote players at all.</summary>
    public void SetRemoteAvailable(bool available)
    {
        _remoteAvailable = available;
        RefreshRemote();
    }

    /// <summary>
    /// Remote players as they stand: on or off, the address friends open (empty until the lobby is open), a line about
    /// how it's going (who has joined, the video), and for each one in the player list (by name) what their row says
    /// about them.
    /// </summary>
    public void SetRemote(bool on, string address, string note, GrimesGolf.Core.Storage.RemoteVideo video, IReadOnlyDictionary<string, string> players)
    {
        (_remoteOn, _remoteAddress, _remoteText, _remoteVideo) = (on, address, note, video);
        _playerList.SetTags(players);   // each remote player's row in the player list says so, and how their monitor is
        RefreshRemote();
    }

    private void RefreshRemote()
    {
        if (_remoteSwitch == null || _remoteBlock == null || _remoteLink == null || _remoteNote == null) return;
        _remoteSwitch.Visible = _remoteAvailable;
        _remoteSwitch.SetPressedNoSignal(_remoteOn);
        // The row is there while remote players are on, or to say why they couldn't be switched on.
        _remoteBlock.Visible = _remoteAvailable && (_remoteOn || _remoteText.Length > 0);
        foreach (var (value, b) in _remoteVideoButtons) b.SetPressedNoSignal(value == _remoteVideo);
        bool open = _remoteOn && _remoteAddress.Length > 0;
        _remoteLink.Text = _remoteCopied ? "Link copied" : open ? _remoteAddress : _remoteOn ? "Opening the lobby…" : "Off";
        _remoteLink.Disabled = !open;
        _remoteLink.TooltipText = open ? "The address friends open in Chrome. Press to copy it." : "";
        _remoteNote.Text = _remoteText;
        _remoteNote.Visible = _remoteText.Length > 0;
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
            var card = _courseCards.GetValueOrDefault(_selected);
            var holes = _setup.Pick(teed?.GetValueOrDefault(_setup.Tees) ?? all);
            // How long holes are from a set of tees: the course's scorecard where it has the yardage, else as measured.
            double Yards(TeeColor tees, IEnumerable<Hole> from) => card?.Yards(tees, from) ?? from.Sum(h => h.LengthYards);
            // Each tee button says how long these holes are from there, under the name the scorecard gives those tees.
            foreach (var (color, button) in _teeButtons)
            {
                var named = card?.For(color);
                string name = named?.Name ?? color.ToString();
                button.Text = teed?.GetValueOrDefault(color) is { } from ? $"{name}  {Yards(color, _setup.Pick(from)):#,0} yd" : name;
                button.TooltipText = named == null ? _teeTips.GetValueOrDefault(color, "")
                    : $"The scorecard's {named.Name} tees{(named.RatingText.Length > 0 ? $" ({named.RatingText})" : "")}. {_teeTips.GetValueOrDefault(color, "")}";
            }
            string which = holes.Count == all.Count ? "" : holes.Count <= 6 ? $" ({string.Join(", ", holes.Select(h => h.Number))})" : $" ({holes[0].Number}-{holes[^1].Number})";
            _holesNote.Text = $"{holes.Count} hole{(holes.Count == 1 ? "" : "s")}{which}  ·  Par {holes.Sum(h => h.Par)}  ·  {Yards(_setup.Tees, holes):#,0} yd";
            // The chosen tees' rating and slope, and the credit the scorecard's numbers need wherever they're shown.
            if (card != null)
                _holesNote.Text += (card.For(_setup.Tees)?.RatingText is { Length: > 0 } rating ? $"  ·  {rating}" : "") + $"\n{card.CreditLine}";
        }
        else
        {
            _holesNote.Text = "Loading the course…";
            foreach (var (color, button) in _teeButtons) { button.Text = color.ToString(); button.TooltipText = _teeTips.GetValueOrDefault(color, ""); }
        }
        _courseAltitude.Text = _altitudeFeet.TryGetValue(_selected, out var ft) ? $"Course ({ft:#,0} ft)" : "Course";
    }

    /// <summary>A course's holes and height above sea level (ft), once it's loaded, for Game Setup; and its scorecard as the game shows it, if any.</summary>
    public void SetCourseHoles(int index, IReadOnlyList<Hole> holes, double altitudeFeet, IReadOnlyDictionary<TeeColor, IReadOnlyList<Hole>>? teed = null, ShownCard? card = null)
    {
        _holes[index] = holes;
        if (teed != null) _teed[index] = teed; else _teed.Remove(index);
        if (card != null) _courseCards[index] = card; else _courseCards.Remove(index);
        _altitudeFeet[index] = altitudeFeet;
        if (index == _selected && OnSubPage) RefreshSetupNotes();
        if (index == _pinCourse && _pinLeft.Visible) RefreshPinHoles();
    }
}
