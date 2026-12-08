using Godot;

namespace GrimesGolf.Game;

/// <summary>
/// A course in New Round's grid: its name, where it is, its description and its holes, par and length. The whole tile is
/// one toggle <see cref="Button"/> (in the grid's group); the one picked gets a green border.
/// </summary>
public partial class CourseTile : PanelContainer
{
    /// <summary>Lies over the tile: it takes the clicks, the focus and the gamepad.</summary>
    public Button Button { get; }
    private readonly Label _stats;

    public CourseTile(CourseCard card, ButtonGroup group)
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var v = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", 4);
        // (The padding is the content's, not the panel's, so the button over it covers the whole tile.)
        AddChild(UiTheme.Pad(v, 16, 14, mouse: false));

        var name = UiTheme.Text(card.Course, 18, UiTheme.Ink, bold: true);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        name.MaxLinesVisible = 2;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        v.AddChild(name);
        if (card.Place != null) v.AddChild(Line(card.Place, 14, UiTheme.Muted));
        if (card.Description.Length > 0)
        {
            var about = UiTheme.Text(card.Description, 13, UiTheme.Muted);
            about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            about.MaxLinesVisible = 3;
            about.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            v.AddChild(about);
        }
        // (The stats sit at the bottom, level across a row of tiles.)
        v.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _stats = Line("", 14, UiTheme.Accent, bold: true);
        v.AddChild(_stats);

        Button = new Button { ToggleMode = true, ButtonGroup = group, TooltipText = card.Description.Length > 0 ? $"{card.Name}\n{card.Description}" : card.Name };
        var clear = UiTheme.Box(new Color(1, 1, 1, 0), Radius, 0, 0);
        Button.AddThemeStyleboxOverride("normal", clear);
        Button.AddThemeStyleboxOverride("pressed", clear);
        Button.AddThemeStyleboxOverride("disabled", clear);
        Button.AddThemeStyleboxOverride("hover", UiTheme.Box(new Color(1, 1, 1, 0.04f), Radius, 0, 0));
        Button.AddThemeStyleboxOverride("hover_pressed", UiTheme.Box(new Color(1, 1, 1, 0.04f), Radius, 0, 0));
        var focus = UiTheme.Box(new Color(1, 1, 1, 0), Radius, 2, 0);
        focus.BorderColor = new Color(1, 1, 1, 0.7f);
        Button.AddThemeStyleboxOverride("focus", focus);
        Button.Toggled += Look;
        AddChild(Button);
        Look(false);
    }

    /// <summary>"18 holes  ·  Par 72  ·  6,412 yd" (empty until it's known).</summary>
    public void SetStats(string stats) => _stats.Text = stats;

    private const int Radius = 14;

    /// <summary>A little lighter than the card it's on; the one picked tinted green with a green border.</summary>
    private void Look(bool picked)
    {
        var box = UiTheme.Box(picked ? new Color(0.1f, 0.22f, 0.15f) : HomeLook.CardColor.Lightened(0.04f), Radius, 2, 0);
        box.BorderColor = picked ? UiTheme.Accent : new Color(1, 1, 1, 0.06f);
        AddThemeStyleboxOverride("panel", box);
    }

    /// <summary>One line that's cut short with "…" rather than widening the tile.</summary>
    private static Label Line(string text, int size, Color color, bool bold = false)
    {
        var l = UiTheme.Text(text, size, color, bold);
        l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }
}
