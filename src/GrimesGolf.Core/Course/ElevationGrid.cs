using System.IO.Compression;

namespace GrimesGolf.Core.Course;

/// <summary>
/// Ground heights on a latitude/longitude grid, read from the app's .dem format (made by
/// <c>tools/fetch-elevation.ps1</c> from USGS 3DEP data): gzipped, "SQDEM1", width, height, west/south/east/north
/// edges (degrees), base elevation (wu), then per row (north to south) the heights above the base in hundredths of a world unit,
/// delta-encoded along the row as int16. "SQDEM2" is the same with the size of a count (wu) after the base: tenths, for
/// the land around a course beside mountains, whose heights span more than the 655 wu that hundredths reach.
/// </summary>
public sealed class ElevationGrid
{
    private readonly ushort[] _hundredths;   // counts above the base, each _step high (hundredths, but for SQDEM2)
    private readonly double _step;

    private ElevationGrid(int width, int height, double west, double south, double east, double north, float baseUnits, ushort[] hundredths, double step = 0.01)
    {
        _step = step;
        Width = width; Height = height; West = west; South = south; East = east; North = north; BaseUnits = baseUnits;
        _hundredths = hundredths;
    }

    public int Width { get; }
    public int Height { get; }
    public double West { get; }
    public double South { get; }
    public double East { get; }
    public double North { get; }
    /// <summary>Lowest height in the grid (wu above sea level).</summary>
    public float BaseUnits { get; }

    public static ElevationGrid Load(Stream stream)
    {
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var r = new BinaryReader(new BufferedStream(gz, 1 << 16));
        string kind = System.Text.Encoding.ASCII.GetString(r.ReadBytes(6));
        if (kind is not ("SQDEM1" or "SQDEM2")) throw new InvalidDataException("Not a .dem elevation file.");
        int width = r.ReadInt32(), height = r.ReadInt32();
        double west = r.ReadDouble(), south = r.ReadDouble(), east = r.ReadDouble(), north = r.ReadDouble();
        float baseUnits = r.ReadSingle();
        double step = kind == "SQDEM2" ? r.ReadSingle() : 0.01;
        if (!(step > 0 && step <= 10)) throw new InvalidDataException("Bad .dem height step.");
        if (width <= 1 || height <= 1 || (long)width * height > 64_000_000) throw new InvalidDataException("Bad .dem size.");

        var hundredths = new ushort[width * height];
        var row = new byte[width * 2];
        for (int y = 0; y < height; y++)
        {
            r.BaseStream.ReadExactly(row);
            int v = 0;
            for (int x = 0; x < width; x++)
            {
                v += (short)(row[2 * x] | row[2 * x + 1] << 8);
                hundredths[y * width + x] = (ushort)v;
            }
        }
        return new ElevationGrid(width, height, west, south, east, north, baseUnits, hundredths, step);
    }

    public bool Covers(double lat, double lon) => lat >= South && lat <= North && lon >= West && lon <= East;

    /// <summary>Height (wu above sea level) at a point, interpolated between cell centers; clamped at the edges.</summary>
    public double At(double lat, double lon)
    {
        double fx = (lon - West) / (East - West) * Width - 0.5;
        double fy = (North - lat) / (North - South) * Height - 0.5;
        fx = Math.Clamp(fx, 0, Width - 1.000001);
        fy = Math.Clamp(fy, 0, Height - 1.000001);
        int x = (int)fx, y = (int)fy;
        double tx = fx - x, ty = fy - y;
        double Hundredths(int cx, int cy) => _hundredths[cy * Width + cx];
        double top = Hundredths(x, y) * (1 - tx) + Hundredths(x + 1, y) * tx;
        double bottom = Hundredths(x, y + 1) * (1 - tx) + Hundredths(x + 1, y + 1) * tx;
        return BaseUnits + (top * (1 - ty) + bottom * ty) * _step;
    }
}

/// <summary>
/// The ground of a mapped course in its own frame (world units, X north, Z east around the course origin): a regular grid
/// of heights relative to <see cref="Datum"/> (the height at the course origin), resampled from an
/// <see cref="ElevationGrid"/> and smoothed (lightly everywhere, more on greens, where lidar noise would otherwise
/// read as bumps), with bunkers dug in and ponds given a level surface over a carved bed. Physics and the rendered
/// ground both use this grid, so the ball sits on what you see.
/// </summary>
public sealed class Terrain
{
    private readonly float[] _h;
    private readonly Dictionary<Shape, double> _waterLevels = new(ReferenceEqualityComparer.Instance);

    /// <summary>A flat or synthetic terrain from a height function (tests, tools).</summary>
    public Terrain(Bounds area, double cell, Func<P2, double> height)
    {
        Cell = cell;
        Origin = area.Min;
        CountX = (int)Math.Ceiling((area.Max.X - area.Min.X) / cell) + 1;
        CountZ = (int)Math.Ceiling((area.Max.Z - area.Min.Z) / cell) + 1;
        _h = new float[CountX * CountZ];
        for (int i = 0; i < CountX; i++)
            for (int j = 0; j < CountZ; j++)
                _h[i * CountZ + j] = (float)height(Point(i, j));
    }

    /// <summary>
    /// Samples <paramref name="grid"/> over <paramref name="area"/> (course coordinates; the projection is the
    /// importer's: lat = lat0 + X / unitsPerDegreeLat, lon = lon0 + Z / unitsPerDegreeLon).
    /// </summary>
    public Terrain(ElevationGrid grid, double lat0, double lon0, double unitsPerDegreeLat, double unitsPerDegreeLon,
                   Bounds area, IReadOnlyList<Shape> greens, IReadOnlyList<Shape>? bunkers = null, IReadOnlyList<Shape>? water = null,
                   double cell = 2.0)
        : this(area, cell, p => grid.At(lat0 + p.X / unitsPerDegreeLat, lon0 + p.Z / unitsPerDegreeLon))
    {
        Datum = grid.At(lat0, lon0);
        for (int k = 0; k < _h.Length; k++) _h[k] -= (float)Datum;
        SourceCell = Math.Min((grid.North - grid.South) / grid.Height * unitsPerDegreeLat, (grid.East - grid.West) / grid.Width * unitsPerDegreeLon);

        // Light smoothing everywhere (~2 yd) takes out lidar noise. (The ponds read the ground as it was before it.)
        var raw = water is { Count: > 0 } ? (float[])_h.Clone() : null;
        Blur(_h, 1, 2);
        Sculpt(greens, bunkers ?? Array.Empty<Shape>(), water ?? Array.Empty<Shape>(), true, raw);
    }

    /// <summary>Size (wu) of the elevation data's cells the ground was sampled from; 0 for synthetic terrain.</summary>
    public double SourceCell { get; }

    /// <summary>
    /// Shapes the built features into the ground: greens first, then bunkers (kept off the greens), then ponds.
    /// <paramref name="shapeGreens"/> false leaves the greens as they are (a made-up green's contours are already as
    /// designed), though bunkers still keep clear of them.
    /// </summary>
    public void Sculpt(IReadOnlyList<Shape> greens, IReadOnlyList<Shape> bunkers, IReadOnlyList<Shape> water, bool shapeGreens = true) =>
        Sculpt(greens, bunkers, water, shapeGreens, null);

    /// <param name="raw">The ground as sampled, before any smoothing (null: as it is now).</param>
    private void Sculpt(IReadOnlyList<Shape> greens, IReadOnlyList<Shape> bunkers, IReadOnlyList<Shape> water, bool shapeGreens, float[]? raw)
    {
        if (water.Count > 0) raw ??= (float[])_h.Clone();
        if (shapeGreens) foreach (var g in greens) ShapeGreen(g);
        foreach (var b in bunkers) ShapeBunker(b, greens);
        var raises = new List<(Shape, double, List<P2>, double)>();
        foreach (var w in water) ShapePond(w, raw!, raises);
        RaiseBanks(raises, water);
    }

    /// <summary>What each pond's level was worked out from (for <c>CourseTool ponds</c>).</summary>
    internal List<PondSurvey> Ponds { get; } = new();

    /// <summary>
    /// The level surface of a pond (wu, same datum as the heights), or null for water that follows the ground
    /// (creeks, ditches, and water too big or too sloped to sit level).
    /// </summary>
    public double? WaterLevel(Shape water) => _waterLevels.TryGetValue(water, out var level) ? level : null;

    /// <summary>Visits the grid points within <paramref name="margin"/> of a shape, with their distance from its edge (negative inside).</summary>
    private void Around(Shape shape, double margin, Action<int, double> visit)
    {
        var b = shape.Box.Expand(margin);
        int i0 = Math.Max(0, (int)((b.Min.X - Origin.X) / Cell)), i1 = Math.Min(CountX - 1, (int)Math.Ceiling((b.Max.X - Origin.X) / Cell));
        int j0 = Math.Max(0, (int)((b.Min.Z - Origin.Z) / Cell)), j1 = Math.Min(CountZ - 1, (int)Math.Ceiling((b.Max.Z - Origin.Z) / Cell));
        // Only the inside of an outline: a row of the grid at a time, from where it crosses the outline (and a point
        // either side, to be sure). A pond round a piece of land is a thin ring in a big box, and measuring every
        // point of the box against all of its shore takes a minute.
        var rings = margin <= 0 && shape is Polygon poly ? poly.Holes.Select(h => h.Points).Prepend(poly.Points).ToList() : null;
        var crossings = new List<double>();
        for (int i = i0; i <= i1; i++)
        {
            if (rings == null)
            {
                Row(i, j0, j1);
                continue;
            }
            double x = Origin.X + i * Cell;
            crossings.Clear();
            foreach (var pts in rings)
                for (int k = 0, m = pts.Count - 1; k < pts.Count; m = k++)
                {
                    P2 a = pts[k], c = pts[m];
                    if ((a.X > x) != (c.X > x)) crossings.Add(a.Z + (x - a.X) / (c.X - a.X) * (c.Z - a.Z));
                }
            crossings.Sort();
            int done = j0 - 1;
            for (int k = 0; k + 1 < crossings.Count; k += 2)
            {
                int from = Math.Max(done + 1, (int)Math.Floor((crossings[k] - Origin.Z) / Cell) - 1);
                int to = Math.Min(j1, (int)Math.Ceiling((crossings[k + 1] - Origin.Z) / Cell) + 1);
                Row(i, from, to);
                done = Math.Max(done, to);
            }
        }

        void Row(int i, int from, int to)
        {
            for (int j = from; j <= to; j++)
            {
                double d = shape.DistanceTo(Point(i, j));
                if (d < margin) visit(i * CountZ + j, d);
            }
        }
    }

    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>
    /// Digs a bunker in: a sand floor below the surrounding ground (deeper for bigger bunkers), reached down a face a
    /// couple of world units wide, with a low grass lip around it that stands up more on the side facing a green.
    /// Neither the lip nor the dig touches a green or its fringe.
    /// </summary>
    private void ShapeBunker(Shape bunker, IReadOnlyList<Shape> greens)
    {
        const double face = 2.5, lipWidth = 3, lipLow = 0.1, lipHigh = 0.35, greenReach = 12;
        var box = bunker.Box;
        double size = Math.Min(box.Max.X - box.Min.X, box.Max.Z - box.Min.Z);
        double depth = Math.Clamp(0.4 + 0.03 * size, 0.5, 1.1);
        var nearGreens = greens.Where(g => g.IsNear(box.Center, Math.Max(box.Max.X - box.Min.X, box.Max.Z - box.Min.Z) + greenReach)).ToList();
        Around(bunker, lipWidth, (idx, d) =>
        {
            var p = Point(idx / CountZ, idx % CountZ);
            double toGreen = nearGreens.Count == 0 ? double.MaxValue : nearGreens.Min(g => g.DistanceTo(p));
            if (toGreen <= Hole.FringeWidth + 0.5) return;
            double lip = lipLow + (lipHigh - lipLow) * Smooth(1 - toGreen / greenReach);
            // The lip peaks at the edge, falling away outside and (sooner) down the face inside.
            double lipShape = d >= 0 ? 1 - Smooth(d / lipWidth) : 1 - Smooth(-d / (face * 0.6));
            double dig = d < 0 ? depth * Smooth(-d / face) : 0;
            // Fade the lip out just before a fringe so the step never reaches the putting surface.
            double keep = Smooth((toGreen - Hole.FringeWidth - 0.5) / 2);
            _h[idx] += (float)((lip * lipShape - dig) * keep);
        });
    }

    // How a pond's level is found (see ShapePond).
    private const double PondFreeboard = 0.1;
    /// <summary>How much deeper than its edge a pond's bed is carved (wu), over how far in from its outline (wu).</summary>
    private const double PondBed = 1.2, PondShelf = 5;
    /// <summary>Most a pond is carved below its level (beyond, it follows the ground), wu.</summary>
    private const double PondMaxCarve = 3;
    /// <summary>The flat inside a pond: grid points this far inside its outline (wu) ...</summary>
    internal const double FlatCore = 3;
    /// <summary>... at least this many of them ...</summary>
    internal const int FlatMinCore = 6;
    /// <summary>... and this share of them within this much (wu) of one height.</summary>
    internal const double FlatShare = 0.6, FlatTolerance = 0.02;
    /// <summary>Most of a pond's outline that may lie below its flat (beyond, the outline and the flat don't belong together).</summary>
    internal const double FlatMaxBankBelow = 0.25;
    /// <summary>Within this (wu) of the lowest bank's level, the flat and the bank agree, and the bank's level is kept.</summary>
    internal const double FlatAgrees = 0.3;
    /// <summary>Most a low bank is raised to hold a pond at its flat (wu): a flat further above the lowest bank isn't used.</summary>
    internal const double MaxBankRaise = 2;
    /// <summary>Share of a pond with a flat that may stand more than <see cref="PondMaxCarve"/> above it and be carved down all the same.</summary>
    internal const double FlatMaxTooHigh = 0.02;

    /// <summary>
    /// Gives a pond a level surface and carves its bed below that, so the water lies flat instead of draping over the
    /// slope. The level is the flat surface the elevation data has inside the outline where it has a clear one (3DEP's
    /// lidar models are hydro-flattened: a lake is flat at its water's height), read from the ground as sampled, before
    /// the smoothing rounds it into the banks. Where there's none (a pond too small for one, dug since the survey, coarse
    /// data) or it agrees with the banks, the level is just below the lowest bank along the outline, as it always was.
    /// A flat above part of the outline (one that strays onto a dam's face, say, or the smoothing lowered) has that
    /// stretch of bank raised to it afterwards (<see cref="RaiseBanks"/>); one needing more than <see cref="MaxBankRaise"/>
    /// isn't used. Water that
    /// would need carving more than a few world units (a long river on a hill, say) is left following the ground; with a
    /// flat, a few high points (an unmapped island, a dock) are carved all the same.
    /// </summary>
    private void ShapePond(Shape water, float[] raw, List<(Shape Water, double Level, List<P2> Low, double Lift)> raises)
    {
        if (water is not (Polygon or Ellipse)) return;
        const double maxCarve = PondMaxCarve, bed = PondBed, shelf = PondShelf, freeboard = PondFreeboard;
        IReadOnlyList<P2> outline = water is Polygon poly ? poly.Points : ((Ellipse)water).Outline(48);
        // The banks: sampled every world unit or so along the outline.
        var banks = new List<P2>();
        for (int i = 0; i < outline.Count; i++)
        {
            P2 a = outline[i], b = outline[(i + 1) % outline.Count];
            int steps = Math.Max(1, (int)(a.DistanceTo(b) / 1.0));
            for (int s = 0; s < steps; s++) banks.Add(a + (b - a) * ((double)s / steps));
        }
        var bankHeights = banks.Select(p => HeightAt(p)).ToArray();
        double bankLevel = bankHeights.Min() - freeboard;

        double highest = double.MinValue;
        int cells = 0;
        var core = new List<float>();
        Around(water, 0, (idx, d) => { highest = Math.Max(highest, _h[idx]); cells++; if (d < -FlatCore) core.Add(raw[idx]); });
        if (cells == 0) return;

        // The flat, if there's a clear one, and whether it can hold the water.
        var (flat, share) = core.Count >= FlatMinCore ? Mode(core, FlatTolerance) : (double.NaN, 0);
        double below = double.IsNaN(flat) ? double.NaN : banks.Count(p => HeightAt(raw, p) < flat - freeboard) / (double)banks.Count;
        // (A flat more than MaxBankRaise above the lowest bank: the outline runs off down a channel or a spillway, or
        // onto ground a tee is leveled on, and no bank built there would look right. The flat isn't used.)
        bool clear = share >= FlatShare && below <= FlatMaxBankBelow && flat - bankLevel <= MaxBankRaise;
        double level = clear && Math.Abs(flat - bankLevel) > FlatAgrees ? flat : bankLevel;
        int tooHigh = 0;
        if (clear) Around(water, 0, (idx, d) => { if (_h[idx] - level > maxCarve) tooHigh++; });
        bool fits = clear && tooHigh <= FlatMaxTooHigh * cells;
        if (!fits)
        {
            level = bankLevel;
            fits = highest - level <= maxCarve;
        }
        Ponds.Add(new PondSurvey(water, cells, bankLevel, core.Count, flat, share, below, highest, fits ? level : null, banks[Array.IndexOf(bankHeights, bankHeights.Min())]));
        if (!fits) return;

        _waterLevels[water] = level;
        Around(water, 0, (idx, d) =>
        {
            double target = level - freeboard - bed * Smooth(-d / shelf);
            if (_h[idx] > target) _h[idx] = (float)target;
        });
        if (level > bankLevel)
            raises.Add((water, level, banks.Where((p, k) => bankHeights[k] < level + freeboard).ToList(), level + freeboard - bankHeights.Min()));
    }

    /// <summary>
    /// Raises the stretches of a pond's bank that lie below its water (<see cref="ShapePond"/>) to just above it, eased
    /// back into the ground outside over a few world units (more for a bigger lift, so the bank is no steeper than
    /// about 1 in 2 on top of the slope that was there). The water never shows standing above the ground beside it, and
    /// ground just outside the outline, which plays as dry, never lies under the water's level. Inside another pond with
    /// its own level nothing is raised (it keeps its own bed). A creek running out of the pond (water that follows the
    /// ground: a waterway's strip, a pond too sloped to lie level) is raised to the pond's level where it leaves it, not
    /// above, and eased back down its own course over a longer run (<see cref="OutflowRun"/>), its banks with it: the
    /// water flows out over a lip, where it used to drop off the pond's edge past a crescent of carved bed.
    /// </summary>
    private void RaiseBanks(List<(Shape Water, double Level, List<P2> Low, double Lift)> raises, IReadOnlyList<Shape> water)
    {
        foreach (var (pond, level, low, lift) in raises)
        {
            if (low.Count == 0) continue;
            double top = level + PondFreeboard;
            double reach = Math.Max(4, 2.5 * lift);
            double run = OutflowRun(lift);
            var near = pond.Box.Expand(Cell + run);
            var standing = new List<Shape>();
            var flowing = new List<Shape>();
            foreach (var w in water)
                if (!ReferenceEquals(w, pond) && Overlap(w.Box, near)) (WaterLevel(w) != null ? standing : flowing).Add(w);
            double most = Cell + (flowing.Count > 0 ? Math.Max(reach, run) : reach);
            var seen = new HashSet<int>();
            foreach (var at in low)
            {
                int i0 = Math.Max(0, (int)Math.Floor((at.X - most - Origin.X) / Cell)), i1 = Math.Min(CountX - 1, (int)Math.Ceiling((at.X + most - Origin.X) / Cell));
                int j0 = Math.Max(0, (int)Math.Floor((at.Z - most - Origin.Z) / Cell)), j1 = Math.Min(CountZ - 1, (int)Math.Ceiling((at.Z + most - Origin.Z) / Cell));
                for (int i = i0; i <= i1; i++)
                    for (int j = j0; j <= j1; j++)
                        if (seen.Add(i * CountZ + j)) Lift(i, j);
            }

            void Lift(int i, int j)
            {
                int idx = i * CountZ + j;
                if (_h[idx] >= top) return;
                var p = Point(i, j);
                double d = pond.DistanceTo(p);
                if (d <= -PondShelf || d >= most) return;
                foreach (var w in standing)
                    if (w.Box.Contains(p) && w.Contains(p)) return;
                // Near a creek the easing runs further: all of the run in it and on its banks (so they stay above it),
                // back to the bank's own reach smoothly over as much again beside them.
                double toCreek = double.MaxValue;
                foreach (var w in flowing)
                    if (w.Box.Expand(2 * reach).Contains(p)) toCreek = Math.Min(toCreek, w.DistanceTo(p));
                // Inside the outline, at the mouth of the creek: the bed shelves down from the water's edge as the carving
                // shapes it everywhere else (ShapePond), filled where the ground is lower (the creek's channel as the
                // elevation data has it, running on under the lake), so no deep, dark bed shows under the edge of the
                // water where the creek's meets it.
                if (d < 0)
                {
                    if (toCreek >= PondShelf) return;
                    double shelf = level - PondFreeboard - PondBed * Smooth(-d / PondShelf);
                    if (_h[idx] < shelf) _h[idx] += (float)((shelf - _h[idx]) * (1 - Smooth(Math.Max(toCreek, 0) / PondShelf)));
                    return;
                }
                double ease = toCreek == double.MaxValue ? reach : reach + (run - reach) * (1 - Smooth((toCreek - reach) / reach));
                // (The creek's water no higher than the pond's, its banks a little above it, as round the pond.)
                double target = toCreek <= 0 ? level : top;
                if (d >= Cell + ease || _h[idx] >= target) return;
                // (Full height for a grid cell out from the outline, so the ground between the points either side of
                // it is above the water too.)
                _h[idx] += (float)((target - _h[idx]) * (1 - Smooth((d - Cell) / ease)));
            }
        }
    }

    /// <summary>How far down a creek running out of a pond its raised lip is eased back into its course (wu), for a bank raised <paramref name="lift"/>.</summary>
    internal static double OutflowRun(double lift) => Math.Max(8, 8 * lift);

    /// <summary>
    /// Tees are built level: each pad (<see cref="TeeGround.Pads"/>) is made flat at the mean height of the ground
    /// on it, out to <see cref="TeeGround.FlatMargin"/> past its edge, and eased into the ground round it over a
    /// smooth shoulder (<see cref="TeeGround.Blend"/>, longer where the leveling moved more ground). Pads close
    /// together have their levels drawn toward each other until the bank between them is no steeper than
    /// <see cref="TeeGround.MaxBank"/> (pads that touch share a level), and where their shoulders meet the ground runs
    /// smoothly from one level to the other. Greens, bunkers and water in <paramref name="keep"/> keep their shape
    /// off the pads: the shoulders fade out before they reach them (<see cref="TeeGround.KeepOffFeatures"/>). A pad
    /// beside a pond in <paramref name="keep"/> that lies level is never below its water (<see cref="PondFloor"/>). Every
    /// level is taken from the ground before any pad is leveled, so the order of the pads doesn't matter. Where that
    /// still leaves a bank steeper than <see cref="TeeGround.MaxShoulder"/>, and steeper than the hill was, it is spread
    /// over more of the ground round it (<see cref="EaseBanks"/>).
    /// </summary>
    /// <param name="greens">Those of <paramref name="keep"/> whose ground never moves; by default, all but the ponds.</param>
    public void LevelTees(IReadOnlyList<Shape> pads, IReadOnlyList<Shape>? keep = null, IReadOnlySet<Shape>? greens = null)
    {
        if (pads.Count == 0) return;
        const double flat = TeeGround.FlatMargin, keepOff = TeeGround.KeepOffFeatures;
        keep ??= Array.Empty<Shape>();

        // Each pad's level: the mean of the grid points on it (out to the flat margin), or the height at its middle
        // for one smaller than a grid cell; never below the water of a pond beside it.
        var levels = new double[pads.Count];
        var floors = new double[pads.Count];
        var ponds = keep.Where(k => WaterLevel(k) != null).ToList();
        for (int n = 0; n < pads.Count; n++)
        {
            double sum = 0; int count = 0;
            Each(pads[n], flat, (idx, d) => { sum += _h[idx]; count++; });
            levels[n] = count > 0 ? sum / count : HeightAt(pads[n].Box.Center);
            floors[n] = PondFloor(pads[n], ponds) ?? double.MinValue;
            levels[n] = Math.Max(TowardFeatures(pads[n], levels[n], keep), floors[n]);
        }

        // Neighbors: their levels are drawn together until the bank between them is gentle enough to mow.
        var pairs = new List<(int A, int B, double Allowed)>();
        // (Only those whose shoulders would crowd each other: further apart, each eases into the ground on its own.
        // Between, they need only be near enough for a bank of the steepest kind to fit.)
        double crowd = 2 * flat + TeeGround.Blend, reach = 2 * flat + TeeGround.EaseReach;
        for (int a = 0; a < pads.Count; a++)
            for (int b = a + 1; b < pads.Count; b++)
            {
                if (!Overlap(pads[a].Box.Expand(reach), pads[b].Box)) continue;
                double gap = Gap(pads[a], pads[b]);
                if (gap < reach) pairs.Add((a, b, (gap < crowd ? TeeGround.MaxBank : TeeGround.MaxShoulder) * Math.Max(gap - 2 * flat, 0)));
            }
        for (int pass = 0; pass < 50 && pairs.Count > 0; pass++)
        {
            bool moved = false;
            foreach (var (a, b, allowed) in pairs)
            {
                double diff = levels[a] - levels[b];
                if (Math.Abs(diff) <= allowed + 1e-4) continue;
                // The higher comes down and the lower goes up, half each; but the higher no further than its floor
                // (a pond beside it), the lower making up the rest.
                int high = diff > 0 ? a : b, lowPad = diff > 0 ? b : a;
                double excess = Math.Abs(diff) - allowed;
                double down = Math.Min(excess / 2, Math.Max(levels[high] - floors[high], 0));
                levels[high] -= down; levels[lowPad] += excess - down;
                moved = true;
            }
            if (!moved) break;
        }

        // Each pad's shoulder: six times the most ground it raised or cut, so that eases back in no steeper than about
        // 1 in 3 on top of the slope that was there (a bank that can be mown).
        var blends = new double[pads.Count];
        for (int n = 0; n < pads.Count; n++)
        {
            double most = 0, level = levels[n];
            Each(pads[n], flat, (idx, d) => most = Math.Max(most, Math.Abs(_h[idx] - level)));
            blends[n] = Math.Clamp(6 * most, TeeGround.Blend, TeeGround.MaxBlend);
        }

        // For every grid point near a pad: how far it is from each pad it is on or in the shoulder of.
        var near = new Dictionary<int, List<(int Pad, double D)>>();
        for (int n = 0; n < pads.Count; n++)
        {
            int pad = n;
            Each(pads[n], flat + blends[n], (idx, d) =>
            {
                if (!near.TryGetValue(idx, out var list)) near[idx] = list = new List<(int, double)>(2);
                list.Add((pad, d));
            });
        }

        var box = pads.Select(p => p.Box).Aggregate((a, b) => a.Union(b)).Expand(flat + TeeGround.EaseReach + keepOff);
        var natural = (float[])_h.Clone();
        var nearFeatures = keep.Where(k => Overlap(k.Box, box)).ToList();
        foreach (var (idx, list) in near)
        {
            double weight, target;
            double insideSum = 0; int inside = 0;
            foreach (var (pad, d) in list)
            {
                if (d <= flat) { insideSum += levels[pad]; inside++; }
            }
            if (inside > 0)
            {
                weight = 1;
                target = insideSum / inside;
            }
            else
            {
                // In the shoulders: as much of the level as the shoulders give (all of them together, so two
                // shoulders meet without a crease), at a level weighted toward the nearer pad, which is that pad's
                // own at its edge.
                double none = 1, sumW = 0, sumL = 0;
                foreach (var (pad, d) in list)
                {
                    double off = d - flat;
                    double s = Smooth(1 - off / blends[pad]);
                    none *= 1 - s;
                    double w = s / (off * off + 1e-6);
                    sumW += w; sumL += w * levels[pad];
                }
                weight = 1 - none;
                target = sumW > 0 ? sumL / sumW : _h[idx];
            }
            // (The pad and its flat margin are level whatever is mapped under them; only beyond do greens, sand and water win.)
            if (inside == 0 && nearFeatures.Count > 0)
            {
                var p = Point(idx / CountZ, idx % CountZ);
                foreach (var f in nearFeatures)
                {
                    if (!f.IsNear(p, keepOff)) continue;
                    weight *= Smooth(f.DistanceTo(p) / keepOff);
                    if (weight <= 0) break;
                }
            }
            _h[idx] = (float)(_h[idx] * (1 - weight) + target * weight);
        }
        EaseBanks(pads, nearFeatures, greens ?? new HashSet<Shape>(nearFeatures.Where(f => WaterLevel(f) == null)), natural);
    }

    /// <summary>
    /// A pad's level, moved off <paramref name="level"/> (the mean of its ground) toward the greens, sand and ponds
    /// close by: their ground stays as it is, so a pad far above or below one has no room for a bank between them. It is
    /// moved only as far as makes that bank no steeper than <see cref="TeeGround.MaxShoulder"/>, and at most
    /// <see cref="TeeGround.MaxShift"/>; the hill on its other side has the room to take it.
    /// </summary>
    private double TowardFeatures(Shape pad, double level, IReadOnlyList<Shape> keep)
    {
        const double flat = TeeGround.FlatMargin, reach = flat + TeeGround.Blend;
        var close = keep.Where(k => Overlap(k.Box, pad.Box.Expand(reach + TeeGround.KeepOffFeatures))).ToList();
        if (close.Count == 0) return level;
        double low = double.MinValue, high = double.MaxValue;
        Each(pad, reach, (idx, d) =>
        {
            if (d <= flat) return;
            var p = Point(idx / CountZ, idx % CountZ);
            // (The ground at a feature's edge: what is further inside, a pond's bed or a bunker's floor, is its own.)
            if (!close.Any(k => k.IsNear(p, TeeGround.KeepOffFeatures) && !k.IsNear(p, -Cell))) return;
            double room = TeeGround.MaxShoulder * (d - flat + Cell / 2);
            low = Math.Max(low, _h[idx] - room);
            high = Math.Min(high, _h[idx] + room);
        });
        // (Between features that ask for different levels: halfway.)
        double to = low > high ? (low + high) / 2 : Math.Clamp(level, low, high);
        return Math.Clamp(to, level - TeeGround.MaxShift, level + TeeGround.MaxShift);
    }

    /// <summary>
    /// Spreads the banks the leveled pads left that are steeper than <see cref="TeeGround.MaxShoulder"/>: wherever two
    /// neighboring grid points within <see cref="TeeGround.EaseReach"/> of a pad differ by more than that slope, and by
    /// more than they did in the <paramref name="natural"/> ground, both are moved toward each other, again and
    /// again, so the bank runs out over as much ground as it needs. The pads and their flat margins don't move, nor
    /// do the greens among the <paramref name="features"/>, nor anything past the reach; ground with no such bank is
    /// untouched, and a cliff that was there stays one. Sand and ponds (and <see cref="TeeGround.KeepOffFeatures"/> round
    /// them) give way only to a bank steeper than <see cref="TeeGround.MaxFeatureBank"/>, where a pad stands right
    /// against one, and a pond's bed stays under its water and its bank above it.
    /// </summary>
    private void EaseBanks(IReadOnlyList<Shape> pads, IReadOnlyList<Shape> features, IReadOnlySet<Shape> greens, float[] natural)
    {
        const double flat = TeeGround.FlatMargin;
        // The points that may move (true) and those that may not, round every pad.
        var free = new SortedDictionary<int, bool>();
        foreach (var pad in pads)
            Each(pad, flat + TeeGround.EaseReach, (idx, d) => free[idx] = d > flat && (!free.TryGetValue(idx, out bool was) || was));
        // (And by a bunker or a pond, how low and how high.)
        var held = new Dictionary<int, (double Low, double High)>();
        if (features.Count > 0)
            foreach (int idx in free.Where(f => f.Value).Select(f => f.Key).ToList())
            {
                var p = Point(idx / CountZ, idx % CountZ);
                foreach (var f in features)
                {
                    if (!f.IsNear(p, TeeGround.KeepOffFeatures)) continue;
                    if (greens.Contains(f)) { free[idx] = false; break; }
                    var (low, high) = held.TryGetValue(idx, out var other) ? other : (double.MinValue, double.MaxValue);
                    if (WaterLevel(f) is { } level)
                    {
                        // (Never moved past where it is already: some beds and banks lie nearer the water than this.)
                        if (f.Contains(p)) high = Math.Min(high, Math.Max(level - PondFreeboard, _h[idx]));
                        else low = Math.Max(low, Math.Min(level + PondFreeboard, _h[idx]));
                    }
                    held[idx] = (low, high);
                }
            }

        // Each pair of neighbors (diagonals too) with an end that may move, and the most they may differ by.
        var links = new List<(int A, int B, bool MoveA, bool MoveB, double Most)>();
        foreach (var (a, moveA) in free)
        {
            int i = a / CountZ, j = a % CountZ;
            foreach (var (di, dj) in new[] { (0, 1), (1, 0), (1, 1), (1, -1) })
            {
                if (i + di >= CountX || j + dj < 0 || j + dj >= CountZ) continue;
                int b = (i + di) * CountZ + j + dj;
                if (!free.TryGetValue(b, out bool moveB) || !(moveA || moveB)) continue;
                double run = di != 0 && dj != 0 ? Cell * Math.Sqrt(2) : Cell;
                double steepest = held.ContainsKey(a) || held.ContainsKey(b) ? TeeGround.MaxFeatureBank : TeeGround.MaxShoulder;
                links.Add((a, b, moveA, moveB, Math.Max(steepest * run, Math.Abs(natural[a] - natural[b]))));
            }
        }
        for (int pass = 0; pass < 400; pass++)
        {
            double worst = 0;
            // (Back and forth, so a bank spreads as readily one way as the other.)
            for (int n = 0; n < links.Count; n++)
            {
                var (a, b, moveA, moveB, most) = links[pass % 2 == 0 ? n : links.Count - 1 - n];
                double diff = _h[a] - _h[b], over = Math.Abs(diff) - most;
                if (over <= 1e-3) continue;
                worst = Math.Max(worst, over);
                double move = Math.Sign(diff) * over * (moveA && moveB ? 0.5 : 1);
                if (moveA) _h[a] = Held(a, _h[a] - move);
                if (moveB) _h[b] = Held(b, _h[b] + move);
            }
            if (worst < 0.01) break;
        }

        float Held(int idx, double height) =>
            (float)(held.TryGetValue(idx, out var within) ? Math.Min(Math.Max(height, within.Low), within.High) : height);
    }

    /// <summary>
    /// The lowest a pad may be leveled at for the ponds beside it (null if there are none): <see cref="TeeGround.PondFreeboard"/>
    /// above the highest water of the <paramref name="ponds"/> that lie level and come within
    /// <see cref="TeeGround.KeepOffFeatures"/> of its level ground (<see cref="TeeGround.FlatMargin"/> past its edge),
    /// where the shoulder that eases a tee into the ground has no room and the pond's bank is the tee's own.
    /// </summary>
    internal double? PondFloor(Shape pad, IReadOnlyList<Shape> ponds)
    {
        const double touch = TeeGround.FlatMargin + TeeGround.KeepOffFeatures;
        double? floor = null;
        foreach (var pond in ponds)
        {
            if (WaterLevel(pond) is not { } level || !Overlap(pond.Box, pad.Box.Expand(touch)) || Gap(pad, pond) >= touch) continue;
            floor = Math.Max(floor ?? double.MinValue, level + TeeGround.PondFreeboard);
        }
        return floor;
    }

    /// <summary>
    /// The pads leveled below the water of a pond beside them (<see cref="PondFloor"/>, less a millimeter): each one's
    /// level (the mean of the ground on it) and the floor it should have (for <c>CourseTool ponds</c>).
    /// </summary>
    internal List<(Shape Pad, double Level, double Floor)> PadsBelowWater(IReadOnlyList<Shape> pads)
    {
        var ponds = _waterLevels.Keys.ToList();
        var found = new List<(Shape, double, double)>();
        foreach (var pad in pads)
        {
            if (PondFloor(pad, ponds) is not { } floor) continue;
            double sum = 0; int count = 0;
            Each(pad, 0, (idx, d) => { sum += _h[idx]; count++; });
            double level = count > 0 ? sum / count : HeightAt(pad.Box.Center);
            if (level < floor - 1e-3) found.Add((pad, level, floor));
        }
        return found;
    }

    private static bool Overlap(Bounds a, Bounds b) => a.Max.X >= b.Min.X && a.Min.X <= b.Max.X && a.Max.Z >= b.Min.Z && a.Min.Z <= b.Max.Z;

    /// <summary>How far apart two shapes' edges are (0 if they touch or overlap), measured from points round each outline.</summary>
    private static double Gap(Shape a, Shape b)
    {
        static IReadOnlyList<P2> Outline(Shape s) => s switch
        {
            Polygon p => p.Points,
            Ellipse e => e.Outline(24),
            Strip st => st.Points,
            _ => new[] { s.Box.Center },
        };
        double best = double.MaxValue;
        foreach (var p in Outline(a)) best = Math.Min(best, b.DistanceTo(p));
        foreach (var p in Outline(b)) best = Math.Min(best, a.DistanceTo(p));
        return Math.Max(best, 0);
    }

    /// <summary>Visits the grid points within <paramref name="margin"/> of a shape's edge (and inside it), with their distance from the edge (negative inside).</summary>
    private void Each(Shape shape, double margin, Action<int, double> visit)
    {
        var b = shape.Box.Expand(margin);
        int i0 = Math.Max(0, (int)Math.Floor((b.Min.X - Origin.X) / Cell)), i1 = Math.Min(CountX - 1, (int)Math.Ceiling((b.Max.X - Origin.X) / Cell));
        int j0 = Math.Max(0, (int)Math.Floor((b.Min.Z - Origin.Z) / Cell)), j1 = Math.Min(CountZ - 1, (int)Math.Ceiling((b.Max.Z - Origin.Z) / Cell));
        for (int i = i0; i <= i1; i++)
            for (int j = j0; j <= j1; j++)
            {
                double d = shape.DistanceTo(Point(i, j));
                if (d < margin) visit(i * CountZ + j, d);
            }
    }

    /// <summary>Steepest overall tilt a green is given (real greens are rarely over 3-4%).</summary>
    public const double MaxGreenTilt = 0.035;

    /// <summary>
    /// Greens are built surfaces: fit the green's overall tilt (capped at <see cref="MaxGreenTilt"/>), keep a little of
    /// its contour, and blend that into the surrounding ground over a few world units. Without this, lidar noise and the
    /// banks around raised greens read as bumps and steep slopes.
    /// </summary>
    private void ShapeGreen(Shape green)
    {
        const double blend = 4, contour = 0.35, maxContour = 0.25;
        var b = green.Box.Expand(blend);
        int i0 = Math.Max(0, (int)((b.Min.X - Origin.X) / Cell)), i1 = Math.Min(CountX - 1, (int)Math.Ceiling((b.Max.X - Origin.X) / Cell));
        int j0 = Math.Max(0, (int)((b.Min.Z - Origin.Z) / Cell)), j1 = Math.Min(CountZ - 1, (int)Math.Ceiling((b.Max.Z - Origin.Z) / Cell));

        // Least-squares plane through the grid points on the green.
        var on = new List<(int I, int J)>();
        for (int i = i0; i <= i1; i++)
            for (int j = j0; j <= j1; j++)
                if (green.Contains(Point(i, j))) on.Add((i, j));
        if (on.Count < 4) return;
        double mx = on.Average(q => Point(q.I, q.J).X), mz = on.Average(q => Point(q.I, q.J).Z), mh = on.Average(q => _h[q.I * CountZ + q.J]);
        double sxx = 0, szz = 0, sxz = 0, sxh = 0, szh = 0;
        foreach (var (i, j) in on)
        {
            var p = Point(i, j);
            double dx = p.X - mx, dz = p.Z - mz, dh = _h[i * CountZ + j] - mh;
            sxx += dx * dx; szz += dz * dz; sxz += dx * dz; sxh += dx * dh; szh += dz * dh;
        }
        double det = sxx * szz - sxz * sxz;
        if (Math.Abs(det) < 1e-9) return;
        double a = (sxh * szz - szh * sxz) / det, c = (szh * sxx - sxh * sxz) / det;
        double fit(P2 p) => mh + a * (p.X - mx) + c * (p.Z - mz);
        double tilt = Math.Sqrt(a * a + c * c), k = tilt > MaxGreenTilt ? MaxGreenTilt / tilt : 1;
        double surface(P2 p) => mh + k * (a * (p.X - mx) + c * (p.Z - mz));

        for (int i = i0; i <= i1; i++)
            for (int j = j0; j <= j1; j++)
            {
                var p = Point(i, j);
                double d = green.DistanceTo(p);
                if (d >= blend) continue;
                int idx = i * CountZ + j;
                double shaped = surface(p) + Math.Clamp(_h[idx] - fit(p), -maxContour, maxContour) * contour;
                double w = d <= 0 ? 1 : 1 - d / blend;
                w = w * w * (3 - 2 * w);   // smooth shoulder
                _h[idx] = (float)(_h[idx] * (1 - w) + shaped * w);
            }
    }

    /// <summary>Height above sea level that counts as 0 (the course origin's height); 0 for synthetic terrain.</summary>
    public double Datum { get; }

    /// <summary>Grid layout: point (i, j) is at <see cref="Origin"/> + (i, j) × <see cref="Cell"/>.</summary>
    public P2 Origin { get; }
    public double Cell { get; }
    public int CountX { get; }
    public int CountZ { get; }
    public Bounds Area => new(Origin, Point(CountX - 1, CountZ - 1));

    public P2 Point(int i, int j) => new(Origin.X + i * Cell, Origin.Z + j * Cell);

    /// <summary>Height at grid point (i, j), clamped to the grid.</summary>
    public float HeightAt(int i, int j) => _h[Math.Clamp(i, 0, CountX - 1) * CountZ + Math.Clamp(j, 0, CountZ - 1)];

    /// <summary>
    /// The height most of <paramref name="heights"/> share to within <paramref name="tolerance"/> either way (the middle
    /// of the biggest such cluster), and the share of them in it; NaN and 0 for none.
    /// </summary>
    internal static (double Height, double Share) Mode(List<float> heights, double tolerance)
    {
        if (heights.Count == 0) return (double.NaN, 0);
        var sorted = heights.ToArray();
        Array.Sort(sorted);
        int best = 0, bestFrom = 0;
        for (int i = 0, j = 0; i < sorted.Length; i++)
        {
            while (j < sorted.Length && sorted[j] - sorted[i] <= 2 * tolerance + 1e-4) j++;
            if (j - i > best) { best = j - i; bestFrom = i; }
        }
        return (sorted[bestFrom + best / 2], best / (double)sorted.Length);
    }

    /// <summary>Ground height (wu) at a point, interpolated between grid points; flat beyond the edges.</summary>
    public double HeightAt(P2 p) => HeightAt(_h, p);

    private double HeightAt(float[] _h, P2 p)
    {
        double fx = Math.Clamp((p.X - Origin.X) / Cell, 0, CountX - 1.000001);
        double fz = Math.Clamp((p.Z - Origin.Z) / Cell, 0, CountZ - 1.000001);
        int i = (int)fx, j = (int)fz;
        double tx = fx - i, tz = fz - j;
        int k = i * CountZ + j;
        double a = _h[k] * (1 - tz) + _h[k + 1] * tz;
        double b = _h[k + CountZ] * (1 - tz) + _h[k + CountZ + 1] * tz;
        return a * (1 - tx) + b * tx;
    }

    /// <summary>Slope at a point: rise per world unit toward +X and +Z.</summary>
    public P2 Gradient(P2 p, double step = 0.5) => new(
        (HeightAt(p + new P2(step, 0)) - HeightAt(p - new P2(step, 0))) / (2 * step),
        (HeightAt(p + new P2(0, step)) - HeightAt(p - new P2(0, step))) / (2 * step));

    /// <summary>Repeated box blur (separable, running sums) with the given radius in cells.</summary>
    private void Blur(float[] h, int radius, int passes)
    {
        var tmp = new float[h.Length];
        for (int pass = 0; pass < passes; pass++)
        {
            BlurLines(h, tmp, CountX, CountZ, CountZ, 1, radius);   // along Z
            BlurLines(tmp, h, CountZ, CountX, 1, CountZ, radius);   // along X
        }
    }

    private static void BlurLines(float[] src, float[] dst, int lines, int length, int lineStride, int step, int r)
    {
        for (int l = 0; l < lines; l++)
        {
            int start = l * lineStride;
            double sum = 0;
            int Idx(int x) => start + Math.Clamp(x, 0, length - 1) * step;
            for (int x = -r; x <= r; x++) sum += src[Idx(x)];
            for (int x = 0; x < length; x++)
            {
                dst[start + x * step] = (float)(sum / (2 * r + 1));
                sum += src[Idx(x + r + 1)] - src[Idx(x - r)];
            }
        }
    }
}

/// <summary>
/// What a pond's level was worked out from (<see cref="Terrain"/>'s pond shaping; heights in wu, the terrain's datum):
/// the grid points inside it, the level its lowest bank gives, the points well inside it (the core), the flat the
/// ground as sampled has in the core (NaN for none) with the share of the core on it and the share of the outline that
/// lies below it, the highest ground inside, the level it was given (null: it follows the ground), and where its lowest bank is.
/// </summary>
internal sealed record PondSurvey(Shape Water, int Cells, double BankLevel, int CoreCells, double Flat, double FlatShare, double BankBelowFlat,
    double Highest, double? Level, P2 LowestAt);
