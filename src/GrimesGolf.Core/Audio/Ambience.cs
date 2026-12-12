using GrimesGolf.Core.Course;

namespace GrimesGolf.Core.Audio;

/// <summary>
/// How much of each thing is in the air of a place, 0 (none) to 1: wind, birdsong, insects, and surf where there's a
/// sea beside the course. <paramref name="BirdPitch"/> moves the birds' voices (1 as written; lower for the bigger
/// birds of the tropics).
/// </summary>
public sealed record AmbienceMix(double Wind, double Birds, double Insects, double Surf, double BirdPitch = 1);

/// <summary>
/// The sound of being out on a course, by region (docs/regional-scenery-plan.md, 1.5): songbirds and crickets in the
/// Southeast, wind over the plains and the links, a near-silent desert, surf beside the sea. Made from code like
/// <see cref="SoundSynth"/>'s effects, as one loop that joins itself without a seam, the same every time for a mix.
/// </summary>
public static class Ambience
{
    /// <summary>Lower than the effects': there's nothing above 9 kHz in it worth the memory.</summary>
    public const int SampleRate = 22050;
    public const double LoopSeconds = 32;
    /// <summary>The loop's end is laid over its start for this long, so it comes round without a click or a jump.</summary>
    private const double JoinSeconds = 3;
    /// <summary>Its loudest moment, of full scale: quiet, so the game can play it well under a struck ball.</summary>
    private const double Peak = 0.5;

    /// <summary>What a region sounds like, with surf if the sea is beside the course.</summary>
    public static AmbienceMix For(Region region, bool sea)
    {
        var mix = region switch
        {
            Region.Southeast => new AmbienceMix(0.25, 0.8, 0.5, 0),
            Region.Lowcountry => new AmbienceMix(0.35, 0.6, 0.6, 0),
            Region.Tropical => new AmbienceMix(0.35, 0.7, 0.4, 0, BirdPitch: 0.8),
            Region.Northeast => new AmbienceMix(0.3, 0.9, 0.15, 0),
            Region.Plains => new AmbienceMix(0.8, 0.25, 0.3, 0),
            Region.Mountain => new AmbienceMix(0.5, 0.4, 0, 0, BirdPitch: 1.1),
            Region.Desert => new AmbienceMix(0.3, 0.1, 0.15, 0),
            Region.California => new AmbienceMix(0.35, 0.5, 0.1, 0),
            Region.PacificNorthwest => new AmbienceMix(0.4, 0.6, 0, 0),
            Region.Boreal => new AmbienceMix(0.45, 0.35, 0, 0, BirdPitch: 1.1),
            Region.Hawaii => new AmbienceMix(0.45, 0.7, 0.1, 0, BirdPitch: 0.85),
            Region.Links => new AmbienceMix(0.9, 0.2, 0, 0),
            _ => new AmbienceMix(0.3, 0.5, 0.2, 0),
        };
        // Surf carries, and a sea breeze comes with it.
        return sea ? mix with { Surf = 0.35, Wind = Math.Max(mix.Wind, 0.45) } : mix;
    }

    /// <summary>The loop for a mix: mono, 16-bit, <see cref="LoopSeconds"/> long at <see cref="SampleRate"/>.</summary>
    public static short[] Loop(AmbienceMix mix)
    {
        int n = (int)(LoopSeconds * SampleRate), join = (int)(JoinSeconds * SampleRate);
        // (Made a little longer than it plays, and the extra folded back over the start.)
        var d = new double[n + join];
        if (mix.Wind > 0) Wind(d, mix.Wind);
        if (mix.Surf > 0) Surf(d, mix.Surf);
        if (mix.Insects > 0) Insects(d, mix.Insects);
        if (mix.Birds > 0) Birds(d, mix.Birds, mix.BirdPitch);

        var s = new short[n];
        // The loudness is the mix's own (a quiet desert stays quiet); only a mix that would clip is brought down.
        double peak = 0;
        for (int i = 0; i < d.Length; i++) peak = Math.Max(peak, Math.Abs(d[i]));
        double gain = peak > Peak ? Peak / peak : 1;
        for (int i = 0; i < n; i++)
        {
            double v = d[i];
            if (i < join)
            {
                // Equal power, since the two ends are different noise: a straight fade would dip in the middle.
                double t = (double)i / join;
                v = d[i] * Math.Sin(t * Math.PI / 2) + d[n + i] * Math.Cos(t * Math.PI / 2);
            }
            s[i] = (short)Math.Round(Math.Clamp(v * gain, -1, 1) * short.MaxValue);
        }
        return s;
    }

    public static byte[] ToBytes(short[] samples) => SoundSynth.ToBytes(samples);

    /// <summary>A slowly wandering level between 0 and 1: a few slow waves of different lengths added up.</summary>
    private static double Wander(double t, Random random, (double Period, double Phase)[] waves)
    {
        double v = 0;
        foreach (var (period, phase) in waves) v += Math.Sin(2 * Math.PI * (t / period + phase));
        return 0.5 + 0.5 * v / waves.Length;
    }

    private static (double, double)[] Waves(Random random, params double[] periods) =>
        periods.Select(p => (p, random.NextDouble())).ToArray();

    /// <summary>Wind: noise with the top taken off, rising and falling in gusts that also brighten it.</summary>
    private static void Wind(double[] d, double level)
    {
        var random = new Random(11);
        var gusts = Waves(random, 13.7, 7.3, 4.1, 2.3);
        double a = 0, b = 0;
        for (int i = 0; i < d.Length; i++)
        {
            double t = (double)i / SampleRate, gust = Wander(t, random, gusts);
            double n = random.NextDouble() * 2 - 1;
            // Two one-pole filters in a row; a gust opens them a little, as wind in trees hisses when it rises.
            double open = 0.02 + 0.05 * gust * level;
            a += (n - a) * open;
            b += (a - b) * (open * 2.5);
            d[i] += b * level * (0.35 + 0.65 * gust * gust) * 2.2;
        }
    }

    /// <summary>Surf: a wave every eight seconds or so that rushes in quickly and drains away slowly, over a steady far-off roar.</summary>
    private static void Surf(double[] d, double level)
    {
        var random = new Random(23);
        double low = 0, lower = 0, at = 0, period = 8, hiss = 0;
        for (int i = 0; i < d.Length; i++)
        {
            double t = (double)i / SampleRate;
            if (t - at >= period) { at = t; period = 6.5 + random.NextDouble() * 4; }
            double phase = (t - at) / period;
            // Breaks over the first eighth of its time, then runs out up the sand.
            double wave = phase < 0.12 ? phase / 0.12 : Math.Exp(-(phase - 0.12) * 4.2);
            double n = random.NextDouble() * 2 - 1;
            low += (n - low) * 0.09;
            lower += (low - lower) * 0.02;
            hiss += (n - hiss) * 0.45;
            d[i] += (lower * 3.2 * (0.45 + 0.55 * wave) + (hiss - low) * 0.16 * wave * wave) * level;
        }
    }

    /// <summary>Crickets: a high tone chopped into quick pulses, a few insects at slightly different pitches coming and going.</summary>
    private static void Insects(double[] d, double level)
    {
        var random = new Random(37);
        foreach (var (hz, rate) in new[] { (4300.0, 31.0), (4720.0, 27.0), (3900.0, 34.0) })
        {
            var swell = Waves(random, 9.1 + random.NextDouble() * 4, 3.7 + random.NextDouble() * 2);
            double offset = random.NextDouble();
            for (int i = 0; i < d.Length; i++)
            {
                double t = (double)i / SampleRate;
                double pulse = Math.Max(0, Math.Sin(2 * Math.PI * (t * rate + offset)));
                double near = Wander(t, random, swell);
                d[i] += Math.Sin(2 * Math.PI * hz * t) * pulse * pulse * near * near * level * 0.035;
            }
        }
    }

    /// <summary>
    /// Birdsong: a handful of birds, each with a short phrase of its own (a few rising or falling whistles) that it
    /// sings now and then, some near and some far.
    /// </summary>
    private static void Birds(double[] d, double level, double pitch)
    {
        var random = new Random(53);
        double seconds = (double)d.Length / SampleRate;
        int birds = 3 + (int)Math.Round(level * 5);
        for (int bird = 0; bird < birds; bird++)
        {
            // The bird's phrase: its notes, each a glide from one pitch to another.
            int notes = 2 + random.Next(5);
            var phrase = new (double From, double To, double Length, double Gap)[notes];
            double voice = (2200 + random.NextDouble() * 3200) * pitch;
            for (int k = 0; k < notes; k++)
            {
                double from = voice * (0.8 + random.NextDouble() * 0.5);
                phrase[k] = (from, from * (0.75 + random.NextDouble() * 0.6), 0.05 + random.NextDouble() * 0.11, 0.03 + random.NextDouble() * 0.09);
            }
            double far = 0.25 + random.NextDouble() * 0.75;
            // How often it sings: more birdsong is both more birds and busier ones.
            double every = (5 + random.NextDouble() * 9) / (0.4 + level);
            for (double start = random.NextDouble() * every; start < seconds - 1.5; start += every * (0.6 + random.NextDouble() * 0.8))
            {
                double at = start;
                int repeats = 1 + random.Next(3);
                for (int r = 0; r < repeats; r++)
                    foreach (var (from, to, length, gap) in phrase)
                    {
                        Whistle(d, at, length, from, to, far * 0.11 * (0.5 + 0.5 * level));
                        at += length + gap;
                    }
            }
        }
    }

    /// <summary>One whistled note gliding between two pitches, with a soft start and end.</summary>
    private static void Whistle(double[] d, double start, double length, double fromHz, double toHz, double level)
    {
        int at = (int)(start * SampleRate), count = (int)(length * SampleRate);
        double phase = 0, top = SampleRate * 0.45;
        for (int i = 0; i < count && at + i < d.Length; i++)
        {
            double t = (double)i / count;
            double hz = Math.Min(fromHz + (toHz - fromHz) * t, top);
            phase += 2 * Math.PI * hz / SampleRate;
            double shape = Math.Sin(Math.PI * t);
            // (The overtone only where it fits under half the sample rate: above that it would fold back as a false note.)
            double overtone = hz * 2 < top ? 0.25 * Math.Sin(2 * phase) : 0;
            d[at + i] += (Math.Sin(phase) + overtone) * shape * shape * level;
        }
    }
}
