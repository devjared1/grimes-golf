namespace GrimesGolf.Core.Course;

/// <summary>
/// The ground a course's tees stand on, and the room kept round them. A tee is a built surface: leveled, whatever the
/// hill it is cut into, and kept clear of trees, props and the sea drawn from the land around, so a golfer stands on
/// level grass with room to swing and a view down the hole.
/// <para>
/// The tee pads are every mapped tee box, and a small round pad wherever a hole is played from with no mapped box under
/// it (the hole's own tee, and its white and red tees: <see cref="TeeBoxes.Colors"/>). <see cref="Terrain.LevelTees"/>
/// makes each one flat at its own mean height and eases it into the ground round it over <see cref="Blend"/>. That is
/// done when the course is built from its files (<see cref="OsmCourse"/>), so every course gets it without being made
/// again, and physics and the drawn ground read the same leveled heights (both read <see cref="Terrain"/>).
/// </para>
/// </summary>
public static class TeeGround
{
    /// <summary>
    /// A tee with no mapped box under it is given a round pad this big (radius, wu): a little more than
    /// <see cref="Hole.TeeBoxRadius"/>, where the ground counts as tee.
    /// </summary>
    public const double PadRadius = 6;

    /// <summary>
    /// The level ground runs this far past a pad's edge (wu): the ground is a grid of heights 2 wu apart, and a point
    /// at the pad's edge is only level if every corner of the grid cell it is in is too (they can be 2.8 wu off).
    /// </summary>
    public const double FlatMargin = 3.5;

    /// <summary>
    /// Past that, the level ground eases into the ground as it was over this many wu (a smooth shoulder: no cliff or
    /// step). Long enough that a tee cut into a steep hill gets a bank, not a wall.
    /// </summary>
    public const double Blend = 8;

    /// <summary>
    /// Where a tee was cut deep into a hill (or built up far off it), the shoulder is longer: six times the most
    /// ground moved on the pad, up to this (wu).
    /// </summary>
    public const double MaxBlend = 24;

    /// <summary>
    /// Steepest bank between two tees side by side (rise per wu): 1 in 3, which a mower can still cut. Tees that
    /// touch share one level.
    /// </summary>
    public const double MaxBank = 0.33;

    /// <summary>
    /// Steepest bank the leveling may make round a tee (rise per wu) where the hill wasn't as steep already: a steeper
    /// one is spread over more ground (<see cref="Terrain.LevelTees"/>).
    /// </summary>
    public const double MaxShoulder = 0.6;

    /// <summary>The same where the bank meets sand or a pond, which keep their own shape up to this.</summary>
    public const double MaxFeatureBank = 0.85;

    /// <summary>How far past a pad's level ground such a bank may be spread (wu).</summary>
    public const double EaseReach = 36;

    /// <summary>The most a pad's level is moved toward a green, bunker or pond too close to it for a bank (wu).</summary>
    public const double MaxShift = 2.5;

    /// <summary>
    /// Greens, bunkers and water keep their own shape: the leveling fades out over this many wu before reaching them
    /// (a tee beside a pond is part of the hole's design, and the pond's level is left alone).
    /// </summary>
    public const double KeepOffFeatures = 2;

    /// <summary>
    /// A pad whose level ground (out to <see cref="FlatMargin"/>) comes within <see cref="KeepOffFeatures"/> of a pond
    /// that lies level is built at least this far above the pond's water (wu): a tee is never below the water beside
    /// it, which the mean of the ground under it can put it where the pond's level was raised to its flat, or the
    /// outline runs onto the tee's own bank.
    /// </summary>
    public const double PondFreeboard = 0.2;

    /// <summary>
    /// No surveyed or planted tree's trunk stands nearer a pad's edge than this (wu), nor nearer than its crown's
    /// reach plus a couple of wu, so no branch hangs over the tee. (A tree the course's landmarks name is kept where
    /// it was put: it is there on purpose.)
    /// </summary>
    public const double TreeClearance = 8;

    /// <summary>A prop (a grandstand, a tent, a tower) is moved back until its footprint is this far from any pad (wu). Rope lines may line a tee.</summary>
    public const double PropClearance = 10;

    /// <summary>Brush, rocks and tufts of desert or dune grass keep this far from a pad (wu): the grass round a tee is mown.</summary>
    public const double ScatterClearance = 5;

    /// <summary>
    /// The sea drawn from the land around a course (scenery: <c>Ocean</c>) keeps this far from a pad (wu), and its surf
    /// with it, so there is land round every tee. Mapped water hazards are the course's and are never moved.
    /// </summary>
    public const double SeaClearance = 15;

    /// <summary>Spots for tees nearer each other than this (wu) share a pad.</summary>
    private const double SameSpot = 3;

    /// <summary>
    /// Every tee pad of these holes: the mapped tee boxes (each once), and a round pad (<see cref="PadRadius"/>) at
    /// each tee a hole can be played from that no mapped box covers.
    /// </summary>
    public static IReadOnlyList<Shape> Pads(IReadOnlyList<Hole> holes)
    {
        var pads = new List<Shape>();
        var seen = new HashSet<Shape>(ReferenceEqualityComparer.Instance);
        foreach (var h in holes)
            foreach (var t in h.Tees)
                if (seen.Add(t)) pads.Add(t);
        int mapped = pads.Count;
        foreach (var h in holes)
        {
            var spots = new List<P2> { h.Tee };
            try { spots.AddRange(TeeBoxes.Colors(h, holes).Select(o => o.At)); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { }
            foreach (var at in spots)
            {
                bool covered = false;
                for (int i = 0; i < pads.Count && !covered; i++)
                    covered = i < mapped ? pads[i].DistanceTo(at) <= 0.5 : ((Ellipse)pads[i]).Center.DistanceTo(at) < SameSpot;
                if (!covered) pads.Add(new Ellipse(at, PadRadius, PadRadius));
            }
        }
        return pads;
    }

    /// <summary>Distance from the nearest pad's edge (negative inside one); +∞ if there are none.</summary>
    public static double DistanceTo(IReadOnlyList<Shape> pads, P2 p)
    {
        double best = double.PositiveInfinity;
        foreach (var pad in pads)
        {
            var b = pad.Box;
            double dx = Math.Max(Math.Max(b.Min.X - p.X, p.X - b.Max.X), 0), dz = Math.Max(Math.Max(b.Min.Z - p.Z, p.Z - b.Max.Z), 0);
            if (dx * dx + dz * dz >= best * best && best >= 0) continue;
            best = Math.Min(best, pad.DistanceTo(p));
        }
        return best;
    }

    /// <summary>Whether a point is within <paramref name="margin"/> of a pad (or on one).</summary>
    public static bool IsNear(IReadOnlyList<Shape> pads, P2 p, double margin)
    {
        foreach (var pad in pads)
            if (pad.IsNear(p, margin)) return true;
        return false;
    }

    /// <summary>
    /// The sea from the land around (<see cref="Sea"/>, scenery), with its shore drawn back to leave land within
    /// <see cref="SeaClearance"/> of every tee pad: each of its cells whose middle is nearer a pad than that (and half
    /// a cell, as the cells are tens of wu across) is land. The shore and its surf move back with it.
    /// </summary>
    public static Sea ClearOfTees(Sea sea, GeoFrame frame, IReadOnlyList<Shape> pads)
    {
        if (pads.Count == 0) return sea;
        double cell = Math.Max((sea.North - sea.South) / sea.Height * frame.UnitsPerDegreeLat, (sea.East - sea.West) / sea.Width * frame.UnitsPerDegreeLon);
        double reach = SeaClearance + cell * 0.71;
        var box = pads.Select(p => p.Box).Aggregate((a, b) => a.Union(b)).Expand(reach);
        // (Only where a tee is by the sea: elsewhere the sea is as it was.)
        if (!pads.Any(p => sea.ShoreAt(frame.Lat(p.Box.Center), frame.Lon(p.Box.Center)) > -(reach + 200))) return sea;
        var cleared = sea.Redrawn((lat, lon) =>
        {
            var p = frame.Point(lat, lon);
            return box.Contains(p) && IsNear(pads, p, reach) ? false : null;
        });
        // Where a surveyed line gives the shore (Sea.Line), it is drawn back smoothly instead: never nearer a pad than
        // the clearance plus the little way inland the sheet still reaches (SeaSheet.ReachFor).
        // (Further out that lets go smoothly, long before the pads are too far off to ask about: where it stopped short,
        // the distance from the shore jumped, and the water's color and surf with it, along a ruled line out at sea.)
        var near = box.Expand(200);
        return cleared.KeptBack((p, weight) =>
        {
            if (!near.Contains(p)) return double.PositiveInfinity;
            double most = DistanceTo(pads, p) - SeaClearance - SeaSheet.ReachFor(weight), past = Math.Max(most - 20, 0);
            return most + past * past / 20;
        }, -(SeaClearance + SeaSheet.LandReach + 1));
    }

    /// <summary>
    /// How far a pad is from the sea (wu, from its edge; negative if the sea is over part of it), measured round its
    /// outline against the sea's shore.
    /// </summary>
    public static double SeaDistance(Sea sea, GeoFrame frame, Shape pad)
    {
        IReadOnlyList<P2> outline = pad switch
        {
            Polygon poly => poly.Points,
            Ellipse e => e.Outline(16),
            _ => new[] { pad.Box.Min, pad.Box.Max, new P2(pad.Box.Min.X, pad.Box.Max.Z), new P2(pad.Box.Max.X, pad.Box.Min.Z) },
        };
        return outline.Min(p => -sea.ShoreAt(frame.Lat(p), frame.Lon(p)));
    }

    /// <summary>
    /// Where something whose middle is at <paramref name="p"/> and which reaches <paramref name="reach"/> wu round it has
    /// to be moved to for its edge to be <paramref name="clearance"/> from every pad: straight away from the nearest
    /// pad, as little as that takes; <paramref name="p"/> itself if it is clear already.
    /// </summary>
    public static P2 PushedClear(IReadOnlyList<Shape> pads, P2 p, double reach, double clearance)
    {
        double want = reach + clearance;
        for (int step = 0; step < 8; step++)
        {
            double d = DistanceTo(pads, p);
            if (d >= want - 0.01) return p;
            // Away from the pads: the way the distance grows fastest (it is the distance to an edge, so it always grows somewhere).
            const double e = 0.5;
            var away = new P2(DistanceTo(pads, p + new P2(e, 0)) - DistanceTo(pads, p - new P2(e, 0)),
                              DistanceTo(pads, p + new P2(0, e)) - DistanceTo(pads, p - new P2(0, e)));
            if (away.Length < 1e-9) away = new P2(1, 0);
            p += away * ((want - d + 0.05) / away.Length);
        }
        return p;
    }
}
