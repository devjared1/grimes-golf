using System.Collections.Concurrent;
using Godot;
using GrimesGolf.Core.Audio;

namespace GrimesGolf.Game;

/// <summary>
/// Plays the sound effects: recorded clips from <c>assets/sounds</c> (<see cref="SoundClips"/>), a different take
/// each time and never quite at the same pitch, so a round doesn't sound like one sample on repeat. The few with no
/// clip are made in code (<see cref="SoundSynth"/>), once, in the background at start-up, so nothing stalls a shot
/// the first time it's heard.
/// </summary>
public partial class Sounds : Node
{
    private const int Voices = 6;
    private const string Folder = "res://assets/sounds/";
    /// <summary>How far a clip's pitch wanders either way from one play to the next.</summary>
    private const float PitchSpread = 0.03f;
    private readonly List<AudioStreamPlayer> _players = new();
    private readonly Dictionary<SoundEffect, List<AudioStream>> _clips = new();
    private readonly Dictionary<SoundEffect, int> _lastTake = new();
    private readonly ConcurrentDictionary<SoundEffect, byte[]> _made = new();
    private readonly Dictionary<SoundEffect, AudioStreamWav> _streams = new();
    private readonly Random _random = new();

    public override void _Ready()
    {
        for (int i = 0; i < Voices; i++)
        {
            var p = new AudioStreamPlayer();
            AddChild(p);
            _players.Add(p);
        }
        var toMake = new List<SoundEffect>();
        foreach (var e in Enum.GetValues<SoundEffect>())
        {
            var clips = SoundClips.For(e).Select(f => Folder + f).Where(f => ResourceLoader.Exists(f))
                                  .Select(f => GD.Load<AudioStream>(f)).Where(s => s != null).ToList();
            if (clips.Count > 0) _clips[e] = clips;
            else toMake.Add(e);
        }
        Task.Run(() =>
        {
            foreach (var e in toMake) _made[e] = SoundSynth.ToBytes(SoundSynth.Make(e));
        });
    }

    /// <param name="volumeDb">Relative to full level; a sound not made yet is skipped rather than waited for.</param>
    public void Play(SoundEffect effect, float volumeDb = 0)
    {
        AudioStream stream;
        float pitch = 1;
        if (_clips.TryGetValue(effect, out var clips))
        {
            // Not the take heard last time, when there's another.
            int take = _random.Next(clips.Count);
            if (clips.Count > 1 && _lastTake.TryGetValue(effect, out int last) && take == last) take = (take + 1) % clips.Count;
            _lastTake[effect] = take;
            stream = clips[take];
            pitch = 1 + ((float)_random.NextDouble() * 2 - 1) * PitchSpread;
        }
        else
        {
            if (!_streams.TryGetValue(effect, out var made))
            {
                if (!_made.TryGetValue(effect, out var data)) return;
                _streams[effect] = made = new AudioStreamWav
                {
                    Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = SoundSynth.SampleRate, Stereo = false,
                };
            }
            stream = made;
        }
        // A free voice, or failing that the one that started longest ago.
        var player = _players.FirstOrDefault(p => !p.Playing) ?? _players.MaxBy(p => p.GetPlaybackPosition())!;
        player.Stream = stream;
        player.VolumeDb = volumeDb;
        player.PitchScale = pitch;
        player.Play();
    }
}
