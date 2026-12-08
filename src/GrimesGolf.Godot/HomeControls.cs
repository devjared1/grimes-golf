using Godot;

namespace GrimesGolf.Game;

/// <summary>
/// The look of the home screen, shared by the pages it leads to (Practice, Games, Settings, History): a near-black green
/// background, rounded dark cards with a faint border, pills, and a header with a round Back button and the page's title.
/// </summary>
public static class HomeLook
{
    public static readonly Color Background = new(0.043f, 0.063f, 0.058f);
    public static readonly Color CardColor = new(0.07f, 0.1f, 0.092f);
    public static readonly Color CardBorder = new(1, 1, 1, 0.08f);
    /// <summary>Text on the green and amber buttons.</summary>
    public static readonly Color DarkInk = new(0.03f, 0.08f, 0.05f);

    public static StyleBoxFlat Card(float padH, float padV)
    {
        var box = UiTheme.Box(CardColor, 18, 1, padV, padH);
        box.BorderColor = CardBorder;
        return box;
    }

    public static StyleBoxFlat Pill()
    {
        var box = UiTheme.Box(CardColor, 40, 1, 0);
        box.BorderColor = new Color(1, 1, 1, 0.1f);
        return box;
    }

    /// <summary>The page's background, filling it (and taking the clicks, so nothing behind it can be clicked).</summary>
    public static void AddBackdrop(Control page)
    {
        page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        page.MouseFilter = Control.MouseFilterEnum.Stop;
        var bg = new ColorRect { Color = Background, MouseFilter = Control.MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        page.AddChild(bg);
    }

    /// <summary>The home screen's margins round a page (so the top bar stays put from page to page), with a column in them for its header, body and footer.</summary>
    public static VBoxContainer AddPage(Control page, int separation = 26)
    {
        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var (side, px) in new[] { ("margin_left", 64), ("margin_right", 56), ("margin_top", 22), ("margin_bottom", 26) })
            margin.AddThemeConstantOverride(side, px);
        page.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", separation);
        margin.AddChild(column);
        return column;
    }

    /// <summary>
    /// A page's header: a round Back button, the title with a line under it, then room on the right (add to the returned
    /// row). <paramref name="back"/> is the Back button, for the focus.
    /// </summary>
    public static HBoxContainer Header(string title, string subtitle, string backTooltip, Action backPressed, out ClickCard back)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 22);
        back = new ClickCard(new GlyphIcon(Glyph.Back, 10, UiTheme.Ink, 2.6f), Pill(), 19, 19, backTooltip) { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        back.Button.Pressed += backPressed;
        row.AddChild(back);
        var words = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        words.AddThemeConstantOverride("separation", 0);
        words.AddChild(UiTheme.Text(title, 36, UiTheme.Ink, bold: true));
        var note = UiTheme.Text(subtitle, 17, UiTheme.Muted);
        note.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        words.AddChild(note);
        row.AddChild(words);
        return row;
    }

    /// <summary>A card of a page with a title (and a line under it), and <paramref name="body"/> for what goes in it.</summary>
    public static PanelContainer Section(string title, string? note, out VBoxContainer body)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", Card(28, 24));
        body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 12);
        card.AddChild(body);
        var head = new VBoxContainer();
        head.AddThemeConstantOverride("separation", 2);
        head.AddChild(UiTheme.Text(title, 22, UiTheme.Ink, bold: true));
        if (note != null)
        {
            var l = UiTheme.Text(note, 15, UiTheme.Muted);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            head.AddChild(l);
        }
        body.AddChild(head);
        return card;
    }

    /// <summary>
    /// A large card for a page's choices (Practice, Games): its picture big in a tinted panel at the top, then its name with
    /// an arrow, and what it's for. With a <paramref name="badge"/> ("Coming soon") it's dimmed and can't be picked.
    /// </summary>
    public static ClickCard BigCard(string title, string about, Glyph glyph, string tooltip, Action? pressed, string? badge = null)
    {
        var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", 8);
        var art = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 150), MouseFilter = Control.MouseFilterEnum.Ignore };
        var artBox = UiTheme.Box(new Color(UiTheme.Accent, 0.07f), 14, 1, 0);
        artBox.BorderColor = new Color(UiTheme.Accent, 0.16f);
        art.AddThemeStyleboxOverride("panel", artBox);
        art.AddChild(new GlyphIcon(glyph, 80, UiTheme.Accent, 4.5f));
        if (badge != null)
        {
            var tag = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin, MouseFilter = Control.MouseFilterEnum.Ignore };
            var tagBox = UiTheme.Box(new Color(UiTheme.Warn, 0.16f), 14, 1, 5, 14);
            tagBox.BorderColor = new Color(UiTheme.Warn, 0.5f);
            tag.AddThemeStyleboxOverride("panel", tagBox);
            tag.AddChild(UiTheme.Text(badge.ToUpperInvariant(), 13, UiTheme.Warn, bold: true));
            art.AddChild(UiTheme.Pad(tag, 14, 14, mouse: false));
        }
        v.AddChild(art);
        v.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8), MouseFilter = Control.MouseFilterEnum.Ignore });
        var head = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var name = UiTheme.Text(title, 30, UiTheme.Ink, bold: true);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(name);
        if (badge == null) head.AddChild(new GlyphIcon(Glyph.Arrow, 10, UiTheme.Muted, 2.2f) { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        v.AddChild(head);
        var note = UiTheme.Text(about, 17, UiTheme.Muted);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        note.CustomMinimumSize = new Vector2(0, 64);   // (two lines, so the cards in a row line up)
        v.AddChild(note);
        var card = new ClickCard(v, Card(0, 0), 22, 22, tooltip) { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        if (pressed != null) card.Button.Pressed += pressed;
        if (badge != null) card.Disabled = true;
        return card;
    }
}

/// <summary>
/// A card that is one button: any content, on a rounded panel that lightens on hover and focus. A see-through
/// <see cref="Button"/> lies over the content and takes the clicks, the focus and the gamepad. When the button is a toggle
/// (a list item) the card is tinted green while it's pressed.
/// </summary>
public partial class ClickCard : PanelContainer
{
    public Button Button { get; }
    public Control Content { get; }
    private StyleBoxFlat _look = null!, _lit = null!, _picked = null!;
    private readonly Control _pad;
    private bool _hovered, _focused;

    /// <param name="look">The panel (its content margins are ignored: the padding is <paramref name="padH"/> and <paramref name="padV"/>).</param>
    public ClickCard(Control content, StyleBoxFlat look, int padH, int padV, string tooltip = "")
    {
        Content = content;
        Looks(look);
        // (The padding is the content's, not the panel's, so the button over it covers the whole card.)
        _pad = UiTheme.Pad(content, padH, padV, mouse: false);
        AddChild(_pad);

        Button = new Button { TooltipText = tooltip };
        int radius = look.CornerRadiusTopLeft;
        var clear = UiTheme.Box(new Color(1, 1, 1, 0), radius, 0, 0);
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) Button.AddThemeStyleboxOverride(state, clear);
        var focus = UiTheme.Box(new Color(1, 1, 1, 0), radius, 2, 0);
        focus.BorderColor = new Color(UiTheme.Accent, 0.75f);
        Button.AddThemeStyleboxOverride("focus", focus);
        Button.MouseEntered += () => { _hovered = true; Restyle(); };
        Button.MouseExited += () => { _hovered = false; Restyle(); };
        Button.FocusEntered += () => { _focused = true; Restyle(); };
        Button.FocusExited += () => { _focused = false; Restyle(); };
        Button.Toggled += _ => Restyle();
        AddChild(Button);
        Restyle();
    }

    /// <summary>A new panel (the same shape: the button's corners aren't changed), lit and picked as the first one.</summary>
    public void SetLook(StyleBoxFlat look)
    {
        Looks(look);
        Restyle();
    }

    private void Looks(StyleBoxFlat look)
    {
        _look = look;
        _look.SetContentMarginAll(0);
        _lit = (StyleBoxFlat)look.Duplicate();
        _lit.BgColor = look.BgColor.A < 0.05f ? new Color(1, 1, 1, 0.05f) : look.BgColor.Lightened(0.07f);
        _lit.BorderColor = new Color(look.BorderColor, Math.Min(1, look.BorderColor.A * 2.2f));
        _picked = (StyleBoxFlat)look.Duplicate();
        _picked.BgColor = new Color(UiTheme.Accent, 0.13f);
        _picked.BorderColor = new Color(UiTheme.Accent, 0.6f);
        _picked.SetBorderWidthAll(Math.Max(1, look.BorderWidthTop));
    }

    /// <summary>Off: dimmed, and it can't be clicked or reached with the keyboard or gamepad.</summary>
    public bool Disabled
    {
        get => Button.Disabled;
        set
        {
            Button.Disabled = value;
            Button.FocusMode = value ? FocusModeEnum.None : FocusModeEnum.All;
            _pad.Modulate = new Color(1, 1, 1, value ? 0.5f : 1);
            Restyle();
        }
    }

    private void Restyle() => AddThemeStyleboxOverride("panel",
        Button.ToggleMode && Button.ButtonPressed ? _picked : !Button.Disabled && (_hovered || _focused) ? _lit : _look);
}

/// <summary>One of <see cref="Glyphs"/>, drawn centered in the control.</summary>
public partial class GlyphIcon : Control
{
    private readonly Glyph _glyph;
    private readonly float _half, _width;
    private Color _color;

    /// <param name="half">Half the icon's size.</param>
    public GlyphIcon(Glyph glyph, float half, Color color, float width = 2.2f)
    {
        _glyph = glyph;
        _half = half;
        _color = color;
        _width = width;
        CustomMinimumSize = new Vector2(half * 2 + width * 2, half * 2 + width * 2);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public Color Color
    {
        get => _color;
        set { _color = value; QueueRedraw(); }
    }

    public override void _Draw() => Glyphs.Draw(this, _glyph, Size / 2, _half, _color, _width);
}

/// <summary>A rounded button in one color, with an optional icon before its label (the home screen's New Round and Connect).</summary>
public partial class PillButton : Button
{
    private readonly Glyph? _glyph;
    private readonly Color _ink;

    public PillButton(string text, Color fill, Color hover, Color pressed, Color ink, int height, int fontSize, Glyph? glyph = null, string tooltip = "")
    {
        _glyph = glyph;
        _ink = ink;
        Text = text;
        TooltipText = tooltip;
        CustomMinimumSize = new Vector2(0, height);
        AddThemeFontSizeOverride("font_size", fontSize);
        AddThemeFontOverride("font", UiTheme.Bold);
        StyleBoxFlat Look(Color bg)
        {
            var box = UiTheme.Box(bg, height / 2, 0, 0);
            box.ContentMarginLeft = glyph == null ? height * 0.5f : height * 0.95f;
            box.ContentMarginRight = height * 0.5f;
            return box;
        }
        AddThemeStyleboxOverride("normal", Look(fill));
        AddThemeStyleboxOverride("hover", Look(hover));
        AddThemeStyleboxOverride("pressed", Look(pressed));
        AddThemeStyleboxOverride("hover_pressed", Look(pressed));
        AddThemeStyleboxOverride("disabled", Look(new Color(fill, fill.A * 0.45f)));
        var focus = Look(new Color(0, 0, 0, 0));
        focus.SetBorderWidthAll(3);
        focus.BorderColor = new Color(1, 1, 1, 0.85f);
        focus.ExpandMarginLeft = focus.ExpandMarginRight = focus.ExpandMarginTop = focus.ExpandMarginBottom = 3;
        AddThemeStyleboxOverride("focus", focus);
        foreach (var name in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" })
            AddThemeColorOverride(name, ink);
        AddThemeColorOverride("font_disabled_color", new Color(ink, 0.5f));
    }

    /// <summary>A green pill (Save, Start).</summary>
    public static PillButton Primary(string text, int height = 56, int fontSize = 19, Glyph? glyph = null, string tooltip = "") =>
        new(text, UiTheme.Accent, UiTheme.AccentHover, UiTheme.AccentPressed, HomeLook.DarkInk, height, fontSize, glyph, tooltip);

    /// <summary>A quiet see-through pill beside a <see cref="Primary"/> one.</summary>
    public static PillButton Quiet(string text, int height = 56, int fontSize = 18, string tooltip = "") =>
        new(text, new Color(1, 1, 1, 0.07f), new Color(1, 1, 1, 0.13f), new Color(1, 1, 1, 0.04f), UiTheme.Ink, height, fontSize, null, tooltip);

    public override void _Draw()
    {
        if (_glyph is { } glyph) Glyphs.Draw(this, glyph, new Vector2(Size.Y * 0.52f, Size.Y / 2), Size.Y * 0.15f, _ink, Math.Max(2.2f, Size.Y * 0.032f));
    }
}
