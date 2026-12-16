using Godot;
using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Monitors;
using GrimesGolf.Online.Session;

namespace GrimesGolf.Game;

/// <summary>
/// Auto-putting in the game: who the game putts for, and the putt-out that needs no shot. A launch monitor that can't
/// read putts (a Garmin R10) switches auto-putting on for the players at this PC, whatever the house rules say; online,
/// each PC tells the host about its own monitor, so one player can auto-putt while another putts out. The putting
/// itself is <see cref="AutoPutter"/>, played by <see cref="HoleRound"/>.
/// </summary>
public partial class Main
{
    private bool _cantPutt;
    private double _gimmeShown = -1;
    private double _autoPuttIn = -1;

    /// <summary>
    /// The launch monitor in use can't read putts. It stays so while a dropped monitor is being reconnected, so a
    /// Bluetooth blip doesn't change how a hole is played.
    /// </summary>
    private bool MonitorCantPutt
    {
        get
        {
            if (_session is { } s && _monitorLive) _cantPutt = !s.Capabilities.HasFlag(MonitorCapabilities.Putting);
            else if (_wantMonitor == null) _cantPutt = false;
            return _cantPutt;
        }
    }

    /// <summary>The gimme circle on the green, for the player who's up: none for one who auto-putts.</summary>
    private void ShowGimmeCircle(bool force = false)
    {
        if (_match is not { } match) return;
        double radius = match.Current.AutoPutt ? 0 : match.Rules.GimmeUnits;
        if (!force && radius == _gimmeShown) return;
        _gimmeShown = radius;
        _course?.SetGimmeCircles(radius, 0);
    }

    /// <summary>
    /// Every frame on a course: keeps each player's putting in step with the monitor (offline; online it's fixed when
    /// the round starts), and putts out for a player who auto-putts and is already on the green when their turn comes
    /// (a scramble's pick, a round carried on, a monitor connected part-way through a hole).
    /// </summary>
    private void ProcessAutoPutt(double delta)
    {
        // New Round's Putting row follows the rule and the monitor (locked to auto-putt with one that can't putt).
        _hud.MainMenu.SetPutting(_settings.Rules.AutoPutt, MonitorCantPutt);
        var match = _match;
        if (match == null || !_courseMode || _practice != null || _pin != null || _loading) { _autoPuttIn = -1; return; }

        if (_online == null)
        {
            bool cant = MonitorCantPutt, changed = false;
            for (int i = 0; i < match.Players.Count; i++)
            {
                // A remote player's own monitor decides for them (an R10 can't read putts), this PC's for everyone here.
                bool cantHere = RemoteFor(match.Players[i]) is { } remote ? remote.CantPutt : cant;
                if (match.AutoPutts(i) == (cantHere || match.Rules.AutoPutt)) continue;
                match.SetAutoPutt(i, cantHere);
                changed = true;
            }
            if (changed)
            {
                ShowGimmeCircle();
                if (cant)
                {
                    _hud.Toast("This monitor can't read putts: the game putts for you on the green", UiTheme.Accent);
                    Log("Auto-putting is on: the launch monitor can't read putts. Once the ball is on the green the game putts out.");
                }
                else if (!match.Rules.AutoPutt) Log("Auto-putting is off: putts are played.");
            }
        }

        var round = match.Current;
        bool due = _outcome == null && !round.Holed && round.AutoPutt && round.Lie == Lie.Green && !_player.IsPlaying && !_camera.Flying
                   && (_online == null || (_online.IsLocalTurn && _online is not ClientSession { ShotPending: true }));
        if (!due) { _autoPuttIn = -1; return; }
        if (_autoPuttIn < 0) { _autoPuttIn = 1.5; return; }   // a moment to see the ball on the green first
        if ((_autoPuttIn -= delta) >= 0) return;
        _autoPuttIn = 5;   // again if nothing comes of it (online: the host's PC turned it down)
        // No ball is hit: the round putts out whatever shot it's given.
        ShowShot(new RangeShot(1, 0, 0, 0, 0, null, null) { Source = ShotSource.Monitor });
    }
}
