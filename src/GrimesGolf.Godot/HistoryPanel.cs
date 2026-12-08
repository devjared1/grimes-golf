using Godot;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// History, from the main menu: finished rounds with their scorecards, and practice by day with each player's
/// averages per club. A list on the left (arrows / D-pad move through it), what's picked on the right.
/// </summary>
public partial class HistoryPanel : Control
{
    public event Action? Closed;

    private Button _roundsTab = null!, _practiceTab = null!;
    private VBoxContainer _list = null!, _detail = null!;
    private ScrollContainer _detailScroll = null!;
    private ButtonGroup _itemGroup = new();
    private IReadOnlyList<SavedRound> _rounds = Array.Empty<SavedRound>();
    private IReadOnlyList<ShotDay> _days = Array.Empty<ShotDay>();

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Visible = false;
        HomeLook.AddBackdrop(this);
        var page = HomeLook.AddPage(this, 26);
        page.AddChild(new TopBar());

        var head = HomeLook.Header("History", "Finished rounds with their scorecards, and practice by day with your averages per club",
            "Back to the menu  [Esc, gamepad B]", Close, out _);
        // Rounds and Practice, as one pill with the picked half filled green.
        var tabsPill = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var pillBox = HomeLook.Pill();
        pillBox.SetContentMarginAll(5);
        tabsPill.AddThemeStyleboxOverride("panel", pillBox);
        var tabRow = new HBoxContainer();
        tabRow.AddThemeConstantOverride("separation", 4);
        tabsPill.AddChild(tabRow);
        var tabs = new ButtonGroup();
        _roundsTab = Tab("Rounds", "Finished rounds and their scorecards", tabs);
        _roundsTab.Toggled += on => { if (on) ShowRounds(); };
        tabRow.AddChild(_roundsTab);
        _practiceTab = Tab("Practice", "Shots by day, with each player's averages per club", tabs);
        _practiceTab.Toggled += on => { if (on) ShowDays(); };
        tabRow.AddChild(_practiceTab);
        head.AddChild(tabsPill);
        page.AddChild(head);

        // The list on the left, what's picked in it on the right (most of the screen, so an 18-hole card and a full bag of
        // clubs fit at large text sizes).
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 28);
        var listCard = new PanelContainer { CustomMinimumSize = new Vector2(440, 0) };
        listCard.AddThemeStyleboxOverride("panel", HomeLook.Card(12, 12));
        var listScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 4);
        listScroll.AddChild(_list);
        listCard.AddChild(listScroll);
        body.AddChild(listCard);
        var detailCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        detailCard.AddThemeStyleboxOverride("panel", HomeLook.Card(34, 28));
        _detailScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Auto };
        _detail = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _detail.AddThemeConstantOverride("separation", 12);
        _detailScroll.AddChild(_detail);
        detailCard.AddChild(_detailScroll);
        body.AddChild(detailCard);
        page.AddChild(body);
    }

    private static Button Tab(string text, string tooltip, ButtonGroup group)
    {
        var b = new Button { Text = text, TooltipText = tooltip, ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(140, 46) };
        b.AddThemeFontSizeOverride("font_size", 18);
        b.AddThemeFontOverride("font", UiTheme.Bold);
        StyleBoxFlat Look(Color bg) => UiTheme.Box(bg, 23, 0, 0, 22);
        b.AddThemeStyleboxOverride("normal", Look(new Color(1, 1, 1, 0)));
        b.AddThemeStyleboxOverride("hover", Look(new Color(1, 1, 1, 0.07f)));
        b.AddThemeStyleboxOverride("pressed", Look(UiTheme.Accent));
        b.AddThemeStyleboxOverride("hover_pressed", Look(UiTheme.AccentHover));
        var focus = Look(new Color(0, 0, 0, 0));
        focus.SetBorderWidthAll(2);
        focus.BorderColor = new Color(1, 1, 1, 0.85f);
        b.AddThemeStyleboxOverride("focus", focus);
        foreach (var name in new[] { "font_color", "font_focus_color" }) b.AddThemeColorOverride(name, UiTheme.Muted);
        b.AddThemeColorOverride("font_hover_color", UiTheme.Ink);
        foreach (var name in new[] { "font_pressed_color", "font_hover_pressed_color" }) b.AddThemeColorOverride(name, HomeLook.DarkInk);
        return b;
    }

    /// <summary>Opens on Rounds, or on Practice when there are no finished rounds but there are shots.</summary>
    public void Open(IReadOnlyList<SavedRound> rounds, IReadOnlyList<ShotDay> days)
    {
        _rounds = rounds;
        _days = days;
        Visible = true;
        var tab = rounds.Count == 0 && days.Count > 0 ? _practiceTab : _roundsTab;
        if (tab.ButtonPressed) { if (tab == _roundsTab) ShowRounds(); else ShowDays(); }
        else tab.ButtonPressed = true;
    }

    /// <summary>Switches to the Practice tab.</summary>
    public void ShowPractice() => _practiceTab.ButtonPressed = true;

    public void Close()
    {
        Visible = false;
        ClearList();
        ClearDetail();
        Closed?.Invoke();
    }

    // ---- rounds ------------------------------------------------------------------------------

    private void ShowRounds()
    {
        ClearList();
        if (_rounds.Count == 0)
        {
            Empty("No finished rounds yet", "A round is kept here when its last hole is played. An unfinished round is under Resume round on the home screen.");
            _roundsTab.GrabFocus();
            return;
        }
        foreach (var r in _rounds)
        {
            // One player: their score at the right; more: how many (their scores are in the scorecard).
            string holes = $"{r.Pars.Length} hole{(r.Pars.Length == 1 ? "" : "s")}";
            if (r.Players.Length == 1 && History.Totals(r)[0] is var t)
                AddItem(Short(r.Course), $"{r.Started:ddd d MMM yyyy}  ·  {holes}", t.Strokes.ToString(), Hud.ToPar(t.ToPar), () => ShowRound(r));
            else
                AddItem(Short(r.Course), $"{r.Started:ddd d MMM yyyy}  ·  {holes}  ·  {r.Players.Length} players", null, null, () => ShowRound(r));
        }
    }

    private void ShowRound(SavedRound r)
    {
        ClearDetail();
        var totals = History.Totals(r);
        Heading(r.Course, $"{r.Started:dddd d MMMM yyyy, HH:mm}  ·  {GameSetup.Name(r.Game.TypeFor(r.Players.Length))}  ·  {r.Pars.Length} holes, par {r.Pars.Sum()}");

        var line = new HFlowContainer();
        line.AddThemeConstantOverride("h_separation", 22);
        for (int i = 0; i < totals.Count; i++)
        {
            var t = totals[i];
            string holes = t.HolesPlayed < r.Pars.Length ? $"  ({t.HolesPlayed} holes)" : "";
            line.AddChild(UiTheme.Text($"{t.Player}  {t.Strokes} ({Hud.ToPar(t.ToPar)}){holes}", 19, UiTheme.PlayerColor(i), bold: true));
        }
        _detail.AddChild(line);

        var grid = new GridContainer();
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 6);
        _detail.AddChild(grid);
        var rows = r.Players.Select((p, i) => new ScorecardRow(p.Name, p.Scores, UiTheme.PlayerColor(i))).ToList();
        Hud.FillScorecard(grid, History.HoleNumbers(r), r.Pars, rows, -1);

        var rules = r.Rules;
        _detail.AddChild(Note($"House rules: {rules.Mulligans} mulligan{(rules.Mulligans == 1 ? "" : "s")} each" +
                              (rules.GimmeUnits > 0 ? $", gimmes inside {rules.GimmeFeet:0.#} ft" : "") +
                              (rules.PickUpAtDoublePar ? ", pick up at double par" : "")));
    }

    // ---- practice ----------------------------------------------------------------------------

    private void ShowDays()
    {
        ClearList();
        if (_days.Count == 0)
        {
            Empty("No shots saved yet", "Every shot is kept, on the range and on a course. They're listed here by day.");
            _practiceTab.GrabFocus();
            return;
        }
        foreach (var d in _days)
        {
            bool monitor = d.MonitorShots > 0;
            int shots = monitor ? d.MonitorShots : d.ScreenShots;
            AddItem($"{d.Day:ddd d MMM yyyy}", string.Join(", ", d.Places.Select(Short)), shots.ToString(),
                    monitor ? (shots == 1 ? "shot" : "shots") : "on-screen", () => ShowDay(d));
        }
    }

    private void ShowDay(ShotDay d)
    {
        ClearDetail();
        var parts = new List<string>();
        if (d.MonitorShots > 0) parts.Add($"{d.MonitorShots} launch monitor shot{(d.MonitorShots == 1 ? "" : "s")}");
        if (d.ScreenShots > 0) parts.Add($"{d.ScreenShots} on-screen swing{(d.ScreenShots == 1 ? "" : "s")}");
        parts.Add(string.Join(", ", d.Places));
        Heading($"{d.Day:dddd d MMMM yyyy}", string.Join("  ·  ", parts));

        for (int p = 0; p < d.Players.Count; p++)
        {
            var player = d.Players[p];
            _detail.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
            _detail.AddChild(UiTheme.Text($"{player.Player}  ·  {player.Shots} shot{(player.Shots == 1 ? "" : "s")}", 20, UiTheme.PlayerColor(p), bold: true));
            if (player.Clubs.Count == 0)
            {
                _detail.AddChild(Note("No launch monitor shots with a full club (only on-screen swings or putts)."));
                continue;
            }
            var grid = new GridContainer { Columns = 6 };
            grid.AddThemeConstantOverride("h_separation", 22);
            grid.AddThemeConstantOverride("v_separation", 6);
            foreach (var h in new[] { "Club", "Shots", "Carry", "Total", "Longest", "Ball speed" }) Cell(grid, h, UiTheme.Muted, left: h == "Club");
            foreach (var c in player.Clubs)
            {
                Cell(grid, c.Label, UiTheme.Ink, bold: true, left: true);
                Cell(grid, c.Shots.ToString(), UiTheme.Muted);
                Cell(grid, $"{c.CarryYards:0} yd", UiTheme.Accent, bold: true);
                Cell(grid, $"{c.TotalYards:0} yd", UiTheme.Ink);
                Cell(grid, $"{c.LongestYards:0} yd", UiTheme.Ink);
                Cell(grid, $"{c.BallMph:0} mph", UiTheme.Ink);
            }
            _detail.AddChild(grid);
        }
        _detail.AddChild(Note("Averages are launch monitor shots only; on-screen swings and putts are left out."));
    }

    private static void Cell(GridContainer grid, string text, Color color, bool bold = false, bool left = false)
    {
        var l = UiTheme.Text(text, 16, color, bold);
        l.HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        l.CustomMinimumSize = new Vector2(left ? 150 : 70, 0);
        grid.AddChild(l);
    }

    // ---- shared ------------------------------------------------------------------------------

    /// <summary>A row of the list, as the home screen's Recent rounds: the name and a line under it, and a number at the right (with a word under it).</summary>
    private void AddItem(string title, string detail, string? number, string? numberNote, Action show)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 12);
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 2);
        var name = UiTheme.Text(title, 17, UiTheme.Ink, bold: true);
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        text.AddChild(name);
        var line = UiTheme.Text(detail, 14, UiTheme.Muted);
        line.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        text.AddChild(line);
        row.AddChild(text);
        if (number != null)
        {
            var score = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            score.AddThemeConstantOverride("separation", -4);
            var big = UiTheme.Text(number, 26, UiTheme.Ink, bold: true);
            big.HorizontalAlignment = HorizontalAlignment.Right;
            score.AddChild(big);
            if (numberNote != null)
            {
                var small = UiTheme.Text(numberNote, 13, UiTheme.Muted);
                small.HorizontalAlignment = HorizontalAlignment.Right;
                score.AddChild(small);
            }
            row.AddChild(score);
        }
        var look = UiTheme.Box(new Color(1, 1, 1, 0), 12, 1, 0);
        look.BorderColor = new Color(1, 1, 1, 0);
        var item = new ClickCard(row, look, 16, 10);
        var b = item.Button;
        b.ToggleMode = true;
        b.ButtonGroup = _itemGroup;
        // Moving through the list shows each item, so a gamepad needs no extra press.
        b.FocusEntered += () => b.ButtonPressed = true;
        b.Toggled += on => { if (on) show(); };
        _list.AddChild(item);
        if (_list.GetChildCount() == 1)
        {
            b.ButtonPressed = true;
            b.GrabFocus();
        }
    }

    private void Empty(string title, string text)
    {
        ClearDetail();
        Heading(title, text);
    }

    private void Heading(string title, string subtitle)
    {
        var name = UiTheme.Text(title, 30, UiTheme.Ink, bold: true);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.AddChild(name);
        _detail.AddChild(Note(subtitle));
        _detail.AddChild(new ColorRect { Color = UiTheme.Accent, CustomMinimumSize = new Vector2(90, 3), SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        _detail.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        _detailScroll.ScrollVertical = 0;
    }

    private static Label Note(string text)
    {
        var l = UiTheme.Text(text, 16, UiTheme.Muted);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    /// <summary>"Payne's Valley Golf Course (Hollister, MO)" → "Payne's Valley Golf Course" for the list.</summary>
    private static string Short(string course) => course.IndexOf(" (", StringComparison.Ordinal) is var i and > 0 ? course[..i] : course;

    private void ClearList()
    {
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        _itemGroup = new ButtonGroup();
    }

    private void ClearDetail()
    {
        foreach (var c in _detail.GetChildren()) { _detail.RemoveChild(c); c.QueueFree(); }
    }
}
