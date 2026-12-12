namespace GrimesGolf.Core.Audio;

/// <summary>
/// The crowd's voices, made from code like <see cref="Ambience"/>: the murmur of people talking among themselves
/// between shots (a loop), a boo, and a groan (the groan has a recorded clip; this is its stand-in if that's missing).
/// Each voice is a buzz at the pitch of a man's or a woman's voice shaped into vowels by three resonances, as speech
/// is; a crowd is a few dozen of them, each at its own pitch, distance and moment. Mono, 16-bit, at
/// <see cref="SampleRate"/>, the same every time.
/// </summary>
public static class CrowdNoise
{
    /// <summary>A crowd far off has nothing above 9 kHz worth the memory, as with the ambience.</summary>
    public const int SampleRate = 22050;
    public const double MurmurSeconds = 16;
    private const double JoinSeconds = 2;

    /// <summary>The resonances (Hz) of a few vowels, a man's: "ah", "ee", "oo", "eh", "oh", "uh", "ih", "aw".</summary>
    private static readonly (double F1, double F2, double F3)[] Vowels =
    {
        (730, 1090, 2440), (270, 2290, 3010), (300, 870, 2240), (530, 1840, 2480),
        (570, 840, 2410), (520, 1190, 2390), (390, 1990, 2550), (640, 1000, 2500),
    };
    private const int Oo = 2, Oh = 4, Aw = 7;

    /// <summary>
    /// People talking among themselves: about thirty voices near and far, each in phrases of quick syllables with a
    /// pause between, under the hum of the rest. Loops without a seam (<see cref="MurmurSeconds"/>).
    /// </summary>
    public static short[] Murmur()
    {
        int n = (int)(MurmurSeconds * SampleRate), join = (int)(JoinSeconds * SampleRate);
        var d = new double[n + join];
        var random = new Random(71);
        double seconds = (double)d.Length / SampleRate;
        for (int talker = 0; talker < 32; talker++)
        {
            bool woman = random.NextDouble() < 0.45;
            double pitch = woman ? 190 + random.NextDouble() * 50 : 100 + random.NextDouble() * 35;
            double far = 0.25 + 0.75 * Math.Pow(random.NextDouble(), 1.5);
            double at = random.NextDouble() * 3;
            while (at < seconds - 0.5)
            {
                // A phrase: a few syllables, the pitch falling a little through it, then a pause (someone else's turn).
                int syllables = 3 + random.Next(9);
                var tones = new List<(double Hz, int Vowel, double Length)>();
                for (int k = 0; k < syllables; k++)
                    tones.Add((pitch * (1.08 - 0.12 * k / syllables + (random.NextDouble() - 0.5) * 0.12), random.Next(Vowels.Length), 0.09 + random.NextDouble() * 0.16));
                at = Speak(d, at, tones, woman, far * 0.16, random);
                at += 0.4 + random.NextDouble() * 2.2;
            }
        }
        // The distance takes the edge off it, and the ground's rumble is no part of it.
        LowPass(d, Cut(3200, SampleRate));
        HighPass(d, Cut(170, SampleRate));
        return Loop(d, n, join, peak: 0.42);
    }

    /// <summary>A boo: forty or so voices on a long, low "oo", coming in over half a second, held, and sliding down as they give up.</summary>
    public static double[] Boo(int rate)
    {
        var d = new double[(int)(2.8 * rate)];
        var random = new Random(83);
        for (int v = 0; v < 40; v++)
        {
            bool woman = random.NextDouble() < 0.35;
            double pitch = (woman ? 175 : 105) * (0.9 + random.NextDouble() * 0.25);
            double start = random.NextDouble() * 0.5, length = 1.3 + random.NextDouble() * 1.0;
            Hold(d, rate, start, length, pitch, pitch * 0.82, Oo, Oo, woman, (0.4 + 0.6 * random.NextDouble()) * 0.12, random);
        }
        LowPass(d, Cut(4000, rate));
        HighPass(d, Cut(140, rate));
        return d;
    }

    /// <summary>A groan: an "aww" that starts high and falls away, a crowd's worth, all at once as the ball misses.</summary>
    public static double[] Groan(int rate)
    {
        var d = new double[(int)(2.4 * rate)];
        var random = new Random(97);
        for (int v = 0; v < 36; v++)
        {
            bool woman = random.NextDouble() < 0.4;
            double pitch = (woman ? 260 : 160) * (0.9 + random.NextDouble() * 0.25);
            double start = random.NextDouble() * 0.18, length = 0.9 + random.NextDouble() * 0.8;
            Hold(d, rate, start, length, pitch, pitch * 0.6, Oh, Aw, woman, (0.4 + 0.6 * random.NextDouble()) * 0.12, random);
        }
        LowPass(d, Cut(4500, rate));
        HighPass(d, Cut(160, rate));
        return d;
    }

    public static byte[] ToBytes(short[] samples) => SoundSynth.ToBytes(samples);

    /// <summary>A crowd sound made for <see cref="SoundSynth.SampleRate"/> and levelled as the effects are.</summary>
    public static short[] Finish(double[] d, double peak = 0.85)
    {
        double top = d.Max(Math.Abs);
        double gain = top > 0 ? peak / top : 0;
        int fade = Math.Min(d.Length, 2000);
        var s = new short[d.Length];
        for (int i = 0; i < d.Length; i++)
        {
            double tail = Math.Min(1, (double)(d.Length - 1 - i) / fade);
            s[i] = (short)Math.Round(Math.Clamp(d[i] * gain * tail, -1, 1) * short.MaxValue);
        }
        return s;
    }

    /// <summary>Syllables one after another from <paramref name="at"/> (seconds); returns when the phrase ends.</summary>
    private static double Speak(double[] d, double at, List<(double Hz, int Vowel, double Length)> tones, bool woman, double level, Random random)
    {
        foreach (var (hz, vowel, length) in tones)
        {
            int start = (int)(at * SampleRate), count = (int)(length * SampleRate);
            if (start + count >= d.Length) break;
            var f = Vowels[vowel];
            Voice(d, SampleRate, start, count, hz, hz * 0.97, f, f, woman, level, random, syllable: true);
            at += length + random.NextDouble() * 0.03;
        }
        return at;
    }

    /// <summary>One long held voice, gliding in pitch and from one vowel to another.</summary>
    private static void Hold(double[] d, int rate, double start, double length, double fromHz, double toHz, int fromVowel, int toVowel, bool woman, double level, Random random)
    {
        int at = (int)(start * rate), count = Math.Min((int)(length * rate), d.Length - at - 1);
        if (count <= 0) return;
        Voice(d, rate, at, count, fromHz, toHz, Vowels[fromVowel], Vowels[toVowel], woman, level, random, syllable: false);
    }

    /// <summary>
    /// A voice: a buzz (with a breath of noise and a slow wobble) through three resonances that move from one vowel to
    /// the next. A syllable swells and dies in its length; a held voice comes in, holds and fades.
    /// </summary>
    private static void Voice(double[] d, int rate, int at, int count, double fromHz, double toHz,
        (double F1, double F2, double F3) fromVowel, (double F1, double F2, double F3) toVowel, bool woman, double level, Random random, bool syllable)
    {
        double scale = woman ? 1.17 : 1;   // a woman's resonances are higher
        var r1 = new Resonator(); var r2 = new Resonator(); var r3 = new Resonator();
        double phase = random.NextDouble(), wobble = random.NextDouble() * 6.28, rateHz = 4.5 + random.NextDouble() * 2, last = 0;
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / count;
            double hz = fromHz + (toHz - fromHz) * t;
            hz *= 1 + 0.012 * Math.Sin(wobble + 2 * Math.PI * rateHz * i / rate);
            phase += hz / rate;
            phase -= Math.Floor(phase);
            // A buzz rich in overtones (a falling ramp, its slope taken off so the high ones are as strong as the low, as
            // the throat's are) and a little breath.
            double ramp = 1 - 2 * phase, buzz = ramp - 0.94 * last;
            last = ramp;
            double source = buzz * 0.8 + (random.NextDouble() * 2 - 1) * 0.3;
            if (i % 64 == 0)
            {
                double k = t * t * (3 - 2 * t);
                r1.Tune((fromVowel.F1 + (toVowel.F1 - fromVowel.F1) * k) * scale, 90, rate);
                r2.Tune((fromVowel.F2 + (toVowel.F2 - fromVowel.F2) * k) * scale, 110, rate);
                r3.Tune((fromVowel.F3 + (toVowel.F3 - fromVowel.F3) * k) * scale, 160, rate);
            }
            double v = r1.Next(source) + 0.9 * r2.Next(source) + 0.6 * r3.Next(source);
            double shape = syllable ? Math.Pow(Math.Sin(Math.PI * t), 1.5) : Math.Min(1, t / 0.12) * Math.Min(1, (1 - t) / 0.35);
            int j = at + i;
            if (j >= 0 && j < d.Length) d[j] += v * shape * level;
        }
    }

    /// <summary>A two-pole resonance (one formant of a vowel), its gain roughly level whatever its frequency.</summary>
    private sealed class Resonator
    {
        private double _b1, _b2, _a0, _y1, _y2;
        public void Tune(double hz, double bandwidth, int rate)
        {
            hz = Math.Min(hz, rate * 0.45);
            double r = Math.Exp(-Math.PI * bandwidth / rate);
            _b1 = 2 * r * Math.Cos(2 * Math.PI * hz / rate);
            _b2 = r * r;
            _a0 = 1 - r;
        }
        public double Next(double x)
        {
            double y = _a0 * x + _b1 * _y1 - _b2 * _y2;
            _y2 = _y1;
            _y1 = y;
            return y;
        }
    }

    /// <summary>The coefficient of a one-pole filter turning at <paramref name="hz"/>.</summary>
    private static double Cut(double hz, int rate) => 1 - Math.Exp(-2 * Math.PI * hz / rate);

    /// <summary>Takes off what's below a one-pole low pass of coefficient <paramref name="k"/>.</summary>
    private static void HighPass(double[] d, double k)
    {
        double y = 0;
        for (int i = 0; i < d.Length; i++) { y += (d[i] - y) * k; d[i] -= y; }
    }

    /// <summary>A one-pole low pass over the whole sound (<paramref name="k"/> from 0, all of it taken off, to 1, none).</summary>
    private static void LowPass(double[] d, double k)
    {
        k = Math.Clamp(k, 0.01, 1);
        double y = 0;
        for (int i = 0; i < d.Length; i++) { y += (d[i] - y) * k; d[i] = y; }
    }

    /// <summary>The first <paramref name="n"/> samples with the extra folded over the start, levelled to <paramref name="peak"/>.</summary>
    private static short[] Loop(double[] d, int n, int join, double peak)
    {
        var s = new short[n];
        double top = 0;
        for (int i = 0; i < d.Length; i++) top = Math.Max(top, Math.Abs(d[i]));
        double gain = top > 0 ? peak / top : 0;
        for (int i = 0; i < n; i++)
        {
            double v = d[i];
            if (i < join)
            {
                double t = (double)i / join;
                v = d[i] * Math.Sin(t * Math.PI / 2) + d[n + i] * Math.Cos(t * Math.PI / 2);
            }
            s[i] = (short)Math.Round(Math.Clamp(v * gain, -1, 1) * short.MaxValue);
        }
        return s;
    }
}
