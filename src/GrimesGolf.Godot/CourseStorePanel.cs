using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>How a course in the store stands on this PC.</summary>
/// <param name="Removable">It was downloaded (one that came with the app stays).</param>
public sealed record StoreRow(CatalogCourse Course, int? InstalledVersion, bool Removable);

/// <summary>Get More Courses, from New Game: the courses that can be downloaded, one at a time.</summary>
public partial class CourseStorePanel : Control
{
    public event Action<CatalogCourse>? DownloadPressed;
    public event Action<CatalogCourse>? RemovePressed;
    public event Action? CancelDownload;
    public event Action? Closed;
    public event Action? RetryPressed;

    private Label _status = null!;
    private VBoxContainer _rows = null!;
    private ProgressBar _progress = null!;
    private Button _close = null!, _retry = null!, _cancel = null!;
    private readonly List<Button> _rowButtons = new();
    private readonly List<(StoreRow Row, Control Box, Button Main)> _shown = new();
    private LineEdit _search = null!;
    private OptionButton _stateFilter = null!;
    private Label _noMatch = null!;
    private bool _busy;
    private Control _find = null!;

    public bool IsOpen => Visible;
    public bool Busy => _busy;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(UiTheme.Bar, 1), 16, 1, 24));
        panel.SetAnchorsPreset(LayoutPreset.Center);
        panel.GrowHorizontal = GrowDirection.Both;
        panel.GrowVertical = GrowDirection.Both;
        AddChild(panel);

        var v = new VBoxContainer { CustomMinimumSize = new Vector2(1000, 0) };
        v.AddThemeConstantOverride("separation", 12);
        panel.AddChild(v);
        v.AddChild(UiTheme.Text("Get More Courses", 24, UiTheme.Ink, bold: true));
        _status = UiTheme.Text("", 15, UiTheme.Muted);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(_status);
        _progress = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = true, Visible = false };
        v.AddChild(_progress);

        // Search and a state filter, as on the New Game list.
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
        _search.TextChanged += _ => FilterRows();
        find.AddChild(_search);
        _stateFilter = new OptionButton { CustomMinimumSize = new Vector2(190, 46), TooltipText = "Only the courses in one state", FitToLongestItem = true };
        _stateFilter.AddThemeFontSizeOverride("font_size", 16);
        foreach (var (state, bg) in new[] { ("normal", new Color(1, 1, 1, 0.07f)), ("hover", new Color(1, 1, 1, 0.12f)), ("pressed", new Color(1, 1, 1, 0.05f)) })
            _stateFilter.AddThemeStyleboxOverride(state, UiTheme.Box(bg, 23, 0, 6, 18));
        _stateFilter.ItemSelected += _ => FilterRows();
        find.AddChild(_stateFilter);
        _find = find;
        v.AddChild(find);

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, CustomMinimumSize = new Vector2(0, 380) };
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 8);
        _noMatch = UiTheme.Text("No courses match. Clear the search or pick All states.", 15, UiTheme.Muted);
        _noMatch.Visible = false;
        _rows.AddChild(_noMatch);
        scroll.AddChild(_rows);
        v.AddChild(scroll);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        _retry = new Button { Text = "Try Again", ThemeTypeVariation = "PrimaryButton", CustomMinimumSize = new Vector2(150, 48), Visible = false };
        _retry.Pressed += () => RetryPressed?.Invoke();
        buttons.AddChild(_retry);
        _cancel = new Button { Text = "Cancel Download", ThemeTypeVariation = "FlatButton", CustomMinimumSize = new Vector2(0, 48), Visible = false };
        _cancel.Pressed += () => CancelDownload?.Invoke();
        buttons.AddChild(_cancel);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _close = new Button { Text = "Done", ThemeTypeVariation = "FlatButton", CustomMinimumSize = new Vector2(120, 48), TooltipText = "Back to New Game  [Esc, gamepad B]" };
        _close.Pressed += Close;
        buttons.AddChild(_close);
        v.AddChild(buttons);
    }

    /// <summary>Opens it, waiting for the list (<see cref="ShowRows"/> or <see cref="ShowProblem"/>).</summary>
    public void Open()
    {
        Visible = true;
        _busy = false;
        _progress.Visible = false;
        _cancel.Visible = false;
        _retry.Visible = false;
        _close.Disabled = false;
        ClearRows();
        _search.Text = "";
        _stateFilter.Clear();
        _find.Visible = false;
        _status.Text = "Getting the list of courses…";
        _close.GrabFocus();
    }

    /// <summary>Closes it, unless a download is running (cancel that first: it's only one press).</summary>
    public void Close()
    {
        if (_busy) return;
        Visible = false;
        Closed?.Invoke();
    }

    public void ShowProblem(string text)
    {
        _status.Text = text;
        _retry.Visible = true;
        _retry.GrabFocus();
    }

    public void ShowRows(IReadOnlyList<StoreRow> rows, string? message = null)
    {
        _busy = false;
        _progress.Visible = false;
        _cancel.Visible = false;
        _retry.Visible = false;
        _close.Disabled = false;
        _status.Text = message ?? (rows.Count == 0 ? "There are no courses to download yet." : "Downloaded courses appear on the New Game list.");
        ClearRows();
        foreach (var row in rows)
        {
            var (box, main) = AddRow(row);
            _shown.Add((row, box, main));
        }
        RefreshStateFilter();
        FilterRows();
        // Typing in the search box keeps the keyboard; otherwise it goes to the first course that can be downloaded.
        if (!_search.HasFocus()) (_shown.Where(r => r.Box.Visible && !r.Main.Disabled).Select(r => r.Main).FirstOrDefault() ?? _close).GrabFocus();
    }

    /// <summary>Types this in the search box (it stays as the list arrives).</summary>
    public void Search(string text)
    {
        _search.Text = text;
        FilterRows();
    }

    /// <summary>The states the courses are in, for the filter (it keeps the one picked, if it's still there).</summary>
    private void RefreshStateFilter()
    {
        string? picked = _stateFilter.Selected > 0 ? _stateFilter.GetItemText(_stateFilter.Selected) : null;
        _stateFilter.Clear();
        _stateFilter.AddItem("All states");
        var states = CoursePlace.States(_shown.Select(r => r.Row.Course.Place));
        foreach (var state in states) _stateFilter.AddItem(state);
        int keep = picked == null ? -1 : states.FindIndex(s => string.Equals(s, picked, StringComparison.OrdinalIgnoreCase));
        _stateFilter.Select(keep + 1);
        _stateFilter.Visible = states.Count > 0;
        _find.Visible = _shown.Count > 0;
    }

    /// <summary>Shows the courses in the state picked whose name, town or state has every word typed in the search box.</summary>
    private void FilterRows()
    {
        string? state = _stateFilter.Selected > 0 ? _stateFilter.GetItemText(_stateFilter.Selected) : null;
        int shown = 0;
        foreach (var (row, box, _) in _shown)
        {
            box.Visible = CoursePlace.Matches(row.Course.Title, row.Course.Place, state, _search.Text);
            if (box.Visible) shown++;
        }
        _noMatch.Visible = _shown.Count > 0 && shown == 0;
    }

    /// <summary>A download is running: everything but canceling it waits.</summary>
    public void ShowDownloading(string title)
    {
        _busy = true;
        _status.Text = $"Downloading {title}…";
        _progress.Value = 0;
        _progress.Visible = true;
        _cancel.Visible = true;
        _close.Disabled = true;
        _retry.Visible = false;
        foreach (var b in _rowButtons) b.Disabled = true;
        _cancel.GrabFocus();
    }

    public void SetProgress(double fraction)
    {
        _progress.Value = fraction;
        // Past the download it's unpacked and checked, which takes a few seconds with nothing to show for it.
        if (fraction >= 1) _status.Text = "Checking the course…";
    }

    private (Control Box, Button Main) AddRow(StoreRow row)
    {
        var c = row.Course;
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Card, 10, 1, 12));
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", 10);
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 2);
        // (Cut short if it's too long, so the panel stays one width as the list is filtered.)
        var title = UiTheme.Text(c.Title, 19, UiTheme.Ink, bold: true);
        title.ClipText = true;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        text.AddChild(title);
        text.AddChild(UiTheme.Text($"{c.Holes} holes  ·  Par {c.Par}  ·  {c.Yards:#,0} yd  ·  {c.Bytes / 1e6:0.#} MB", 14, UiTheme.Accent));
        if (c.Description.Length > 0)
        {
            var about = UiTheme.Text(c.Description, 14, UiTheme.Muted);
            about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.AddChild(about);
        }
        h.AddChild(text);

        bool installed = row.InstalledVersion >= c.Version;
        var main = new Button
        {
            Text = installed ? "Installed" : row.InstalledVersion != null ? "Update" : "Download",
            ThemeTypeVariation = installed ? "FlatButton" : "PrimaryButton",
            Disabled = installed,
            CustomMinimumSize = new Vector2(130, 44),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        main.Pressed += () => DownloadPressed?.Invoke(c);
        h.AddChild(main);
        _rowButtons.Add(main);
        if (row.Removable)
        {
            var remove = new Button { Text = "Remove", ThemeTypeVariation = "FlatButton", CustomMinimumSize = new Vector2(0, 44), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            remove.Pressed += () => RemovePressed?.Invoke(c);
            h.AddChild(remove);
            _rowButtons.Add(remove);
        }
        box.AddChild(h);
        _rows.AddChild(box);
        return (box, main);
    }

    private void ClearRows()
    {
        foreach (var c in _rows.GetChildren()) { if (c == _noMatch) continue; _rows.RemoveChild(c); c.QueueFree(); }
        _noMatch.Visible = false;
        _rowButtons.Clear();
        _shown.Clear();
    }
}
