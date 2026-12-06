namespace GrimesGolf.Core.Course;

/// <summary>
/// Where the things that make a course look lived-in go: a bench and a ball washer beside each tee. They're scenery
/// only (a ball flies through them), so they're kept where a ball has no business: off to the side of the tee and
/// behind the line it's played along, on grass.
/// </summary>
public static class CourseProps
{
    /// <summary>A bench and a ball washer beside a tee. <see cref="Facing"/> is the course heading (radians, 0 = +X) the bench looks along: at the tee.</summary>
    public readonly record struct TeeFurniture(P2 Bench, P2 Washer, double Facing);

    /// <summary>How far off the line of play (the tee's center to where it's aimed) anything stands, at least.</summary>
    public const double ClearOfLine = 5;

    /// <summary>
    /// A spot for the hole's bench and ball washer, or null if there's no clear grass beside the tee. The nearer side
    /// to a cart path is tried first (that's where a group walks on from), a little behind the tee, then further out.
    /// </summary>
    public static TeeFurniture? BesideTee(Hole hole)
    {
        var along = hole.TeeAim - hole.Tee;
        double length = Math.Sqrt(along.X * along.X + along.Z * along.Z);
        if (length < 1) return null;
        along = new P2(along.X / length, along.Z / length);
        var across = new P2(-along.Z, along.X);

        double PathAway(double side) =>
            hole.CartPaths.Count == 0 ? 0 : hole.CartPaths.Min(c => c.DistanceTo(hole.Tee + across * (side * 12)));
        var sides = PathAway(1) <= PathAway(-1) ? new[] { 1.0, -1.0 } : new[] { -1.0, 1.0 };

        foreach (double off in new[] { 7.0, 9.0, 11.0, 14.0 })
            foreach (double side in sides)
                foreach (double back in new[] { 2.0, 5.0, 0.0, 8.0 })
                {
                    var bench = hole.Tee + across * (side * off) - along * back;
                    // The washer stands a couple of steps along from the bench, towards the hole.
                    var washer = bench + along * 2.2;
                    if (!Clear(hole, bench) || !Clear(hole, washer)) continue;
                    // The bench faces the tee, across the line.
                    return new TeeFurniture(bench, washer, Math.Atan2(-across.Z * side, -across.X * side));
                }
        return null;
    }

    /// <summary>Grass with room around it: not on a tee, a path, sand or water, nor right at the edge of one.</summary>
    private static bool Clear(Hole hole, P2 p)
    {
        foreach (var (dx, dz) in new[] { (0.0, 0.0), (1.2, 0.0), (-1.2, 0.0), (0.0, 1.2), (0.0, -1.2) })
            if (hole.LieAt(new P2(p.X + dx, p.Z + dz)) is not (Lie.Rough or Lie.DeepRough)) return false;
        return true;
    }
}
