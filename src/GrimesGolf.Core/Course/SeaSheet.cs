namespace GrimesGolf.Core.Course;

/// <summary>
/// The sea (or a great lake) beside a course as it is drawn over the course's own ground, and so as it plays: one
/// level sheet of water at <see cref="Top"/> over the <see cref="GrimesGolf.Core.Course.Sea"/> found in the land around, with its
/// shore drawn again from the modeled ground where that reaches over the water. The game's <c>Ocean</c> draws this
/// sheet, and <see cref="Hole.LieAt"/> calls any ground it <see cref="Covers"/> water: what the player sees as sea is
/// sea to the ball, a penalty and a replay like any water, and never ground it rolls on under the surface.
/// <para>
/// This is the one place the land around a course (<c>horizon.dem</c>, <c>horizon.cover</c>) changes how it plays,
/// which is why it is in <see cref="CourseFingerprint"/> wherever a course has one.
/// </para>
/// </summary>
public sealed class SeaSheet
{
    /// <summary>
    /// How far above the sea's surveyed height the sheet lies (wu). Surveys flatten the sea to exactly its level, and
    /// the modeled ground keeps that height where it reaches over the water: the sheet has to clear it.
    /// </summary>
    public const double Lift = 0.5;

    /// <summary>How far inland of the mapped shore the sheet is still drawn (wu), for low ground the survey and the land cover disagree about.</summary>
    public const double LandReach = 60;

    /// <summary>The sheet fades in over this much of <see cref="LandReach"/> (wu), and counts as water once half there.</summary>
    public const double LandFade = 12;

    /// <summary>
    /// Where a surveyed line gives the shore (<see cref="Shoreline"/>), the sheet reaches only this far inland of it (wu),
    /// for the few meters a survey of the shore and one of the ground can disagree by.
    /// </summary>
    public const double LineReach = 8;

    /// <summary>And fades in over this much of it (wu).</summary>
    public const double LineFade = 4;

    /// <summary>How far inland of the shore the sheet reaches where a line decides the shore this much (<see cref="Sea.LineWeightAt"/>).</summary>
    public static double ReachFor(double lineWeight) => LandReach + (LineReach - LandReach) * Math.Clamp(lineWeight, 0, 1);

    /// <summary>Over how much of that it fades in.</summary>
    public static double FadeFor(double lineWeight) => LandFade + (LineFade - LandFade) * Math.Clamp(lineWeight, 0, 1);

    /// <summary>How far inland of the mapped shore the modeled ground can move the shore (wu): see <see cref="Find"/>.</summary>
    public const double InlandReach = 120;

    /// <summary>Ground at least this far under the sheet (wu) is under water; the drawn water is clear for the last few centimeters.</summary>
    public const double Shallowest = 0.03;

    /// <summary>How much of the modeled ground has to be clear of the survey's edge for the land around (and its sea) to be drawn (wu).</summary>
    public const double Margin = 500;

    /// <summary>
    /// The most the sheet is raised to meet a surveyed line on a beach (wu): about the most the tide on a US coast
    /// moves between the survey's water and high water (see <see cref="Find"/>).
    /// </summary>
    public const double MostRise = 2.5;

    /// <summary>Ground along a surveyed line no steeper than this (rise over run) is a beach, and the water meets it there.</summary>
    public const double BeachSlope = 0.12;

    /// <summary>A beach counts only with this many points of the line's grid on it (some 80 wu of beach, at one point every 4 wu or so).</summary>
    public const int BeachPoints = 20;

    /// <summary>A surveyed tree standing this near the sheet's water (wu), or in it, isn't kept (<see cref="Course.StandingTrees"/>).</summary>
    public const double TreeMargin = 2;

    /// <summary>
    /// The trees the scenery plants where there's no survey keep this far from the sheet's water (wu): a strand of
    /// open sand and dune above the waterline, where a planted wood would stand on the beach.
    /// </summary>
    public const double PlantedMargin = 12;

    private readonly GeoFrame _frame;
    private readonly Terrain _terrain;
    private readonly Bounds _area;

    private SeaSheet(Sea sea, GeoFrame frame, Terrain terrain, double surface, double step)
    {
        Sea = sea; _frame = frame; _terrain = terrain; Surface = surface; Step = step;
        _area = terrain.Area;
    }

    /// <summary>The open water, with its shore where the modeled ground puts it (cover cells, as <see cref="GrimesGolf.Core.Course.Sea.Find"/> finds them).</summary>
    public Sea Sea { get; }

    /// <summary>
    /// The sea's surveyed height in the course's frame (wu above the terrain's datum), or higher to meet a surveyed
    /// line on a beach (<see cref="Find"/>); the sheet is <see cref="Lift"/> above it.
    /// </summary>
    public double Surface { get; }

    /// <summary>The height of the water's surface (the course's frame).</summary>
    public double Top => Surface + Lift;

    /// <summary>How much lower than the horizon's sea the course's is (wu, never less than 0), for lowering the horizon's sea bed to meet it.</summary>
    public double Step { get; }

    /// <summary>
    /// The sea beside a course, or null if it has none (most don't), or no land around drawn far enough past its
    /// ground to show one. Its surface is put at the height the sea has in <paramref name="terrain"/>, where the
    /// modeled ground reaches over the water: the course's own survey and the horizon's are flown at different states
    /// of the tide and can put the sea a wu or two apart, and it is the beach in front of the player that the water
    /// has to meet. Elsewhere it's the horizon's level. Where a surveyed line runs over a beach, it is raised to the
    /// sand's height along the line (<see cref="BeachHeight"/>, <see cref="MostRise"/> at most). Its shore is drawn back from the course's tees
    /// (<paramref name="teePads"/>, <see cref="TeeGround.ClearOfTees"/>), so there is land round every one, to the eye and
    /// to the ball alike.
    /// </summary>
    public static SeaSheet? Find(Horizon horizon, GeoFrame frame, Terrain terrain, IReadOnlyList<Shape>? teePads = null)
    {
        var area = terrain.Area;
        var h = horizon.Heights;
        var covered = new Bounds(frame.Point(h.South, h.West), frame.Point(h.North, h.East));
        // (The land around is drawn, and the sea with it, only with a good margin of it on every side.)
        if (covered.Min.X > area.Min.X - Margin || covered.Min.Z > area.Min.Z - Margin || covered.Max.X < area.Max.X + Margin || covered.Max.Z < area.Max.Z + Margin)
            return null;
        if (Sea.Find(horizon, frame) is not { } found) return null;
        var sea = found;
        double level = sea.Level - terrain.Datum;
        // The modeled ground's own height for the sea: what most of it has, a little out from the shore.
        var heights = new List<double>();
        for (double x = area.Min.X; x <= area.Max.X; x += 15)
            for (double z = area.Min.Z; z <= area.Max.Z; z += 15)
            {
                var p = new P2(x, z);
                if (sea.ShoreAt(frame.Lat(p), frame.Lon(p)) > 45) heights.Add(terrain.HeightAt(p));
            }
        double surface = level;
        if (heights.Count >= 40)
        {
            heights.Sort();
            surface = heights[heights.Count / 2];
            // And there the shore is the modeled ground's: a cell is sea if most of it is under the sheet. (Not far
            // inland of the mapped shore, though: low ground behind the dunes is not the sea.)
            var mapped = sea;
            sea = mapped.Redrawn((lat, lon) =>
            {
                var p = frame.Point(lat, lon);
                if (p.X < area.Min.X + 15 || p.X > area.Max.X - 15 || p.Z < area.Min.Z + 15 || p.Z > area.Max.Z - 15) return null;
                if (mapped.ShoreAt(lat, lon) < -InlandReach) return null;
                int under = 0;
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                        if (terrain.HeightAt(p + new P2(i * 10, j * 10)) < surface + Lift) under++;
                return under >= 5;
            });
        }
        // Where the course has the coast as a surveyed line, that is the shore, over the modeled ground and a margin
        // round it: smooth, and where the survey of the shore puts it (the cover's cells, eased into, everywhere else).
        // It moves the land cover's own shore: it knows better than the modeled ground where the shore is.
        if (horizon.Cover?.Shoreline is { } line) sea = sea.WithShoreline(line, frame, area.Expand(ShoreField.Margin), found);
        // On a beach the line is where the water meets the sand at high water, but the modeled ground's sea is the
        // water the survey was flown over, often at a lower tide: the sand between is a wide dry flat in front of the
        // line. There the sheet is raised to the height of the sand along the line (never lowered, and never far), so
        // the water reaches the line on the beach, in play and drawn alike.
        if (sea.Line is { } field && BeachHeight(field, terrain) is { } beach)
            surface = Math.Max(surface, Math.Min(beach - Lift, surface + MostRise));
        if (teePads is { Count: > 0 }) sea = TeeGround.ClearOfTees(sea, frame, teePads);
        // Where that is lower than the horizon's sea, the horizon's sea bed is lowered to match (never raised).
        return new SeaSheet(sea, frame, terrain, surface, Math.Max(level - surface, 0));
    }

    /// <summary>
    /// The modeled ground's height along a surveyed line where it runs over a beach (the height a quarter of the line's grid
    /// points on it are lower than, where the line decides the shore and the ground is gentle:
    /// <see cref="BeachSlope"/>), or null where it runs over too little beach to say (cliffs, rocks, a sea wall, or not
    /// over the modeled ground). Not the middle: where the sand at the line is higher, the water stops a few wu short
    /// of it, but where it's lower the water runs on past the line onto the beach (as far as the sheet reaches inland,
    /// <see cref="LineReach"/>), which is the worse of the two for play.
    /// </summary>
    internal static double? BeachHeight(ShoreField field, Terrain terrain)
    {
        var inner = terrain.Area.Expand(-15);
        const double e = ShoreField.Cell;
        var heights = new List<double>();
        for (int i = 0; i < field.CountX; i++)
            for (int j = 0; j < field.CountZ; j++)
            {
                if (field.Weight(i, j) < 0.95 || Math.Abs(field.Shore(i, j)) > ShoreField.Cell / 2) continue;
                var p = field.Origin + new P2(i * ShoreField.Cell, j * ShoreField.Cell);
                if (!inner.Contains(p)) continue;
                double gx = (terrain.HeightAt(p + new P2(e, 0)) - terrain.HeightAt(p - new P2(e, 0))) / (2 * e);
                double gz = (terrain.HeightAt(p + new P2(0, e)) - terrain.HeightAt(p - new P2(0, e))) / (2 * e);
                if (gx * gx + gz * gz > BeachSlope * BeachSlope) continue;
                heights.Add(terrain.HeightAt(p));
            }
        if (heights.Count < BeachPoints) return null;
        heights.Sort();
        return heights[heights.Count / 4];
    }

    /// <summary>
    /// Whether a course point is in the sheet's water or within <paramref name="margin"/> of it (wu): the point itself,
    /// or any of eight round it at that distance.
    /// </summary>
    public bool IsNear(P2 p, double margin)
    {
        // (Well inland of any shore the sheet reaches, nothing near is water: one look settles it.)
        if (_area.Contains(p) && Sea.ShoreAt(_frame.Lat(p), _frame.Lon(p)) < -(LandReach + margin + 1)) return false;
        if (Covers(p)) return true;
        for (int k = 0; k < 8; k++)
        {
            double a = k * Math.PI / 4;
            if (Covers(p + new P2(Math.Cos(a), Math.Sin(a)) * margin)) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether the sheet covers a course point: within its reach of the shore (<see cref="ReachFor"/>: a few wu where a
    /// surveyed line gives the shore, more where only the land cover does), with the ground there under the water's
    /// surface (on the modeled ground; beyond it, wherever the sea is). Land above the water is never covered: the
    /// sheet is level, and runs under it.
    /// </summary>
    public bool Covers(P2 p)
    {
        double lat = _frame.Lat(p), lon = _frame.Lon(p);
        if (!_area.Contains(p)) return Sea.At(lat, lon);
        double weight = Sea.LineWeightAt(lat, lon);
        if (Sea.ShoreAt(lat, lon) < -(ReachFor(weight) - FadeFor(weight) / 2)) return false;
        return _terrain.HeightAt(p) < Top - Shallowest;
    }

    /// <summary>The cells that are sea (rows north to south), for <see cref="CourseFingerprint"/>.</summary>
    internal IEnumerable<bool> Cells()
    {
        for (int y = 0; y < Sea.Height; y++)
            for (int x = 0; x < Sea.Width; x++)
                yield return Sea.IsSea(x, y);
    }
}
