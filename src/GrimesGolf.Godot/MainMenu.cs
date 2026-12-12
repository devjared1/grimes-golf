using Godot;
using GrimesGolf.Core;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>A course in the New Round grid.</summary>
/// <param name="Name">The name the course is known by in saved rounds and settings ("Deer Run (Moulton, AL)").</param>
/// <param name="Course">The course's own name ("Deer Run").</param>
/// <param name="Place">Where it is ("Moulton, AL"), if that's known.</param>
public sealed record CourseCard(string Name, string Description, string Course, string? Place);

/// <summary>
/// The main menu: the home screen the app opens on (<see cref="HomeScreen"/>) and the pages it leads to, all in its look:
/// New Round (pick a course from a grid that can be searched and filtered by state, the players and the Game Setup,
/// <c>MainMenu.Setup.cs</c>, and start a round), Practice (the Range, the Putting Green and the Chipping Green) and Games
/// (<c>MainMenu.Games.cs</c>, with Closest to the Pin's setup). Practice and Games are <see cref="CardPage"/>s; New Round
/// and a game's setup share one two-column page (<see cref="_setupPage"/>).
/// Works with a mouse, keyboard or gamepad (arrows / D-pad move, Enter / A picks, Esc / B goes back from a page).
/// </summary>
public partial class MainMenu : Control
{
    // (The launch monitor, the home player and Settings are in the top bar of every page: see TopBar's events.)
    public event Action? ResumePressed, RangePressed, HistoryPressed, QuitPressed, OnlinePressed;
    /// <summary>A practice green was picked on Practice.</summary>
    public event Action<PracticeKind>? PracticePressed;
    /// <summary>Start a new round on this course, set up like this.</summary>
    public event Action<int, GameSetup>? StartCourse;
    /// <summary>The course list wants this course's stats (answer with <see cref="SetCourseStats"/>).</summary>
    public event Action<int>? CourseStatsWanted;
    /// <summary>The course grid wants every course's holes, par and length (answer with <see cref="SetCourseSummary"/>).</summary>
    public event Action? CourseSummariesWanted;
    public event Action? GetCoursesPressed;
    /// <summary>The player list was edited (it applies straight away).</summary>
    public event Action<IReadOnlyList<Golfer>>? PlayersEdited;
    /// <summary>Save was pressed on a row of the player list.</summary>
    public event Action<Golfer>? GuestSaved;

    // The pages, each filling the screen: the home screen, Practice, Games, and the setup page that New Round and Closest
    // to the Pin's setup share (each has its own header, left and right columns and Start button on it).
    private HomeScreen _home = null!;
    private CardPage _practicePage = null!, _gamesPage = null!;
    private Control _setupPage = null!;
    private HBoxContainer _coursesHead = null!, _pinHead = null!;
    private PanelContainer _coursesCard = null!;
    private VBoxContainer _courses = null!, _newGameRight = null!;
    private GridContainer _courseGrid = null!;
    private LineEdit _search = null!;
    private OptionButton _stateFilter = null!;
    private Label _noMatch = null!;
    private ScrollContainer _courseScroll = null!;
    private Button _start = null!;
    private PlayerListEditor _playerList = null!;
    private readonly List<CourseTile> _courseTiles = new();
    /// <summary>Each course's stats line: from loading it to play (<see cref="_stats"/>), or from its map alone for the grid (<see cref="_summaries"/>).</summary>
    private readonly Dictionary<int, string> _stats = new(), _summaries = new();
    private IReadOnlyList<CourseCard> _cards = Array.Empty<CourseCard>();
    private int _selected;
    private bool _scrollingToCourse;

    private const string NoMatchText = "No courses match. Try fewer words, or All states.";
    private const string NoCoursesText = "No courses found: the app's courses folder is missing or empty. Reinstalling will put it back, or get one with Get More Courses.";

    /// <summary>Shows Online Round (only in development builds until it has been tried between two houses).</summary>
    public void SetOnlineAvailable(bool available) => _home.SetOnlineAvailable(available);

    /// <summary>The last few finished rounds, for the home screen.</summary>
    public void SetRecentRounds(IReadOnlyList<RecentRound> rounds) => _home.SetRecentRounds(rounds);
    public void SetStats(GrimesGolf.Core.Storage.PlayerStats stats, string? player) => _home.SetStats(stats, player);

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        _home = new HomeScreen { Visible = false };
        _home.NewRoundPressed += ShowCourses;
        _home.ResumePressed += () => ResumePressed?.Invoke();
        _home.PracticePressed += ShowPractice;
        _home.GamesPressed += ShowGames;
        _home.OnlinePressed += () => OnlinePressed?.Invoke();
        _home.HistoryPressed += () => HistoryPressed?.Invoke();
        _home.QuitPressed += () => QuitPressed?.Invoke();
        AddChild(_home);

        BuildSetupPage();
        BuildPracticePage();
        BuildGamesPage();
        SetMonitorStatus("Not connected", UiTheme.Muted);
    }

    /// <summary>
    /// The page New Round and Closest to the Pin's setup share: the top bar, then Back and the title; the course on the left
    /// and the players and the setup on the right; Start at the bottom right.
    /// </summary>
    private void BuildSetupPage()
    {
        _setupPage = new Control { Visible = false };
        HomeLook.AddBackdrop(_setupPage);
        AddChild(_setupPage);
        var page = HomeLook.AddPage(_setupPage, 24);
        page.AddChild(new TopBar());

        _coursesHead = HomeLook.Header("New Round", "Pick a course and who's playing, and set up the game", "Back to the menu  [Esc, gamepad B]", ShowHome, out _);
        page.AddChild(_coursesHead);
        _pinHead = HomeLook.Header("Closest to the Pin", "Pick a par 3 and who's playing: the closest shot wins", "Back to the games  [Esc, gamepad B]", ShowGames, out _);
        page.AddChild(_pinHead);

        // The course a little wider than the players and the setup.
        const float leftShare = 1.05f, rightShare = 1;
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 28);
        page.AddChild(body);
        var left = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = leftShare };
        body.AddChild(left);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = rightShare };
        body.AddChild(right);
        BuildCoursePage(left);
        BuildNewGameRight(right);
        BuildPinPage(left);
        BuildPinRight(right);

        // Start, at the bottom right.
        var starts = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        starts.AddThemeConstantOverride("separation", 14);
        page.AddChild(starts);
        _start = PillButton.Primary("Start Round", 64, 22, Glyph.Flag, "Start the round on the course picked");
        _start.CustomMinimumSize = new Vector2(280, 64);
        _start.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _start.Pressed += () => StartCourse?.Invoke(_selected, _setup);
        starts.AddChild(_start);
        _pinStart = PillButton.Primary("Start Game", 64, 22, Glyph.Flag, "Start Closest to the Pin");
        _pinStart.CustomMinimumSize = new Vector2(280, 64);
        _pinStart.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _pinStart.Pressed += StartPin;
        starts.AddChild(_pinStart);
    }

    /// <summary>Practice: the range, the putting green and the chipping green, as big cards (the Games page is built the same way, <c>MainMenu.Games.cs</c>).</summary>
    private void BuildPracticePage()
    {
        _practicePage = NewCardPage("Practice", "Warm up on the range, or work on your short game");
        _practicePage.AddCard("Range", "Hit balls on the driving range, with every shot's numbers", Glyph.Range,
            "Hit balls on the driving range", () => RangePressed?.Invoke());
        _practicePage.AddCard("Putting Green", "A big green with six holes: put the ball anywhere on it and aim at any hole", Glyph.Putting,
            "A big practice green with six holes", () => PracticePressed?.Invoke(PracticeKind.Putting));
        _practicePage.AddCard("Chipping Green", "Chips, pitches and bunker shots from spots around a green with four holes", Glyph.Chipping,
            "Chips, pitches and bunker shots around a practice green", () => PracticePressed?.Invoke(PracticeKind.Chipping));
    }

    private CardPage NewCardPage(string title, string subtitle)
    {
        var page = new CardPage(title, subtitle) { Visible = false };
        page.BackPressed += ShowHome;
        AddChild(page);
        return page;
    }

    /// <summary>A card on the setup page with a title, and room for something at the right of it (<paramref name="head"/>).</summary>
    private static PanelContainer SetupCard(string title, out VBoxContainer body, out HBoxContainer head, float padH = 26, float padV = 22)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", HomeLook.Card(padH, padV));
        body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 10);
        card.AddChild(body);
        head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 10);
        var name = UiTheme.Text(title, 22, UiTheme.Ink, bold: true);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(name);
        body.AddChild(head);
        return card;
    }

    /// <summary>New Round's right side: the player list, then Game Setup under it, filling the column (and scrolling).</summary>
    private void BuildNewGameRight(VBoxContainer right)
    {
        _newGameRight = new VBoxContainer { Visible = false, SizeFlagsVertical = SizeFlags.ExpandFill };
        _newGameRight.AddThemeConstantOverride("separation", 24);
        right.AddChild(_newGameRight);

        _newGameRight.AddChild(SetupCard("Player List", out var v, out var head));
        BuildRemote(head, v);   // (first: its switch goes left of Add, its row above the players)
        _playerList = new PlayerListEditor { AddButtonHost = head };
        _playerList.SaveGuest += g => GuestSaved?.Invoke(g);
        _playerList.Changed += () => PlayersEdited?.Invoke(_playerList.Golfers);
        v.AddChild(_playerList);
        BuildSetupCard(_newGameRight);
    }

    /// <summary>New Round's left side: the courses, in a card: Get More Courses, a search box and a state filter over a grid of them.</summary>
    private void BuildCoursePage(VBoxContainer left)
    {
        _coursesCard = SetupCard("Course", out _courses, out var head, 22, 20);
        _coursesCard.SizeFlagsVertical = SizeFlags.ExpandFill;
        _coursesCard.Visible = false;
        _courses.SizeFlagsVertical = SizeFlags.ExpandFill;
        _courses.AddThemeConstantOverride("separation", 14);
        left.AddChild(_coursesCard);
        var more = PillButton.Quiet("Get More Courses", 42, 16, "Download other courses");
        more.Pressed += () => GetCoursesPressed?.Invoke();
        head.AddChild(more);

        var find = new HBoxContainer();
        find.AddThemeConstantOverride("separation", 10);
        _search = new LineEdit { PlaceholderText = "Search courses or towns", ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                                 CustomMinimumSize = new Vector2(0, 46) };
        _search.AddThemeFontSizeOverride("font_size", 16);
        var field = UiTheme.Box(new Color(0, 0, 0, 0.25f), 23, 1, 6, 18);
        field.BorderColor = new Color(1, 1, 1, 0.1f);
        var fieldFocus = (StyleBoxFlat)field.Duplicate();
        fieldFocus.BorderColor = new Color(UiTheme.Accent, 0.7f);
        _search.AddThemeStyleboxOverride("normal", field);
        _search.AddThemeStyleboxOverride("focus", fieldFocus);
        _search.TextChanged += _ => FilterCourses();
        find.AddChild(_search);
        _stateFilter = new OptionButton { CustomMinimumSize = new Vector2(190, 46), TooltipText = "Only the courses in one state", FitToLongestItem = true };
        _stateFilter.AddThemeFontSizeOverride("font_size", 16);
        foreach (var (state, bg) in new[] { ("normal", new Color(1, 1, 1, 0.07f)), ("hover", new Color(1, 1, 1, 0.12f)), ("pressed", new Color(1, 1, 1, 0.05f)) })
            _stateFilter.AddThemeStyleboxOverride(state, UiTheme.Box(bg, 23, 0, 6, 18));
        find.AddChild(_stateFilter);
        _stateFilter.ItemSelected += _ => FilterCourses();
        _courses.AddChild(find);

        // Fills the card, and scrolls.
        _courseScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true,
                                              SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 120) };
        _courseGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _courseGrid.AddThemeConstantOverride("h_separation", 12);
        _courseGrid.AddThemeConstantOverride("v_separation", 12);
        _courseScroll.AddChild(_courseGrid);
        _courseScroll.Resized += FitCourseColumns;
        _courses.AddChild(_courseScroll);
        _noMatch = UiTheme.Text(NoMatchText, 16, UiTheme.Muted);
        _noMatch.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _noMatch.Visible = false;
        _courses.AddChild(_noMatch);
    }

    /// <summary>Three columns of courses when there's room for them (a wide window, normal text), two otherwise.</summary>
    private void FitCourseColumns()
    {
        int columns = _courseScroll.Size.X >= 3 * 250 ? 3 : 2;
        if (_courseGrid.Columns != columns) _courseGrid.Columns = columns;
    }

    public bool IsOpen => Visible;
    /// <summary>On New Round, Practice, Games or a game's setup (Esc / B goes back from there, see <see cref="Back"/>).</summary>
    public bool OnSubPage => Visible && (_setupPage.Visible || _practicePage.Visible || _gamesPage.Visible);

    /// <summary>
    /// Shows the menu. <paramref name="resume"/> describes the unfinished round (null = none, Resume is hidden);
    /// <paramref name="golfers"/> is who a new round would start with, <paramref name="saved"/> who can be picked for
    /// it, <paramref name="home"/> the home player's name, and <paramref name="setup"/> the game setup New Round starts from.
    /// </summary>
    public void Open(string? resume, IReadOnlyList<CourseCard> courses, int selected, IReadOnlyList<Golfer> golfers, IReadOnlyList<Golfer> saved, string? home, GameSetup setup)
    {
        // What's known about each course goes by its place on the list, which downloading a course can change.
        if (!_cards.SequenceEqual(courses))
        {
            _stats.Clear();
            _summaries.Clear();
            _holes.Clear();
            _altitudeFeet.Clear();
        }
        _cards = courses;
        SetPlayers(golfers, saved, home);
        _setup = setup;
        _selected = Math.Clamp(selected, 0, Math.Max(0, courses.Count - 1));
        _home.SetResume(resume);
        // (A search is kept while going to Get More Courses and back, not from one visit to the menu to the next.)
        _search.Text = "";
        if (_stateFilter.ItemCount > 0) _stateFilter.Select(0);
        Visible = true;
        ShowHome();
    }

    public void Close()
    {
        Visible = false;
        GetViewport().GuiReleaseFocus();
    }

    /// <summary>Updates the players and the player list (after the settings change).</summary>
    public void SetPlayers(IReadOnlyList<Golfer> golfers, IReadOnlyList<Golfer> saved, string? home)
    {
        _playerList.NotSavable = home;
        _playerList.SetSavedPlayers(saved);
        _playerList.Load(golfers);
        _pinPlayerList.NotSavable = home;
        _pinPlayerList.SetSavedPlayers(saved);
        TopBar.SetPlayer(home);
        SetGolfers(golfers);
    }

    /// <summary>Who's playing, after the player list was edited here (its rows are left alone: someone may be typing in one).</summary>
    public void SetGolfers(IReadOnlyList<Golfer> golfers)
    {
        _golfers = golfers;
        if (OnSubPage) RefreshSetupNotes();
    }

    /// <summary>
    /// A player joined from a web page: they get a row in New Round's player list, beside the players at this PC (whose
    /// rows are left as they are).
    /// </summary>
    public void AddPlayerRow(Golfer golfer) => _playerList.AddPlayer(golfer);

    /// <summary>A player on a web page changed their name there: their row in New Round's player list takes it.</summary>
    public void RenamePlayerRow(string from, string to) => _playerList.RenamePlayer(from, to);

    /// <summary>Players who were on web pages have gone: their rows leave New Round's player list.</summary>
    public void RemovePlayerRows(IReadOnlyCollection<string> names) => _playerList.RemovePlayers(names);

    /// <summary>Who can be picked for the player list.</summary>
    public void SetSavedPlayers(IReadOnlyList<Golfer> saved)
    {
        _playerList.SetSavedPlayers(saved);
        _pinPlayerList.SetSavedPlayers(saved);
    }

    /// <summary>A newer version of the app can be downloaded: the home screen says so beside the version number.</summary>
    public void ShowUpdate(Releases.Update update) => _home.ShowUpdate(update.Version, update.Page);

    /// <summary>Straight to Practice (to check how it looks).</summary>
    public void OpenPracticePage()
    {
        if (Visible) ShowPractice();
    }

    /// <summary>Straight to New Round (back from Get More Courses, or to check how it looks).</summary>
    public void OpenCoursePage()
    {
        if (Visible) ShowCourses();
    }

    /// <summary>Shows one of the pages and hides the others.</summary>
    private void ShowPage(Control page)
    {
        foreach (var p in new[] { _home, _practicePage, _gamesPage, _setupPage }) p.Visible = p == page;
    }

    /// <summary>The home screen. (Also where Back goes from the other pages.)</summary>
    public void ShowHome()
    {
        ShowPage(_home);
        _home.FocusFirst();
    }

    /// <summary>Practice: the range, the putting green and the chipping green.</summary>
    private void ShowPractice() => ShowCardPage(_practicePage);

    /// <summary>Shows Practice or Games.</summary>
    private void ShowCardPage(CardPage page)
    {
        ShowPage(page);
        page.FocusFirst();
    }

    /// <summary>The setup page with New Round's parts on it (<paramref name="round"/>) or Closest to the Pin's.</summary>
    private void ShowSetupPage(bool round)
    {
        ShowPage(_setupPage);
        _coursesHead.Visible = _coursesCard.Visible = _newGameRight.Visible = _start.Visible = round;
        _pinHead.Visible = _pinLeft.Visible = _pinRight.Visible = _pinStart.Visible = !round;
    }

    private void ShowCourses()
    {
        ShowSetupPage(round: true);
        foreach (var sync in _syncRows) sync();
        RefreshSetupNotes();
        foreach (var c in _courseGrid.GetChildren()) c.Free();
        _courseTiles.Clear();
        var group = new ButtonGroup();
        for (int i = 0; i < _cards.Count; i++)
        {
            int index = i;
            var tile = new CourseTile(_cards[i], group);
            tile.SetStats(TileStats(i));
            tile.Button.Toggled += on => { if (on) SelectCourse(index); };
            _courseGrid.AddChild(tile);
            _courseTiles.Add(tile);
        }
        FitCourseColumns();
        RefreshStateFilter();
        FilterCourses();
        if (_courseTiles.Count > 0) _courseTiles[_selected].Button.ButtonPressed = true;
        SelectCourse(_selected);
        _start.Disabled = _cards.Count == 0;
        if (_cards.Count == 0) return;
        CourseSummariesWanted?.Invoke();
        _start.GrabFocus();
    }

    /// <summary>The states the courses are in, for the filter (it keeps the one picked, if it's still there).</summary>
    private void RefreshStateFilter()
    {
        string? picked = _stateFilter.Selected > 0 ? _stateFilter.GetItemText(_stateFilter.Selected) : null;
        _stateFilter.Clear();
        _stateFilter.AddItem("All states");
        var states = CoursePlace.States(_cards.Select(c => c.Place));
        foreach (var state in states) _stateFilter.AddItem(state);
        int keep = picked == null ? -1 : states.FindIndex(s => string.Equals(s, picked, StringComparison.OrdinalIgnoreCase));
        _stateFilter.Select(keep + 1);
        _stateFilter.Visible = states.Count > 0;
    }

    /// <summary>
    /// Shows the courses in the state picked whose name, town or state has every word typed in the search box. (The course picked
    /// stays picked even if it's filtered out.)
    /// </summary>
    private void FilterCourses()
    {
        string? state = _stateFilter.Selected > 0 ? _stateFilter.GetItemText(_stateFilter.Selected) : null;
        int shown = 0;
        for (int i = 0; i < _courseTiles.Count; i++)
        {
            bool show = CoursePlace.Matches(_cards[i].Name, _cards[i].Place, state, _search.Text);
            _courseTiles[i].Visible = show;
            if (show) shown++;
        }
        _noMatch.Text = _courseTiles.Count == 0 ? NoCoursesText : NoMatchText;
        _noMatch.Visible = shown == 0;
    }

    /// <summary>Scrolls the grid to the selected course, once the grid's new size has been laid out.</summary>
    private async void ShowSelectedCourse()
    {
        // One scroll per frame: each is worked out from where the grid was, so a second one would scroll it twice as far.
        if (_scrollingToCourse) return;
        _scrollingToCourse = true;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _scrollingToCourse = false;
        if (_courses.IsVisibleInTree() && _selected < _courseTiles.Count && _courseTiles[_selected].Visible) _courseScroll.EnsureControlVisible(_courseTiles[_selected]);
    }

    /// <summary>A course was picked (its tile is lit): it's loaded for its holes and tees, which the setup notes use.</summary>
    private void SelectCourse(int index)
    {
        if (index >= _cards.Count) return;
        _selected = index;
        ShowSelectedCourse();
        if (!_stats.ContainsKey(index)) CourseStatsWanted?.Invoke(index);
        RefreshSetupNotes();
    }

    /// <summary>A course's stats line ("18 holes · Par 72 · 6,412 yd"), once it's loaded.</summary>
    public void SetCourseStats(int index, string stats)
    {
        _stats[index] = stats;
        if (index < _courseTiles.Count) _courseTiles[index].SetStats(stats);
        if (index < _pinCourseGrid.GetChildCount()) ((CourseTile)_pinCourseGrid.GetChild(index)).SetStats(stats);
    }

    /// <summary>A course's stats line for the grid, read from its map alone (see <see cref="CourseSummariesWanted"/>).</summary>
    public void SetCourseSummary(int index, string stats)
    {
        _summaries[index] = stats;
        if (index < _courseTiles.Count) _courseTiles[index].SetStats(TileStats(index));
        if (index < _pinCourseGrid.GetChildCount()) ((CourseTile)_pinCourseGrid.GetChild(index)).SetStats(TileStats(index));
    }

    private string TileStats(int index) => _stats.GetValueOrDefault(index) ?? _summaries.GetValueOrDefault(index) ?? "";

    /// <summary>Which monitor is connected ("Garmin Approach R10"), beside its status in the top bar (null: none).</summary>
    public void SetMonitorName(string? name) => TopBar.SetMonitorName(name);

    /// <summary>Monitor status as in the round's top bar ("Ready — hit!", "Not connected", ...) with its color (the dot beside it).</summary>
    public void SetMonitorStatus(string text, Color accent) => TopBar.SetMonitorStatus(text, accent);

    /// <summary>A launch monitor is connected: its pill in the top bar turns green.</summary>
    public void SetMonitorConnected(bool connected) => TopBar.SetMonitorConnected(connected);
}
