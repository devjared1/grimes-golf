namespace GrimesGolf.Core.Course;

/// <summary>What a crowd does when a shot finishes near it (docs/regional-scenery-plan.md, 2.3).</summary>
public enum CrowdReaction { None, Roar, Applause, Groan, Boo }

/// <summary>A crowd's reaction and how much of it, 0 to 1 (applause for a ball 40 feet away is thinner than for one at 4).</summary>
public readonly record struct CrowdCall(CrowdReaction Reaction, double Level)
{
    public static readonly CrowdCall Quiet = new(CrowdReaction.None, 0);
}

/// <summary>
/// How a crowd beside a hole takes a shot: a roar for a ball holed from off the green or left a few feet away, applause
/// for one on the green (the closer, the more), a groan for an approach that misses it, a boo for one in the water,
/// and nothing for a drive down the fairway or an ordinary putt. Only a crowd within <see cref="Earshot"/> of where
/// the ball finished reacts at all.
/// </summary>
public static class CrowdReactions
{
    /// <summary>How near a crowd a ball must finish for it to care (wu): round the green it sits beside, not the next hole.</summary>
    public const double Earshot = 110;
    /// <summary>A shot left this close is "a few feet": as good as holed, to a crowd (wu, 3 ft).</summary>
    public const double FewFeet = 3 * Units.FeetToWorld;
    /// <summary>A holed putt longer than this is a roar; shorter, a polite hand (wu, 10 ft).</summary>
    public const double LongPutt = 10 * Units.FeetToWorld;
    /// <summary>A putt from further than this left in tap-in range is a good lag (wu, 25 ft); one that stops this close just missed (wu, 2 ft).</summary>
    public const double LongLag = 25 * Units.FeetToWorld, NearMiss = 2 * Units.FeetToWorld;
    /// <summary>A shot from nearer the pin than this was going for the green, so missing it is a groan (wu, 250 yd).</summary>
    public const double Approach = 250 * Units.YardsToWorld;
    /// <summary>A miss further than this from the pin isn't near enough the green to groan at (wu, 45 yd).</summary>
    public const double NearGreen = 45 * Units.YardsToWorld;
    /// <summary>Applause fades out over this far from the pin (wu, 60 ft).</summary>
    private const double ApplauseFades = 60 * Units.FeetToWorld;
    /// <summary>A ball counts as dropped in the cup when it stopped this near the pin (wu): not one tapped in from a gimme.</summary>
    private const double InTheCup = 0.15;

    /// <summary>Whether a crowd at <paramref name="crowd"/> hears about a ball that finished at <paramref name="ball"/>.</summary>
    public static bool InEarshot(P2 crowd, P2 ball) => crowd.DistanceTo(ball) <= Earshot;

    /// <summary>The reaction to a shot that finished as <paramref name="o"/> on <paramref name="hole"/>, in earshot or not.</summary>
    public static CrowdCall Choose(ShotOutcome o, Hole hole) =>
        Choose(o.Holed, o.Rest, o.RestLie, o.Start, hole.LieAt(o.Start), hole.Pin);

    /// <param name="holed">The hole is over and holed (dropped, or tapped in from where it stopped).</param>
    /// <param name="rest">Where the ball stopped (before any drop or relief).</param>
    /// <param name="startLie">Where it was played from: on the green, the shot was a putt.</param>
    public static CrowdCall Choose(bool holed, P2 rest, Lie restLie, P2 start, Lie startLie, P2 pin)
    {
        bool putt = startLie == Lie.Green;
        double left = rest.DistanceTo(pin), from = start.DistanceTo(pin);
        if (holed && left <= InTheCup)
            return putt && from <= LongPutt ? new CrowdCall(CrowdReaction.Applause, 0.4) : new CrowdCall(CrowdReaction.Roar, 1);
        if (restLie == Lie.Water) return new CrowdCall(CrowdReaction.Boo, 1);
        if (!putt && left <= FewFeet && restLie is Lie.Green or Lie.Fringe) return new CrowdCall(CrowdReaction.Roar, 0.8);
        if (putt)
        {
            // A long lag to tap-in range gets a few hands; a makeable putt that just misses, an "ooh"; anything else is
            // the player's own business.
            if (left <= FewFeet && from > LongLag) return new CrowdCall(CrowdReaction.Applause, 0.3);
            if (left <= NearMiss && from > 2) return new CrowdCall(CrowdReaction.Groan, 0.5);
            return CrowdCall.Quiet;
        }
        if (restLie == Lie.Green) return new CrowdCall(CrowdReaction.Applause, Math.Clamp(1 - left / ApplauseFades, 0.25, 1));
        bool goingForIt = from <= Approach;
        if (restLie == Lie.Fringe) return left <= 25 * Units.FeetToWorld ? new CrowdCall(CrowdReaction.Applause, 0.25) : goingForIt ? new CrowdCall(CrowdReaction.Groan, 0.5) : CrowdCall.Quiet;
        if (restLie == Lie.OutOfBounds) return new CrowdCall(CrowdReaction.Groan, 0.8);
        return goingForIt && left <= NearGreen ? new CrowdCall(CrowdReaction.Groan, 0.7) : CrowdCall.Quiet;
    }
}
