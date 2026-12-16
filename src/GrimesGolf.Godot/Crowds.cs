using Godot;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// Every crowd on the course (<see cref="Crowd"/>), and when they react: hushed while a shot is in the air, then each
/// crowd within earshot of where the ball finished reacts as <see cref="CrowdReactions"/> says, and goes back to its
/// murmur. With the Tournament day setting off there are none, seen or heard (the grandstands stay, empty: they're in
/// play). The figures aren't drawn on the Low preset or the iPad; the crowd is still heard there.
/// </summary>
public partial class Crowds : Node
{
    /// <summary>The Tournament day setting (<see cref="AppSettings.TournamentDay"/>).</summary>
    public static bool TournamentDay { get; set; } = true;
    /// <summary>The sound effects setting.</summary>
    public static bool SoundOn { get; set; } = true;

    /// <summary>A shot that hasn't come to rest this long after it was hit has been forgotten about (a practice shot, a menu): the crowd talks again.</summary>
    private const double HushAtMost = 14;

    private readonly List<Crowd> _crowds;
    private bool? _shown, _heard;
    private double _hushed = -1;

    public Crowds(List<Crowd> crowds) => _crowds = crowds;

    // Godot needs a parameterless constructor for scripts it may instantiate itself.
    public Crowds() : this(new List<Crowd>()) { }

    public IReadOnlyList<Crowd> All => _crowds;

    /// <summary>Whether the figures can be drawn on this device and preset.</summary>
    public static bool FiguresWanted(GraphicsQuality q)
    {
#if GG_IOS
        return false;
#else
        return q != GraphicsQuality.Low;
#endif
    }

    public override void _Ready() => CrowdSound.Prepare();

    public override void _Process(double delta)
    {
        bool shown = TournamentDay && FiguresWanted(Graphics.Current);
        if (shown != _shown)
        {
            _shown = shown;
            foreach (var c in _crowds) c.ShowFigures(shown);
        }
        bool heard = TournamentDay && SoundOn && CrowdSound.Ready;
        if (heard != _heard)
        {
            _heard = heard;
            foreach (var c in _crowds) c.Murmur(heard);
        }
        if (_hushed >= 0 && (_hushed += delta) > HushAtMost)
        {
            _hushed = -1;
            foreach (var c in _crowds) c.Settle(0);
        }
    }

    /// <summary>A shot is on its way: quiet, please.</summary>
    public void Hush()
    {
        if (!TournamentDay) return;
        _hushed = 0;
        foreach (var c in _crowds) c.Hush();
    }

    /// <summary>Every crowd reacts as <paramref name="call"/> says, wherever the ball is (development: <c>--crowd=roar</c>, to see and hear it).</summary>
    public void ReactAll(CrowdCall call)
    {
        if (!TournamentDay) return;
        bool sound = SoundOn && CrowdSound.Ready;
        foreach (var c in _crowds) c.Settle(c.React(call, sound));
    }

    /// <summary>
    /// The shot <paramref name="o"/> on <paramref name="hole"/> has finished: each crowd in earshot of the ball reacts.
    /// Returns whether any made a sound (the game then leaves out its own crowd for a holed ball).
    /// </summary>
    public bool React(ShotOutcome o, Hole hole)
    {
        _hushed = -1;
        if (!TournamentDay) return false;
        var call = CrowdReactions.Choose(o, hole);
        bool sound = SoundOn && CrowdSound.Ready, made = false;
        foreach (var c in _crowds)
        {
            float lasts = 0;
            if (call.Reaction != CrowdReaction.None && CrowdReactions.InEarshot(c.At, o.Rest))
            {
                lasts = c.React(call, sound);
                made |= sound;
            }
            c.Settle(lasts);
        }
        return made;
    }
}
