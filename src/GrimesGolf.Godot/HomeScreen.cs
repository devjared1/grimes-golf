using System.Globalization;
using Godot;
using GrimesGolf.Core.Storage;
using Timer = Godot.Timer;

namespace GrimesGolf.Game;

/// <summary>A finished round, as Recent rounds lists it.</summary>
/// <param name="Detail">"Today  ·  18 holes  ·  +6"</param>
/// <param name="Score">The strokes ("78").</param>
public sealed record RecentRound(string Course, string Detail, string Score)
{
    /// <summary>The round as <paramref name="player"/> played it (the first player's, if they didn't play it).</summary>
    public static RecentRound? Of(SavedRound round, string? player, DateTime today)
    {
        if (round.Players.Length == 0) return null;
        var card = round.Players.FirstOrDefault(p => player != null && p.Name.Equals(player, StringComparison.OrdinalIgnoreCase)) ?? round.Players[0];
        int played = 0, toPar = 0;
        for (int i = 0; i < card.Scores.Length && i < round.Pars.Length; i++)
            if (card.Scores[i] is int strokes) { played++; toPar += strokes - round.Pars[i]; }
        var day = round.Updated.Date;
        string when = day == today.Date ? "Today" : day == today.Date.AddDays(-1) ? "Yesterday"
            : round.Updated.ToString(day.Year == today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture);
        return new RecentRound(round.Course.Split(" (")[0], $"{when}  ·  {played} hole{(played == 1 ? "" : "s")}  ·  {Hud.ToPar(toPar)}", card.Total.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// The screen the app opens on. Along the top, the <see cref="TopBar"/> (the logo, the launch monitor, the home player
/// and Settings). On the left, pictures of the courses that change every few seconds, with New Round and (when a round is
/// unfinished) Resume round over them, and cards for Practice, Games and Online Round under them. On the right, the last
/// few finished rounds (History opens them all). Quit at the bottom left, the version at the bottom right.
/// Works with a mouse, keyboard or gamepad: every part is a button.
/// </summary>
public partial class HomeScreen : Control
{
    public event Action? NewRoundPressed, ResumePressed, PracticePressed, GamesPressed, OnlinePressed,
        HistoryPressed, QuitPressed;

    /// <summary>The pictures behind New Round: one hole from each of five courses (<c>--scenery-only</c> screenshots).</summary>
    private static readonly string[] Slides =
    {
        "paynes-valley-4.jpg", "dancing-rabbit-7.jpg", "farmlinks-15.jpg", "georgia-pines-3.jpg", "deer-run-12.jpg",
    };
    private const double SlideSeconds = 7, FadeSeconds = 1.5;
    private const int HeroButtonHeight = 68;
    /// <summary>How many finished rounds Recent rounds lists (it has the whole right column).</summary>
    public const int RecentCount = 7;

    private static readonly Color Background = HomeLook.Background;
    private static readonly Color CardColor = HomeLook.CardColor;

    private readonly List<Texture2D> _slides = new();
    private readonly TextureRect _under, _over;
    private readonly Timer _timer;
    private int _slide;
    private Tween? _fade;

    private readonly PillButton _newRound;
    private readonly ClickCard _resume, _online;
    private readonly Label _resumeNote, _version;
    private readonly VBoxContainer _rounds;
    private readonly Button _update;
    private string? _updatePage;

    public HomeScreen()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var bg = new ColorRect { Color = Background, MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (var (side, px) in new[] { ("margin_left", 64), ("margin_right", 56), ("margin_top", 22), ("margin_bottom", 18) })
            margin.AddThemeConstantOverride(side, px);
        AddChild(margin);
        var page = new VBoxContainer();
        page.AddThemeConstantOverride("separation", 24);
        margin.AddChild(page);

        // ---- the top: the logo; the launch monitor, the home player and Settings at the right
        page.AddChild(new TopBar());

        // ---- the middle: the pictures and the cards on the left, recent rounds on the right
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 28);
        page.AddChild(body);
        var left = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2.6f };
        left.AddThemeConstantOverride("separation", 28);
        body.AddChild(left);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1 };
        right.AddThemeConstantOverride("separation", 28);
        body.AddChild(right);

        // The pictures, in a rounded frame: the one showing under, the next fading in over it.
        var hero = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.55f, ClipChildren = ClipChildrenMode.Only };
        hero.AddThemeStyleboxOverride("panel", UiTheme.Box(CardColor, 20, 0, 0));
        left.AddChild(hero);
        var stage = new Control { MouseFilter = MouseFilterEnum.Ignore };
        hero.AddChild(stage);
        TextureRect Picture()
        {
            var rect = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore };
            rect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            stage.AddChild(rect);
            return rect;
        }
        _under = Picture();
        _over = Picture();
        // Darker toward the bottom, where the buttons are.
        var shade = new TextureRect { Texture = Shade(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore };
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        stage.AddChild(shade);
        var edge = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        var edgeBox = UiTheme.Box(new Color(0, 0, 0, 0), 20, 1, 0);
        edgeBox.DrawCenter = false;
        edgeBox.BorderColor = new Color(1, 1, 1, 0.1f);
        edge.AddThemeStyleboxOverride("panel", edgeBox);
        hero.AddChild(edge);

        var heroButtons = new HBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkEnd, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        heroButtons.AddThemeConstantOverride("separation", 16);
        var heroPad = UiTheme.Pad(heroButtons, 44, 40, mouse: false);
        hero.AddChild(heroPad);
        // New Round and Resume round are the same size (the course and hole under Resume round is cut short to fit).
        var heroButton = new Vector2(300, HeroButtonHeight);
        _newRound = new PillButton("New Round", UiTheme.Accent, UiTheme.AccentHover, UiTheme.AccentPressed, HomeLook.DarkInk, HeroButtonHeight, 23, Glyph.Flag,
            "Pick a course and the players, and start a round") { CustomMinimumSize = heroButton, Alignment = HorizontalAlignment.Left };
        _newRound.Pressed += () => NewRoundPressed?.Invoke();
        heroButtons.AddChild(_newRound);
        var resume = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        resume.AddThemeConstantOverride("separation", 0);
        resume.AddChild(UiTheme.Text("Resume round", 19, UiTheme.Ink, bold: true));
        _resumeNote = UiTheme.Text("", 13, new Color(UiTheme.Ink, 0.62f));
        _resumeNote.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        resume.AddChild(_resumeNote);
        var resumeLook = UiTheme.Box(new Color(0.05f, 0.08f, 0.07f, 0.82f), HeroButtonHeight / 2, 1, 0);
        resumeLook.BorderColor = new Color(1, 1, 1, 0.12f);
        _resume = new ClickCard(resume, resumeLook, 30, 0, "Carry on with the unfinished round") { Visible = false, CustomMinimumSize = heroButton };
        _resume.Button.Pressed += () => ResumePressed?.Invoke();
        heroButtons.AddChild(_resume);

        // Practice, Games and Online Round.
        var cards = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1 };
        cards.AddThemeConstantOverride("separation", 28);
        left.AddChild(cards);
        cards.AddChild(Feature("Practice", "Work on your swing at the range", Glyph.Target,
            "The driving range, and the putting and chipping greens", () => PracticePressed?.Invoke()));
        cards.AddChild(Feature("Games", "Skills challenges and party games", Glyph.Gamepad,
            "Party games: closest to the pin, and more to come", () => GamesPressed?.Invoke()));
        _online = Feature("Online Round", "Play live with friends", Glyph.Globe,
            "Play a round with friends at their own simulators", () => OnlinePressed?.Invoke());
        _online.Visible = false;
        cards.AddChild(_online);

        // The last few finished rounds.
        var recent = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true };
        recent.AddThemeStyleboxOverride("panel", Card(26, 22));
        right.AddChild(recent);
        var rv = new VBoxContainer();
        rv.AddThemeConstantOverride("separation", 10);
        recent.AddChild(rv);
        var rhead = new HBoxContainer();
        var rtitle = UiTheme.Text("Recent rounds", 22, UiTheme.Ink, bold: true);
        rtitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rtitle.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        rhead.AddChild(rtitle);
        var history = new Button { Text = "History  →", ThemeTypeVariation = "FlatButton", TooltipText = "Finished rounds and practice, with averages per club" };
        history.AddThemeFontSizeOverride("font_size", 16);
        history.AddThemeFontOverride("font", UiTheme.Bold);
        foreach (var name in new[] { "font_color", "font_focus_color" }) history.AddThemeColorOverride(name, UiTheme.Accent);
        history.AddThemeColorOverride("font_hover_color", UiTheme.AccentHover);
        history.Pressed += () => HistoryPressed?.Invoke();
        rhead.AddChild(history);
        rv.AddChild(rhead);
        _rounds = new VBoxContainer();
        _rounds.AddThemeConstantOverride("separation", 0);
        rv.AddChild(_rounds);

        // ---- the bottom: Quit; the version (and a newer one to download)
        var bottom = new HBoxContainer();
        page.AddChild(bottom);
        var quit = new GlyphButton("Quit", Glyph.Quit, $"Close {Brand.Name}") { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        quit.Pressed += () => QuitPressed?.Invoke();
        bottom.AddChild(quit);
        bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _update = new Button { ThemeTypeVariation = "FlatButton", Visible = false, SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "Open the download page" };
        _update.AddThemeColorOverride("font_color", UiTheme.Accent);
        _update.Pressed += () => { if (_updatePage != null) OS.ShellOpen(_updatePage); };
        bottom.AddChild(_update);
        _version = UiTheme.Text(Hud.Version, 15, UiTheme.Muted);
        _version.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        bottom.AddChild(_version);

        _timer = new Timer { WaitTime = SlideSeconds };
        _timer.Timeout += NextSlide;
        AddChild(_timer);
        LoadSlides();
        SetRecentRounds(Array.Empty<RecentRound>());
    }

    /// <summary>The pictures change only while the home screen is showing.</summary>
    public override void _Ready()
    {
        VisibilityChanged += () =>
        {
            if (!IsInsideTree()) return;
            if (IsVisibleInTree()) _timer.Start(); else _timer.Stop();
        };
        if (IsVisibleInTree()) _timer.Start();
    }

    /// <summary>New Round has the focus (where the keyboard and gamepad start).</summary>
    public void FocusFirst() => _newRound.GrabFocus();

    /// <summary>The unfinished round ("Deer Run · hole 5 of 18 · …"), or null for none (Resume round is hidden).</summary>
    public void SetResume(string? text)
    {
        _resume.Visible = text != null;
        _resumeNote.Text = text ?? "";
        _resume.Button.TooltipText = text == null ? "" : $"Carry on with the unfinished round: {text}";
    }

    public void SetOnlineAvailable(bool available) => _online.Visible = available;

    public void ShowUpdate(string version, string page)
    {
        _update.Text = $"Version {version} is available";
        _update.Visible = true;
        _updatePage = page;
    }

    /// <summary>Up to the last <see cref="RecentCount"/> finished rounds (the card says so when there are none).</summary>
    public void SetRecentRounds(IReadOnlyList<RecentRound> rounds)
    {
        foreach (var c in _rounds.GetChildren()) c.Free();
        if (rounds.Count == 0)
        {
            var none = UiTheme.Text("No finished rounds yet. Your scores will show up here.", 16, UiTheme.Muted);
            none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _rounds.AddChild(none);
            return;
        }
        for (int i = 0; i < Math.Min(RecentCount, rounds.Count); i++)
        {
            if (i > 0) _rounds.AddChild(new HSeparator());
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 12);
            var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            text.AddThemeConstantOverride("separation", 2);
            var course = UiTheme.Text(rounds[i].Course, 17, UiTheme.Ink, bold: true);
            course.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            text.AddChild(course);
            var detail = UiTheme.Text(rounds[i].Detail, 14, UiTheme.Muted);
            detail.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            text.AddChild(detail);
            row.AddChild(text);
            var score = UiTheme.Text(rounds[i].Score, 28, UiTheme.Ink, bold: true);
            score.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(score);
            _rounds.AddChild(UiTheme.Pad(row, 0, 8, mouse: false));
        }
    }

    private void LoadSlides()
    {
        foreach (var name in Slides)
            if ($"res://assets/home/{name}" is var path && ResourceLoader.Exists(path)) _slides.Add(GD.Load<Texture2D>(path));
        if (_slides.Count == 0) return;
        _slide = Random.Shared.Next(_slides.Count);
        _under.Texture = _slides[_slide];
        _over.Modulate = new Color(1, 1, 1, 0);
    }

    /// <summary>Fades the next picture in over the one showing.</summary>
    private void NextSlide()
    {
        if (_slides.Count < 2) return;
        _slide = (_slide + 1) % _slides.Count;
        _over.Texture = _slides[_slide];
        _over.Modulate = new Color(1, 1, 1, 0);
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(_over, "modulate:a", 1.0, FadeSeconds).SetTrans(Tween.TransitionType.Sine);
        _fade.TweenCallback(Callable.From(() =>
        {
            _under.Texture = _over.Texture;
            _over.Modulate = new Color(1, 1, 1, 0);
        }));
    }

    private static Texture2D Shade()
    {
        var g = new Gradient();
        g.SetColor(0, new Color(0, 0, 0, 0.08f));
        g.SetColor(1, new Color(0.02f, 0.04f, 0.03f, 0.72f));
        g.AddPoint(0.5f, new Color(0, 0, 0, 0.16f));
        return new GradientTexture2D { Gradient = g, Width = 4, Height = 256, FillFrom = Vector2.Zero, FillTo = new Vector2(0, 1) };
    }

    private static StyleBoxFlat Card(float padH, float padV) => HomeLook.Card(padH, padV);

    private static StyleBoxFlat Pill() => HomeLook.Pill();

    /// <summary>A card for a part of the app: an icon in a tile and an arrow along the top, its name and what it's for at the bottom.</summary>
    private static ClickCard Feature(string title, string about, Glyph glyph, string tooltip, Action pressed)
    {
        var v = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", 6);
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var tile = new PanelContainer { CustomMinimumSize = new Vector2(66, 66), MouseFilter = MouseFilterEnum.Ignore };
        var tileBox = UiTheme.Box(new Color(UiTheme.Accent, 0.1f), 14, 1, 0);
        tileBox.BorderColor = new Color(UiTheme.Accent, 0.28f);
        tile.AddThemeStyleboxOverride("panel", tileBox);
        tile.AddChild(new GlyphIcon(glyph, 15, UiTheme.Accent, 2.4f));
        head.AddChild(tile);
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        head.AddChild(new GlyphIcon(Glyph.Arrow, 9, UiTheme.Muted, 2) { SizeFlagsVertical = SizeFlags.ShrinkBegin });
        v.AddChild(head);
        v.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        v.AddChild(UiTheme.Text(title, 30, UiTheme.Ink, bold: true));
        var note = UiTheme.Text(about, 17, UiTheme.Muted);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(note);
        var card = new ClickCard(v, Card(0, 0), 26, 24, tooltip) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.Button.Pressed += pressed;
        return card;
    }
}
