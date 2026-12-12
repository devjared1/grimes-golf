using Godot;
using GrimesGolf.Core.Audio;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The sound of the place under everything else on a course: its region's birds, insects and wind, and surf where the
/// sea is beside it (<see cref="Ambience"/>). The loop is made in the background when a course opens and fades in when
/// it's ready; the range has none.
/// </summary>
public partial class AmbienceSound : Node
{
    /// <summary>Well under a struck ball and the crowd.</summary>
    private const float LevelDb = -14, SilentDb = -60;
    private const double FadeSeconds = 3;

    private readonly AudioStreamPlayer _player = new() { VolumeDb = SilentDb };
    private readonly Dictionary<AmbienceMix, AudioStreamWav> _loops = new();
    private AmbienceMix? _wanted, _playing;
    private Task<(AmbienceMix Mix, byte[] Data)>? _making;
    private Tween? _fade;
    private bool _on = true;

    public override void _Ready() => AddChild(_player);

    /// <summary>Whether it plays at all (the sound effects setting).</summary>
    public bool On
    {
        get => _on;
        set { _on = value; Settle(); }
    }

    /// <summary>The course being played, or null for none (the range, the menus).</summary>
    public void For(Course? course)
    {
        _wanted = null;
        if (course != null)
        {
            var (region, horizon, frame) = (course.Region, course.Horizon, course.Frame);
            // Finding the sea reads the land around, and making a loop takes a moment: neither on the game's own thread.
            var making = Task.Run(() =>
            {
                bool sea = false;
                try { sea = horizon?.Value is { } land && frame is { } at && Sea.Find(land, at) != null; }
                catch (Exception) { }   // (a course never fails over its sound)
                var mix = Ambience.For(region, sea);
                bool made;
                lock (_loops) made = _loops.ContainsKey(mix);
                return (mix, made ? [] : Ambience.ToBytes(Ambience.Loop(mix)));
            });
            _making = making;
        }
        else _making = null;
        Settle();
    }

    public override void _Process(double delta)
    {
        if (_making is not { IsCompleted: true } done) return;
        _making = null;
        if (done.IsFaulted) return;
        var (mix, data) = done.Result;
        lock (_loops)
            if (!_loops.ContainsKey(mix))
                _loops[mix] = new AudioStreamWav
                {
                    Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Ambience.SampleRate, Stereo = false,
                    LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopBegin = 0, LoopEnd = data.Length / 2,
                };
        _wanted = mix;
        Settle();
    }

    /// <summary>Fades to what should be heard now: the wanted loop, or nothing.</summary>
    private void Settle()
    {
        var want = _on ? _wanted : null;
        if (want == _playing) return;
        _fade?.Kill();
        _fade = CreateTween();
        if (_playing != null) _fade.TweenProperty(_player, "volume_db", SilentDb, _player.Playing ? FadeSeconds / 2 : 0);
        _playing = want;
        if (want == null) { _fade.TweenCallback(Callable.From(_player.Stop)); return; }
        AudioStreamWav loop;
        lock (_loops) loop = _loops[want];
        _fade.TweenCallback(Callable.From(() => { _player.Stream = loop; _player.Play(); }));
        _fade.TweenProperty(_player, "volume_db", LevelDb, FadeSeconds);
    }
}
