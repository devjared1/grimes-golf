using Godot;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Monitors;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// The settings screen, over everything and in the home screen's look (cards in two columns, Save at the bottom right): the home player, players (1-4: name and handedness), house rules (with the gimme
/// circle, auto-aligned putts and auto-putting), the "Ready" chime, the launch monitor,
/// text size, full screen and graphics quality, and the camera's hole flyover and landing zoom. Works with a mouse, the keyboard or a gamepad (arrows /
/// D-pad move between fields, Enter / A presses; Esc / B closes without saving). Nothing changes until it's saved.
/// </summary>
public partial class SettingsPanel : Control
{
    /// <summary>Saved: the new settings, and whether to start a new round with them now.</summary>
    public event Action<AppSettings, bool>? Applied;
    /// <summary>Edit the home player (their panel opens over this one, and saves by itself).</summary>
    public event Action? HomePressed;

    private AppSettings _current = AppSettings.Defaults;
    private Label _home = null!;
    private Button _editHome = null!;
    private PlayerListEditor _players = null!;
    private GuestListEditor _guests = null!;
    private Button _save = null!, _saveNewRound = null!;
    private SpinBox _mulligans = null!;
    private CheckBox _doublePar = null!, _autoConnect = null!, _openConnect = null!, _fullScreen = null!, _flyover = null!, _soundEffects = null!, _checkForUpdates = null!,
                     _autoAlign = null!, _autoPutt = null!, _readySound = null!, _tournamentDay = null!;
    private CheckBox _frameRate = null!;
    private OptionButton _textSize = null!, _graphics = null!, _gimme = null!, _monitorType = null!;
    private LineEdit _monitorName = null!;
    private Label _roundNote = null!;

    public override void _Ready()
    {
        Visible = false;
        HomeLook.AddBackdrop(this);   // over everything: nothing behind it is clickable
        var page = HomeLook.AddPage(this, 24);
        page.AddChild(new TopBar { SettingsEnabled = false });
        page.AddChild(HomeLook.Header("Settings", "Players, house rules, the launch monitor, display and sound. Nothing changes until you save.",
            "Close without saving  [Esc, gamepad B]", Close, out _));

        // Two columns of cards (one when the text is too big for two); scrolls, and follows the focus for a gamepad.
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, SizeFlagsVertical = SizeFlags.ExpandFill };
        page.AddChild(_scroll);
        _columns = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _columns.AddThemeConstantOverride("h_separation", 28);
        _columns.AddThemeConstantOverride("v_separation", 24);
        var inset = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        inset.AddThemeConstantOverride("margin_right", 16);   // (room for the scroll bar)
        inset.AddChild(_columns);
        _scroll.AddChild(inset);
        _scroll.Resized += FitColumns;
        VBoxContainer Column()
        {
            var c = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkBegin };
            c.AddThemeConstantOverride("separation", 24);
            _columns.AddChild(c);
            return c;
        }
        var left = Column();
        var right = Column();

        // Home player
        left.AddChild(HomeLook.Section("Home player", "Loaded every time the app starts, with their club distances", out var v));
        _editHome = new Button { CustomMinimumSize = new Vector2(120, 44) };
        _editHome.AddThemeFontSizeOverride("font_size", 16);
        _editHome.Pressed += () => HomePressed?.Invoke();
        var homeRow = Row("", _editHome);
        _home = (Label)homeRow.GetChild(0);
        _home.AddThemeFontOverride("font", UiTheme.Bold);
        v.AddChild(homeRow);

        // Players
        left.AddChild(HomeLook.Section("Players this session", "In teeing order for the first hole", out v));
        _players = new PlayerListEditor();
        _players.SaveGuest += g =>
        {
            if (_current.NeedsHomePlayer || !g.Name.Equals(_current.Home!.Name, StringComparison.OrdinalIgnoreCase)) _guests.AddOrUpdate(g);
        };
        v.AddChild(_players);

        // Saved guests
        left.AddChild(HomeLook.Section("Saved guests", "Kept after the app closes: name and hand", out v));
        _guests = new GuestListEditor();
        _guests.Changed += UpdateSavedPlayers;
        v.AddChild(_guests);

        // House rules
        right.AddChild(HomeLook.Section("House rules", "The game, holes, wind, weather and course conditions are picked for each round, under Game Setup on New Round.", out v));
        _mulligans = new SpinBox { MinValue = 0, MaxValue = 9, Step = 1, CustomMinimumSize = new Vector2(120, 0) };
        v.AddChild(Row("Mulligans per player, per round", _mulligans));
        _gimme = new OptionButton { CustomMinimumSize = new Vector2(120, 0),
                                    TooltipText = "A circle drawn round the hole: putts that finish inside it are tapped in for one more stroke" };
        foreach (int feet in HouseRules.GimmeFeetChoices) _gimme.AddItem($"{feet} ft");
        v.AddChild(Row("Gimme circle (radius around the hole)", _gimme));
        _doublePar = Check("Pick up at double par (a hole never costs more than twice its par)");
        v.AddChild(_doublePar);
        _autoAlign = Check("Auto-align putts (aim along the read, allowing for the break; off: aim at the hole)");
        v.AddChild(_autoAlign);
        _autoPutt = Check(AutoPuttText,
                          "Each putt is read and struck as a good club golfer would, over the real slopes: close ones go in, long ones usually take two, " +
                          "and now and then one drops or takes three. No gimme circle is used. Always on for a launch monitor that can't read putts (a Garmin R10).");
        // The gimme circle and the putting aim are for players who putt.
        _autoPutt.Toggled += on => { _gimme.Disabled = on; _autoAlign.Disabled = on; };
        v.AddChild(_autoPutt);

        // Launch monitor
        right.AddChild(HomeLook.Section("Launch monitor", null, out v));
        _autoConnect = Check("Connect automatically (to the last monitor used, or the first one found)");
        v.AddChild(_autoConnect);
        _monitorType = new OptionButton { CustomMinimumSize = new Vector2(240, 0), TooltipText = "Which launch monitors to look for" };
        foreach (var t in new[] { LaunchMonitorType.Auto, LaunchMonitorType.Square, LaunchMonitorType.GarminR10 })   // in LaunchMonitorType order
            _monitorType.AddItem(t == LaunchMonitorType.Auto ? "Auto (any supported)" : MonitorIdentity.Label(t));
        v.AddChild(Row("Launch monitor", _monitorType));
        _monitorName = new LineEdit
        {
            CustomMinimumSize = new Vector2(240, 0), PlaceholderText = "Any", MaxLength = 40,
            TooltipText = "Only connect to the monitor advertising exactly this name (as shown under Devices nearby), when there are several",
        };
        _monitorName.AddThemeFontSizeOverride("font_size", 16);
        v.AddChild(Row("Device name (optional)", _monitorName));
        _openConnect = Check("Accept shots from GSPro connector apps (for a Garmin R10, Rapsodo MLM2PRO and other monitors)",
            "Listens where GSPro would (port 921 on this PC), so a monitor's GSPro connector sends its shots here.\n" +
            "Close GSPro first: only one app can use the port.");
        v.AddChild(_openConnect);

        // Display
        right.AddChild(HomeLook.Section("Display", null, out v));
        _textSize = new OptionButton { CustomMinimumSize = new Vector2(180, 0) };
        _textSize.AddItem("Small");   // in TextSize order
        _textSize.AddItem("Normal");
        _textSize.AddItem("Large");
        _textSize.AddItem("Extra large");
        v.AddChild(Row("Text size (bigger for the mat or a projector)", _textSize));
        _graphics = new OptionButton { CustomMinimumSize = new Vector2(180, 0),
                                       TooltipText = "Lower it if the ball flight stutters; Ultra wants a fast graphics card" };
        _graphics.AddItem("Low");   // in GraphicsQuality order
        _graphics.AddItem("Medium");
        _graphics.AddItem("High");
        _graphics.AddItem("Ultra");
        v.AddChild(Row("Graphics quality (shadows, lighting, smoothing)", _graphics));
        _fullScreen = Check("Full screen", "The app always opens full screen. Untick this to use a window until you close it.");
        v.AddChild(_fullScreen);
        _frameRate = Check("Show the frame rate", "In the top-left corner of the view, to find the graphics quality this device can keep up with");
        v.AddChild(_frameRate);

        // Camera and sound
        right.AddChild(HomeLook.Section("Camera and sound", null, out v));
        _flyover = Check("Fly down each hole before the first tee shot (Space skips it)");
        v.AddChild(_flyover);
        _soundEffects = Check("Sound effects (club, ball, cup and crowd)");
        v.AddChild(_soundEffects);
        _readySound = Check("\"Ready\" chime when the launch monitor sees a ball and is ready for the shot");
        v.AddChild(_readySound);
        _tournamentDay = Check("Tournament day: crowds in the grandstands and along the ropes, where a course has them",
            "They cheer, groan and boo the shots that finish near them. Their figures aren't drawn on the Low graphics setting.");
        v.AddChild(_tournamentDay);

        // Updates
        right.AddChild(HomeLook.Section("Updates", null, out v));
        _checkForUpdates = Check("Tell me when there's a new version (checks GitHub when the app starts)");
        v.AddChild(_checkForUpdates);

        // ---- the bottom: a note while a round is being played; Cancel and the two saves at the right
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 14);
        _roundNote = UiTheme.Text("A round is in progress: player and rule changes apply from the next round.", 16, UiTheme.Muted);
        _roundNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _roundNote.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _roundNote.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        buttons.AddChild(_roundNote);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });   // (the buttons stay at the right without the note)
        var cancel = new Button { Text = "Cancel", ThemeTypeVariation = "FlatButton", CustomMinimumSize = new Vector2(120, 56), TooltipText = "Close without saving  [Esc, gamepad B]" };
        cancel.AddThemeFontSizeOverride("font_size", 18);
        cancel.Pressed += Close;
        buttons.AddChild(cancel);
        _saveNewRound = PillButton.Quiet("Save and start a new round");
        _saveNewRound.Pressed += () => Apply(newRound: true);
        buttons.AddChild(_saveNewRound);
        _save = PillButton.Primary("Save");
        _save.CustomMinimumSize = new Vector2(170, 56);
        _save.Pressed += () => Apply(newRound: false);
        buttons.AddChild(_save);
        page.AddChild(buttons);
    }

    private ScrollContainer _scroll = null!;
    private GridContainer _columns = null!;

    /// <summary>Two columns of cards when each has room (normal text on a wide screen), one otherwise.</summary>
    private void FitColumns()
    {
        int columns = _scroll.Size.X >= 1150 ? 2 : 1;
        if (_columns.Columns != columns) _columns.Columns = columns;
    }

    private static HBoxContainer Row(string label, Control field)
    {
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", 16);
        var l = UiTheme.Text(label, 16, UiTheme.Ink);
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        h.AddChild(l);
        field.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (field is Button or SpinBox) field.AddThemeFontSizeOverride("font_size", 16);
        h.AddChild(field);
        return h;
    }

    /// <summary>A tick box whose words wrap to the card's width.</summary>
    private static CheckBox Check(string text, string tooltip = "")
    {
        var c = new CheckBox { Text = text, TooltipText = tooltip, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        c.AddThemeFontSizeOverride("font_size", 16);
        return c;
    }

    private const string AutoPuttText = "Auto-putting (nobody putts: the game putts out once the ball is on the green)";
    /// <summary>The connected launch monitor can't read putts: auto-putting shows ticked and can't be changed (the saved rule is kept as it was).</summary>
    private bool _puttLocked;

    /// <summary>
    /// Shows the settings as they are now. <paramref name="monitorCantPutt"/>: the connected launch monitor can't
    /// read putts (a Garmin R10), so auto-putting is on and locked.
    /// </summary>
    public void Open(AppSettings current, bool roundInProgress, bool monitorCantPutt = false)
    {
        _puttLocked = monitorCantPutt;
        _guests.Load(current.Guests);
        RefreshHome(current);
        var r = current.Rules;
        _mulligans.Value = r.Mulligans;
        // The nearest of the circles offered.
        var circles = HouseRules.GimmeFeetChoices;
        _gimme.Selected = Array.IndexOf(circles, circles.MinBy(f => Math.Abs(f - r.GimmeFeet)));
        _doublePar.ButtonPressed = r.PickUpAtDoublePar;
        _autoAlign.ButtonPressed = r.AutoAlignPutts;
        _autoPutt.ButtonPressed = r.AutoPutt || _puttLocked;
        _autoPutt.Disabled = _puttLocked;
        _autoPutt.Text = _puttLocked ? "Auto-putting: on, because the connected launch monitor can't read putts" : AutoPuttText;
        _gimme.Disabled = _autoAlign.Disabled = _autoPutt.ButtonPressed;
        _autoConnect.ButtonPressed = current.AutoConnect;
        _monitorType.Selected = (int)current.MonitorType;
        _monitorName.Text = current.MonitorName ?? "";
        _openConnect.ButtonPressed = current.OpenConnect;
        _checkForUpdates.ButtonPressed = current.CheckForUpdates;
        _textSize.Selected = (int)current.TextSize;
        _fullScreen.ButtonPressed = current.FullScreen;
        _graphics.Selected = (int)current.Graphics;
        _frameRate.ButtonPressed = current.ShowFrameRate;
        _flyover.ButtonPressed = current.HoleFlyover;
        _soundEffects.ButtonPressed = current.SoundEffects;
        _readySound.ButtonPressed = current.ReadySound;
        _tournamentDay.ButtonPressed = current.TournamentDay;
        _roundNote.Visible = roundInProgress;
        _saveNewRound.Text = roundInProgress ? "Save and start a new round" : "Save and start a round";
        Visible = true;
        _save.GrabFocus();   // a gamepad can start straight away
    }

    /// <summary>Shows the home player and the players in <paramref name="current"/> (a change to the home player can rename one).</summary>
    public void RefreshHome(AppSettings current)
    {
        _current = current;
        _home.Text = current.NeedsHomePlayer ? "None saved yet" : HomePlayerPanel.Summary(current.Home!);
        _editHome.Text = current.NeedsHomePlayer ? "Set up…" : "Edit…";
        _players.NotSavable = current.Home?.Name;
        _players.Load(current.Golfers);
        UpdateSavedPlayers();
    }

    /// <summary>The pick list follows the guests as they're edited here, before they're saved.</summary>
    private void UpdateSavedPlayers() => _players.SetSavedPlayers(_current.WithGuests(_guests.Golfers).SavedPlayers);

    public void Close()
    {
        Visible = false;
        GetViewport().GuiReleaseFocus();
    }

    private void Apply(bool newRound)
    {
        var s = _current.WithGuests(_guests.Golfers) with
        {
            Players = _players.Golfers,
            HouseRules = new HouseRules((int)_mulligans.Value, HouseRules.GimmeFeetChoices[Math.Max(0, _gimme.Selected)] * Units.FeetToWorld,
                                        _doublePar.ButtonPressed, _autoAlign.ButtonPressed, _puttLocked ? _current.Rules.AutoPutt : _autoPutt.ButtonPressed),
            AutoConnect = _autoConnect.ButtonPressed,
            MonitorType = (LaunchMonitorType)Math.Max(0, _monitorType.Selected),
            MonitorName = string.IsNullOrWhiteSpace(_monitorName.Text) ? null : _monitorName.Text.Trim(),
            OpenConnect = _openConnect.ButtonPressed,
            CheckForUpdates = _checkForUpdates.ButtonPressed,
            TextSize = (TextSize)Math.Max(0, _textSize.Selected),
            FullScreen = _fullScreen.ButtonPressed,
            Graphics = (GraphicsQuality)Math.Max(0, _graphics.Selected),
            ShowFrameRate = _frameRate.ButtonPressed,
            HoleFlyover = _flyover.ButtonPressed,
            SoundEffects = _soundEffects.ButtonPressed,
            ReadySound = _readySound.ButtonPressed,
            TournamentDay = _tournamentDay.ButtonPressed,
        };
        Close();
        Applied?.Invoke(s, newRound);
    }
}
