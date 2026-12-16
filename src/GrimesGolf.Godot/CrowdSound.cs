using Godot;
using GrimesGolf.Core.Audio;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The sounds a <see cref="Crowd"/> makes: the recorded cheer, applause, polite clap and groan (<see cref="SoundClips"/>;
/// the groan is the sound pack's disappointed reaction), and the boo and the murmur made from code
/// (<see cref="CrowdNoise"/>) in the background the first time a course with a crowd opens. A clip that's missing is
/// made from code too (<see cref="SoundSynth"/>), so a crowd is never silent for want of a file.
/// </summary>
public static class CrowdSound
{
    private const string Folder = "res://assets/sounds/";

    /// <summary>A reaction's stream and how loud to play it (dB, before the crowd's size).</summary>
    public readonly record struct Clip(AudioStream Stream, float VolumeDb);

    private static Task<(byte[] Murmur, byte[] Boo)>? _making;
    private static AudioStreamWav? _murmur, _boo;
    private static readonly Dictionary<string, AudioStream?> _loaded = new();

    public static double MurmurSeconds => CrowdNoise.MurmurSeconds;

    /// <summary>Starts making the sounds that come from code, if that hasn't started.</summary>
    public static void Prepare()
    {
        if (_making != null) return;
        _making = Task.Run(() => (
            CrowdNoise.ToBytes(CrowdNoise.Murmur()),
            CrowdNoise.ToBytes(CrowdNoise.Finish(CrowdNoise.Boo(SoundSynth.SampleRate)))));
    }

    /// <summary>Whether the sounds made from code are ready (call from the game's thread: it turns them into streams once they are).</summary>
    public static bool Ready
    {
        get
        {
            if (_murmur != null) return true;
            if (_making is not { IsCompleted: true } made) return false;
            if (!made.IsCompletedSuccessfully) return false;
            var (murmur, boo) = made.Result;
            _murmur = new AudioStreamWav
            {
                Data = murmur, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = CrowdNoise.SampleRate, Stereo = false,
                LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopBegin = 0, LoopEnd = murmur.Length / 2,
            };
            _boo = Wav(boo);
            return true;
        }
    }

    /// <summary>The murmur loop, once it's made.</summary>
    public static AudioStreamWav? Murmur => Ready ? _murmur : null;

    /// <summary>What to play for a reaction (null for none, or one not made yet).</summary>
    public static Clip? For(CrowdCall call)
    {
        float level = (float)Math.Clamp(call.Level, 0.05, 1);
        switch (call.Reaction)
        {
            case CrowdReaction.Roar:
                return Effect(SoundEffect.Cheer) is { } cheer ? new Clip(cheer, 20 * Mathf.Log(Mathf.Max(level, 0.5f)) / Mathf.Log(10)) : null;
            case CrowdReaction.Applause:
                // Thin applause is a polite clap; more is the real thing, up to full.
                var kind = level < 0.35f ? SoundEffect.Clap : SoundEffect.Applause;
                return Effect(kind) is { } hands ? new Clip(hands, -3 + 12 * Mathf.Log(level) / Mathf.Log(10)) : null;
            case CrowdReaction.Groan:
                return Effect(SoundEffect.Groan) is { } groan ? new Clip(groan, -1 + 10 * Mathf.Log(level) / Mathf.Log(10)) : null;
            case CrowdReaction.Boo:
                // (Made louder for its length than the recorded clips: brought down to sit with the cheer.)
                return Ready && _boo != null ? new Clip(_boo, -6) : null;
            default:
                return null;
        }
    }

    private static AudioStreamWav Wav(byte[] data) =>
        new() { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = SoundSynth.SampleRate, Stereo = false };

    /// <summary>A sound effect's recorded clip (its first take), or its stand-in made from code.</summary>
    private static AudioStream? Effect(SoundEffect effect)
    {
        foreach (var file in SoundClips.For(effect))
            if (Load(file) is { } clip) return clip;
        string key = "made:" + effect;
        if (!_loaded.TryGetValue(key, out var made)) _loaded[key] = made = Wav(SoundSynth.ToBytes(SoundSynth.Make(effect)));
        return made;
    }

    private static AudioStream? Load(string file)
    {
        if (_loaded.TryGetValue(file, out var s)) return s;
        string path = Folder + file;
        return _loaded[file] = ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;
    }
}
