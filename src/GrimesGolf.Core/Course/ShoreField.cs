namespace GrimesGolf.Core.Course;

/// <summary>
/// A <see cref="Sea"/>'s shore where a <see cref="Shoreline"/> says where it is: the distance from the shore (wu,
/// positive out on the water, as <see cref="Sea.ShoreAt"/>) on a grid every <see cref="Cell"/> wu over the course's
/// ground and a margin round it, blended between points, so the sea's edge follows the surveyed line, smooth, instead
/// of the land cover's 30 m steps. Play (<see cref="SeaSheet.Covers"/>) and the drawn sea (<c>Ocean</c>) both read it
/// through the one <see cref="Sea"/>.
/// <para>
/// The line moves the cover's shore, but never far (<see cref="MaxShift"/>): a survey's line round a fish pond or up
/// a creek the cover calls land doesn't make them sea. Away from any line (past <see cref="Band"/>) and near the
/// grid's own edge (<see cref="EdgeBlend"/>) the distance eases back into the cover's, so there is no seam, and
/// <see cref="Weight"/> says how much the line decides it: 1 near a line, 0 where the cover's shore stands.
/// </para>
/// </summary>
public sealed class ShoreField
{
    /// <summary>The grid's spacing (wu). The line is good to a few meters; this is finer than that.</summary>
    public const double Cell = 4;

    /// <summary>How far from the line it decides the shore (wu); past three fifths of this it hands over to the cover's.</summary>
    public const double Band = 120;

    /// <summary>How far the line can move the cover's shore (wu): three of its cells.</summary>
    public const double MaxShift = 90;

    /// <summary>How far past the course's ground the grid reaches (wu): the modeled ground, the collar the land around starts with, and some.</summary>
    public const double Margin = 250;

    /// <summary>Over this much of the grid's edge (wu) the distance eases back into the cover's.</summary>
    public const double EdgeBlend = 80;

    /// <summary>Past the end of a line that stops (where the survey or the cover can't say which side is the water), over this far (wu) the distance eases back into the cover's.</summary>
    public const double EndBlend = 40;

    private readonly float[] _shore, _weight;

    private ShoreField(GeoFrame frame, P2 origin, int countX, int countZ, float[] shore, float[] weight)
    {
        Frame = frame; Origin = origin; CountX = countX; CountZ = countZ; _shore = shore; _weight = weight;
    }

    /// <summary>The course's frame, which the grid is laid out in.</summary>
    public GeoFrame Frame { get; }

    /// <summary>The grid's first point (course coordinates); the others are <see cref="Cell"/> on along X and Z.</summary>
    public P2 Origin { get; }

    /// <summary>Points along X (north) and along Z (east).</summary>
    public int CountX { get; }
    public int CountZ { get; }

    /// <summary>The ground the grid covers (course coordinates).</summary>
    public Bounds Area => new(Origin, Origin + new P2((CountX - 1) * Cell, (CountZ - 1) * Cell));

    /// <summary>The distance from the shore at a grid point (index along X, along Z).</summary>
    public float Shore(int i, int j) => _shore[i * CountZ + j];

    /// <summary>How much the line decides the shore at a grid point (0..1).</summary>
    public float Weight(int i, int j) => _weight[i * CountZ + j];

    public bool Contains(P2 p) => Area.Contains(p);

    /// <summary>The distance from the shore at a course point inside <see cref="Area"/>, blended between grid points.</summary>
    public double ShoreAt(P2 p) => Blend(_shore, p);

    /// <summary>How much the line decides the shore at a course point inside <see cref="Area"/> (0..1).</summary>
    public double WeightAt(P2 p) => Blend(_weight, p);

    private double Blend(float[] v, P2 p)
    {
        double fx = Math.Clamp((p.X - Origin.X) / Cell, 0, CountX - 1), fz = Math.Clamp((p.Z - Origin.Z) / Cell, 0, CountZ - 1);
        int i = Math.Min((int)fx, CountX - 2), j = Math.Min((int)fz, CountZ - 2);
        double tx = fx - i, tz = fz - j;
        int k = i * CountZ + j;
        double a = v[k] + (v[k + 1] - v[k]) * tz;
        double b = v[k + CountZ] + (v[k + CountZ + 1] - v[k + CountZ]) * tz;
        return a + (b - a) * tx;
    }

    /// <summary>
    /// The same with the shore drawn back wherever <paramref name="limit"/> (given a point and the <see cref="Weight"/>
    /// there) is lower: the distance from the shore is never more than it, so the land reaches at least that far.
    /// Points already further inland than <paramref name="from"/> are left as they are, without asking.
    /// </summary>
    internal ShoreField KeptBack(Func<P2, double, double> limit, double from)
    {
        var shore = (float[])_shore.Clone();
        for (int i = 0; i < CountX; i++)
            for (int j = 0; j < CountZ; j++)
            {
                int k = i * CountZ + j;
                if (shore[k] < from) continue;
                double most = limit(Origin + new P2(i * Cell, j * Cell), _weight[k]);
                if (most < shore[k]) shore[k] = (float)most;
            }
        return new ShoreField(Frame, Origin, CountX, CountZ, shore, _weight);
    }

    /// <summary>The grid's values rounded to centimeters, for <see cref="CourseFingerprint"/>.</summary>
    internal IEnumerable<int> Values()
    {
        for (int k = 0; k < _shore.Length; k++)
        {
            yield return (int)Math.Round(_shore[k] * 100);
            yield return (int)Math.Round(_weight[k] * 100);
        }
    }

    /// <summary>
    /// The shore <paramref name="line"/> gives <paramref name="sea"/> over <paramref name="area"/> (course coordinates;
    /// only where the line was fetched for), or null if the line doesn't reach it. <paramref name="sea"/> is the cover's
    /// sea, which it eases into and doesn't move far from.
    /// </summary>
    internal static ShoreField? Build(Shoreline line, Sea sea, GeoFrame frame, Bounds area)
    {
        var fetched = new Bounds(frame.Point(line.South, line.West), frame.Point(line.North, line.East));
        var box = new Bounds(new P2(Math.Max(area.Min.X, fetched.Min.X), Math.Max(area.Min.Z, fetched.Min.Z)),
                             new P2(Math.Min(area.Max.X, fetched.Max.X), Math.Min(area.Max.Z, fetched.Max.Z)));
        if (box.Max.X - box.Min.X < 4 * Cell || box.Max.Z - box.Min.Z < 4 * Cell) return null;
        int nx = (int)((box.Max.X - box.Min.X) / Cell) + 1, nz = (int)((box.Max.Z - box.Min.Z) / Cell) + 1;
        var origin = box.Min;

        // The line's segments near the grid, filed by buckets of the ground for looking up the nearest.
        var segments = new List<(P2 A, P2 B, int Line, int Index)>();
        var points = new List<P2[]>();
        var reach = box.Expand(Band + 1);
        for (int l = 0; l < line.Lines.Count; l++)
        {
            var src = line.Lines[l];
            var pts = new P2[src.Count];
            for (int k = 0; k < src.Count; k++) pts[k] = frame.Point(src[k].Lat, src[k].Lon);
            points.Add(pts);
            for (int k = 1; k < pts.Length; k++)
            {
                var a = pts[k - 1]; var b = pts[k];
                if (Math.Max(a.X, b.X) < reach.Min.X || Math.Min(a.X, b.X) > reach.Max.X || Math.Max(a.Z, b.Z) < reach.Min.Z || Math.Min(a.Z, b.Z) > reach.Max.Z) continue;
                segments.Add((a, b, l, k - 1));
            }
        }
        if (segments.Count == 0) return null;
        const double bucket = 32;
        int bx = (int)Math.Ceiling((reach.Max.X - reach.Min.X) / bucket) + 1, bz = (int)Math.Ceiling((reach.Max.Z - reach.Min.Z) / bucket) + 1;
        var buckets = new List<int>?[bx * bz];
        for (int s = 0; s < segments.Count; s++)
        {
            var (a, b, _, _) = segments[s];
            int x0 = Math.Clamp((int)((Math.Min(a.X, b.X) - reach.Min.X) / bucket), 0, bx - 1), x1 = Math.Clamp((int)((Math.Max(a.X, b.X) - reach.Min.X) / bucket), 0, bx - 1);
            int z0 = Math.Clamp((int)((Math.Min(a.Z, b.Z) - reach.Min.Z) / bucket), 0, bz - 1), z1 = Math.Clamp((int)((Math.Max(a.Z, b.Z) - reach.Min.Z) / bucket), 0, bz - 1);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    (buckets[x * bz + z] ??= []).Add(s);
        }

        var shore = new float[nx * nz];
        var weight = new float[nx * nz];
        int span = (int)Math.Ceiling(Band / bucket);
        System.Threading.Tasks.Parallel.For(0, nx, i =>
        {
            for (int j = 0; j < nz; j++)
            {
                var p = origin + new P2(i * Cell, j * Cell);
                double cover = sea.CoverShoreAt(frame.Lat(p), frame.Lon(p));
                double value = cover, w = 0;
                if (Math.Abs(cover) < MaxShift + Band && Nearest(p) is { } near)
                {
                    // (Handed over to the cover far from the line, and off the end of one that stops short.)
                    double t = Math.Max(Smooth((near.Distance - Band * 0.6) / (Band * 0.4)), Smooth(near.Past / EndBlend));
                    double lined = Math.Clamp(near.Signed, cover - MaxShift, cover + MaxShift);
                    value = lined + (cover - lined) * t;
                    w = 1 - t;
                }
                // (Eased into the cover's shore at the grid's edge, so the two meet without a seam.)
                double edge = Math.Min(Math.Min(i, nx - 1 - i), Math.Min(j, nz - 1 - j)) * Cell;
                double e = Smooth(1 - edge / EdgeBlend);
                value += (cover - value) * e;
                w *= 1 - e;
                shore[i * nz + j] = (float)value;
                weight[i * nz + j] = (float)w;
            }
        });
        return new ShoreField(frame, origin, nx, nz, shore, weight);

        static double Smooth(double t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }

        // The nearest point of the line within the band, and its distance signed by side: positive on the water (its
        // right). Where the nearest point is a corner, which side is the water depends on which way the line turns there;
        // where it's the end of a line that stops, also how far past the end the point is.
        (double Distance, double Signed, double Past)? Nearest(P2 p)
        {
            int cx = (int)((p.X - reach.Min.X) / bucket), cz = (int)((p.Z - reach.Min.Z) / bucket);
            double best = Band;
            int found = -1;
            double along = 0;
            for (int x = Math.Max(cx - span, 0); x <= Math.Min(cx + span, bx - 1); x++)
                for (int z = Math.Max(cz - span, 0); z <= Math.Min(cz + span, bz - 1); z++)
                {
                    if (buckets[x * bz + z] is not { } list) continue;
                    foreach (int s in list)
                    {
                        var (a, b, _, _) = segments[s];
                        var ab = b - a;
                        double len2 = ab.X * ab.X + ab.Z * ab.Z;
                        double t = len2 < 1e-12 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Z - a.Z) * ab.Z) / len2, 0, 1);
                        double d = (a + ab * t).DistanceTo(p);
                        if (d < best || (d == best && found >= 0 && s < found)) { best = d; found = s; along = t; }
                    }
                }
            if (found < 0) return null;
            var seg = segments[found];
            var pts = points[seg.Line];
            bool closed = pts.Length > 3 && pts[0] == pts[^1];
            bool water;
            double past = 0;
            if (along <= 0 && seg.Index > 0) water = Corner(pts[seg.Index - 1], pts[seg.Index], pts[seg.Index + 1], p);
            else if (along >= 1 && seg.Index + 2 < pts.Length) water = Corner(pts[seg.Index], pts[seg.Index + 1], pts[seg.Index + 2], p);
            else if (along <= 0 && closed) water = Corner(pts[^2], pts[0], pts[1], p);
            else if (along >= 1 && closed) water = Corner(pts[^2], pts[^1], pts[1], p);
            else
            {
                water = Right(seg.A, seg.B, p);
                // (How far past the end of a line that stops: out there it no longer says which side is which.)
                var ab = seg.B - seg.A;
                double l = ab.Length;
                if (l > 1e-9 && along <= 0) past = -((p.X - seg.A.X) * ab.X + (p.Z - seg.A.Z) * ab.Z) / l;
                else if (l > 1e-9 && along >= 1) past = ((p.X - seg.B.X) * ab.X + (p.Z - seg.B.Z) * ab.Z) / l;
            }
            return (best, water ? best : -best, Math.Max(past, 0));
        }

        // Whether p is on the right of the line from a toward b (as seen on a map, north up).
        static bool Right(P2 a, P2 b, P2 p) => Cross(b - a, p - a) < 0;
        // (Positive where v is counterclockwise of u on a map: X is north and Z east.)
        static double Cross(P2 u, P2 v) => u.Z * v.X - u.X * v.Z;
        static bool Corner(P2 a, P2 v, P2 b, P2 p)
        {
            bool first = Right(a, v, p), second = Right(v, b, p);
            double turn = Cross(v - a, b - v);
            // Turning right, the water is inside the corner (right of both); turning left, it's outside (right of either).
            return turn < 0 ? first && second : turn > 0 ? first || second : first;
        }
    }
}
