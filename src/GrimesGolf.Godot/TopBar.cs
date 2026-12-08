using Godot;

namespace GrimesGolf.Game;

/// <summary>
/// The bar along the top of every menu page (the home screen, Practice, Games, New Round, a game's setup, Settings and
/// History): the logo on the left; on the right the launch monitor's status (amber until one is connected, then green;
/// it opens the monitor drawer), the home player (opens their panel) and Settings.
/// <para>
/// Each page has its own bar, but they all show the same thing: the state is set once, for every bar
/// (<see cref="SetPlayer"/>, <see cref="SetMonitorStatus"/>, ...), and a press on any of them raises the one static event.
/// </para>
/// </summary>
public partial class TopBar : HBoxContainer
{
    public static event Action? MonitorPressed, PlayerPressed, SettingsPressed;

    private static readonly List<TopBar> Bars = new();
    private static string? _playerName;
    private static string _status = "Not connected";
    private static Color _statusColor = UiTheme.Muted;
    private static string? _monitorName;
    private static bool _connected;

    private readonly ClickCard _monitor, _settings;
    private readonly PanelContainer _dot;
    private readonly ColorRect _divider;
    private readonly Label _monitorLabel, _statusLabel, _action, _player, _initial;

    public TopBar()
    {
        AddThemeConstantOverride("separation", 14);
        if (Brand.Logo is { } logo)
        {
            var logoRect = Brand.LogoRect(logo, new Vector2(330, 84), TextureRect.StretchModeEnum.KeepAspect);
            logoRect.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            logoRect.TooltipText = Hud.Version;
            AddChild(logoRect);
        }
        else AddChild(UiTheme.Text($"{Brand.Name.ToUpperInvariant()} SIMULATOR", 34, UiTheme.Accent, bold: true));
        AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        // The launch monitor: as wide as what it says.
        var m = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, 44) };
        m.AddThemeConstantOverride("separation", 10);
        _dot = new PanelContainer { CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        m.AddChild(_dot);
        _monitorLabel = Centered(UiTheme.Text("", 16, UiTheme.Muted));
        m.AddChild(_monitorLabel);
        _statusLabel = Centered(UiTheme.Text("", 17, UiTheme.Ink, bold: true));
        m.AddChild(_statusLabel);
        _divider = new ColorRect { Color = new Color(1, 1, 1, 0.16f), CustomMinimumSize = new Vector2(1, 22), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        m.AddChild(_divider);
        _action = Centered(UiTheme.Text("Connect", 17, UiTheme.Warn, bold: true));
        m.AddChild(_action);
        _monitor = new ClickCard(m, HomeLook.Pill(), 20, 8, "Launch monitor: devices, connect / disconnect, battery, log  [L]") { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _monitor.Button.Pressed += () => MonitorPressed?.Invoke();
        AddChild(_monitor);

        // The home player.
        var who = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        who.AddThemeConstantOverride("separation", 12);
        var avatar = new PanelContainer { CustomMinimumSize = new Vector2(44, 44), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        avatar.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Accent, 22, 0, 0));
        _initial = UiTheme.Text("", 20, HomeLook.DarkInk, bold: true);
        _initial.HorizontalAlignment = HorizontalAlignment.Center;
        _initial.VerticalAlignment = VerticalAlignment.Center;
        avatar.AddChild(_initial);
        who.AddChild(avatar);
        _player = Centered(UiTheme.Text("", 18, UiTheme.Ink, bold: true));
        who.AddChild(_player);
        who.AddChild(new GlyphIcon(Glyph.ChevronDown, 6, UiTheme.Muted, 2) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var playerPill = new ClickCard(who, HomeLook.Pill(), 10, 8, "Your player: name, hand and club distances") { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        playerPill.Button.Pressed += () => PlayerPressed?.Invoke();
        AddChild(playerPill);

        _settings = new ClickCard(new GlyphIcon(Glyph.Sliders, 11, UiTheme.Ink, 2.2f), HomeLook.Pill(), 15, 15, "Settings: players, house rules, launch monitor, text size")
            { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _settings.Button.Pressed += () => SettingsPressed?.Invoke();
        AddChild(_settings);

        Bars.Add(this);
        Apply();
    }

    /// <summary>On the Settings page, its own button is off.</summary>
    public bool SettingsEnabled
    {
        get => !_settings.Disabled;
        set => _settings.Disabled = !value;
    }

    /// <summary>The home player's name (null: none saved yet).</summary>
    public static void SetPlayer(string? name)
    {
        _playerName = name;
        Refresh();
    }

    /// <summary>The monitor's status as in the round's top bar ("Ready — hit!", "Not connected", ...) with its color.</summary>
    public static void SetMonitorStatus(string text, Color color)
    {
        _status = text;
        _statusColor = color;
        Refresh();
    }

    /// <summary>Which monitor is connected ("Garmin Approach R10"), or null.</summary>
    public static void SetMonitorName(string? name)
    {
        _monitorName = name;
        Refresh();
    }

    public static void SetMonitorConnected(bool connected)
    {
        _connected = connected;
        Refresh();
    }

    private static void Refresh()
    {
        foreach (var bar in Bars) bar.Apply();
    }

    private void Apply()
    {
        _player.Text = _playerName ?? "Set up your player";
        _initial.Text = string.IsNullOrWhiteSpace(_playerName) ? "?" : _playerName.Trim()[..1].ToUpperInvariant();

        var accent = _connected ? UiTheme.Accent : UiTheme.Warn;
        var look = HomeLook.Pill();
        look.BorderColor = new Color(accent, 0.55f);
        _monitor.SetLook(look);
        _dot.AddThemeStyleboxOverride("panel", UiTheme.Box(_connected ? _statusColor : accent, 5, 0, 0));
        _monitorLabel.Text = _monitorName ?? "";
        _monitorLabel.Visible = _connected && _monitorName != null;
        _statusLabel.Text = _status;
        _action.Visible = _divider.Visible = !_connected;
    }

    private static Label Centered(Label l)
    {
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return l;
    }
}
