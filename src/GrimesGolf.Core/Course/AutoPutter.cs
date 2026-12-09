namespace GrimesGolf.Core.Course;

/// <summary>
/// Auto-putting: how a putt nobody strikes is struck. There are no circles and no table of putts by distance. Each
/// putt is read as the game reads any putt (the aim and pace that hole it, slope and break included), struck the way
/// a decent club golfer would strike it (a little off line, a little off pace, and further off the more it breaks),
/// and rolled over the real green. So a 30-footer is usually two putts, sometimes one and now and then three; a
/// downhill slider is harder than a flat putt of the same length; and a ball close to the hole is as good as in.
/// <para>
/// What's fixed: inside <see cref="TapInUnits"/> the putt is given, and nobody takes more than <see cref="MaxPutts"/>
/// (the last is given wherever the ball is). The errors come from random numbers fixed by the shot that reached the
/// green, so a replay, or another PC online, sees the same putts.
/// </para>
/// </summary>
public static class AutoPutter
{
    /// <summary>A putt this close (2 ft) is given: nobody misses for the player from here.</summary>
    public const double TapInUnits = 2 * Units.FeetToWorld;

    /// <summary>The most putts auto-putting takes: the third is given.</summary>
    public const int MaxPutts = 3;

    /// <summary>How far off the read's line a putt starts (standard deviation, degrees).</summary>
    public const double AimSigmaDegrees = 2.2;

    /// <summary>How much of the putt's break is misjudged (standard deviation, as a share of the break allowed for).</summary>
    public const double BreakSigma = 0.25;

    /// <summary>How far off the read's roll the pace is (standard deviation, as a share of the distance the putt would roll).</summary>
    public const double PaceSigma = 0.10;

    /// <summary>The pace is never this far out, however the numbers fall (shares of the read's roll).</summary>
    private const double PaceMin = 0.7, PaceMax = 1.35;

    /// <summary>
    /// The putt as struck. <paramref name="readHeading"/> and <paramref name="readSpeed"/> are the perfect putt (the
    /// read); <paramref name="straightHeading"/> is the line straight at the hole, so the difference is the break.
    /// </summary>
    public static (double Heading, double Speed) Strike(double readHeading, double straightHeading, double readSpeed, Random random)
    {
        double breakRad = Math.IEEERemainder(readHeading - straightHeading, 2 * Math.PI);
        double heading = readHeading + Gauss(random) * AimSigmaDegrees * Math.PI / 180 + Gauss(random) * BreakSigma * breakRad;
        // A ball rolls as far as the square of its speed: so many percent of roll is half as many of speed.
        double roll = Math.Clamp(1 + Gauss(random) * PaceSigma, PaceMin, PaceMax);
        return (heading, readSpeed * Math.Sqrt(roll));
    }

    /// <summary>A number from the standard normal distribution (Box-Muller).</summary>
    private static double Gauss(Random random)
    {
        double u = 1 - random.NextDouble(), v = random.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v);
    }

    /// <summary>"Holed from 14 ft", "2 putts from 34 ft (the first to 3 ft)": what the putts were, for the result line.</summary>
    public static string Describe(double fromUnits, IReadOnlyList<double> leftUnits, int putts)
    {
        string from = Feet(fromUnits);
        if (putts == 1) return fromUnits <= TapInUnits ? $"Tapped in from {from}" : $"Holed from {from}";
        string first = leftUnits.Count > 0 ? $" (the first to {Feet(leftUnits[0])})" : "";
        return $"{putts} putts from {from}{first}";
    }

    private static string Feet(double units)
    {
        double feet = units / Units.FeetToWorld;
        return feet < 1.5 ? "1 ft" : $"{feet:0} ft";
    }
}
