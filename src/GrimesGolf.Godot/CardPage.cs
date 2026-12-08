using Godot;

namespace GrimesGolf.Game;

/// <summary>
/// A page of the main menu with a few big choices, in the home screen's look (Practice, Games): the top bar, Back and the
/// title, and the choices as large cards in a row filling the rest.
/// </summary>
public partial class CardPage : Control
{
    public event Action? BackPressed;

    private readonly HBoxContainer _cards;
    private ClickCard? _first;

    public CardPage(string title, string subtitle)
    {
        HomeLook.AddBackdrop(this);
        var page = HomeLook.AddPage(this, 26);
        page.AddChild(new TopBar());
        page.AddChild(HomeLook.Header(title, subtitle, "Back to the menu  [Esc, gamepad B]", () => BackPressed?.Invoke(), out _));
        _cards = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _cards.AddThemeConstantOverride("separation", 28);
        page.AddChild(_cards);
    }

    /// <summary>Adds a choice (see <see cref="HomeLook.BigCard"/>); the first one that can be picked has the focus when the page opens.</summary>
    public ClickCard AddCard(string title, string about, Glyph glyph, string tooltip, Action? pressed, string? badge = null)
    {
        var card = HomeLook.BigCard(title, about, glyph, tooltip, pressed, badge);
        _cards.AddChild(card);
        if (_first == null && !card.Disabled) _first = card;
        return card;
    }

    public void FocusFirst() => _first?.Button.GrabFocus();
}
