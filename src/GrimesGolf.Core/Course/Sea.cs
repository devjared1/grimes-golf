namespace GrimesGolf.Core.Course;

/// <summary>
/// The open water in the land around a course: the sea, a great lake, a broad tidal river. Found in a
/// <see cref="Horizon"/>'s land cover, on the cover's own grid (rows north to south). It is where the game draws an
/// ocean in place of a patch of dark color, and the one part of the horizon that plays: where that ocean is drawn over
/// the course's own ground, the ground is water (<see cref="SeaSheet"/>).
/// <para>
/// A farm pond, a river and the sea are the same class in the land cover, so they are told apart by size, by
/// breadth and by the survey's edge. Water cells that touch are one body; a body is open water if it is big
/// (<see cref="BigCells"/>), or runs off the edge of the survey and isn't small (<see cref="EdgeCells"/>: the sea
/// always leaves the survey, and a pond that happens to sit on its edge doesn't count), and if it is broad
/// (<see cref="FromBank"/>), which a river isn't however long. Its surface must also be level in the heights
/// (elevation surveys flatten standing water), which leaves out a chain of reservoirs. The biggest such body
/// sets the level, and others join it only at about the same level: there is one water surface. Cells with no
/// land cover at all (off the edge of the national survey, out at sea) that touch the sea are sea as well.
/// </para>
/// </summary>
public sealed class Sea
{
    /// <summary>A body of water this many cover cells or more is open water wherever it lies (about 3 km² of 30 m cells).</summary>
    public const int BigCells = 3300;

    /// <summary>A body that runs off the survey's edge is open water from this many cells (about a third of a km²).</summary>
    public const int EdgeCells = 400;

    /// <summary>Open water has somewhere this far from any bank (wu): a river a few hundred wu across never does.</summary>
    public const double FromBank = 240;

    /// <summary>Most of a body's surveyed heights have to be within this of its level (wu) for it to be standing water.</summary>
    public const double LevelWithin = 2;

    /// <summary>How far to seaward of the shore the bed goes on falling (wu), and how far it falls for each wu of that.</summary>
    public const double ShelfWidth = 150, ShelfSlope = 0.04;

    /// <summary>Where a step in the bed (see <see cref="Bed"/>) starts and ends, as distance from the shore (wu).</summary>
    public const double StepFrom = -15, StepTo = 25;

    /// <summary>
    /// A patch of land out in the water no bigger than this (cover cells, about a hectare) and nowhere more than
    /// <see cref="IsletHeight"/> above it (wu) isn't there: a reef, a moored ship or a whitecap the cover took for land.
    /// </summary>
    private const int IsletCells = 12;
    private const double IsletHeight = 1;

    /// <summary>How far round a point <see cref="OpenAt"/> looks for water (cover cells each way).</summary>
    private const int OpenReach = 40;

    private readonly bool[] _sea;
    private readonly float[] _shore, _open;
    private readonly double _cell;

    private Sea(int width, int height, double west, double south, double east, double north, bool[] sea, double cell, double level)
        : this(width, height, west, south, east, north, sea, cell, level, ShoreDistance(sea, width, height, cell), Openness(sea, width, height), null)
    {
    }

    private Sea(int width, int height, double west, double south, double east, double north, bool[] sea, double cell, double level,
        float[] shore, float[] open, ShoreField? line)
    {
        Width = width; Height = height; West = west; South = south; East = east; North = north;
        _sea = sea; _cell = cell; _shore = shore; _open = open;
        Level = level;
        Line = line;
    }

    /// <summary>
    /// The shore where a surveyed line says it is, near the course (<see cref="ShoreField"/>); null where the course
    /// has no line, and the cover's cells give the shore everywhere.
    /// </summary>
    public ShoreField? Line { get; }

    /// <summary>
    /// The same sea with its shore near the course where <paramref name="line"/> puts it, over <paramref name="area"/>
    /// (course coordinates); as it was if the line doesn't reach there. The line moves the shore of <paramref name="cover"/>
    /// (this sea if none is given): the land cover's own, where this one's has been drawn again from something the line
    /// knows better than (<see cref="SeaSheet.Find"/>).
    /// </summary>
    /// <remarks>
    /// Past the line's grid, the distance from the shore is then <paramref name="cover"/>'s, the one the grid eases into
    /// at its edge (the cells stay this sea's): this sea's own may have been drawn again near the course, which moves
    /// the distance far out too, and the drawn sea showed a straight seam in its colour and swell along the grid's edge.
    /// Nothing that plays reads the distance there (the grid covers the course's ground and a wide margin round it).
    /// </remarks>
    public Sea WithShoreline(Shoreline line, GeoFrame frame, Bounds area, Sea? cover = null) =>
        ShoreField.Build(line, cover ?? this, frame, area) is { } field
            ? new Sea(Width, Height, West, South, East, North, _sea, _cell, Level, (cover ?? this)._shore, _open, field)
            : this;

    /// <summary>
    /// The same sea with the line's shore drawn back wherever <paramref name="limit"/> (given a course point and how
    /// much the line decides the shore there) is lower than its distance from the shore: see <see cref="ShoreField.KeptBack"/>.
    /// The cover's cells are as they were (<see cref="Redrawn"/> draws those).
    /// </summary>
    public Sea KeptBack(Func<P2, double, double> limit, double from) =>
        Line is { } field ? new Sea(Width, Height, West, South, East, North, _sea, _cell, Level, _shore, _open, field.KeptBack(limit, from)) : this;

    /// <summary>
    /// The same sea with its shore drawn again wherever <paramref name="isSea"/> knows better than the land cover
    /// (it is asked about each cell's middle, by latitude and longitude, and answers null where it doesn't know).
    /// The course's own survey is far finer than the 30 m cover, and its beach is the one the player stands on.
    /// </summary>
    public Sea Redrawn(Func<double, double, bool?> isSea)
    {
        var sea = (bool[])_sea.Clone();
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (isSea(North - (y + 0.5) * (North - South) / Height, West + (x + 0.5) * (East - West) / Width) is { } known)
                    sea[y * Width + x] = known;
        var redrawn = new Sea(Width, Height, West, South, East, North, sea, _cell, Level);
        // (With a line, the distance past its grid stays the one the grid eases into: see WithShoreline.)
        return Line == null ? redrawn : new Sea(Width, Height, West, South, East, North, sea, _cell, Level, _shore, redrawn._open, Line);
    }

    public int Width { get; }
    public int Height { get; }
    public double West { get; }
    public double South { get; }
    public double East { get; }
    public double North { get; }

    /// <summary>The water's surface (wu above sea level, as the horizon's heights are: 0 for the ocean, 177 for Lake Michigan).</summary>
    public double Level { get; }

    /// <summary>Whether a cover cell (column from the west, row from the north) is open water.</summary>
    public bool IsSea(int x, int y) => _sea[y * Width + x];

    /// <summary>
    /// Whether a point is on open water: which side of the line's shore it is on, where there is one (<see cref="Line"/>),
    /// else its cell's answer (the nearest cell's beyond the edges).
    /// </summary>
    public bool At(double lat, double lon)
    {
        if (Line is { } line && line.Frame.Point(lat, lon) is var p && line.Contains(p)) return line.ShoreAt(p) > 0;
        return IsSea(
            Math.Clamp((int)((lon - West) / (East - West) * Width), 0, Width - 1),
            Math.Clamp((int)((North - lat) / (North - South) * Height), 0, Height - 1));
    }

    /// <summary>
    /// Distance from the shore at a cell's middle (wu): positive out on the water, negative inland, smoothed so the
    /// shore is a curve and not the 30 m steps of the cells.
    /// </summary>
    public float Shore(int x, int y) => _shore[y * Width + x];

    /// <summary>
    /// How much of the land around a cell's middle is open water (0..1), for more than a kilometer each way: about a
    /// half on an open beach, a quarter on a broad river, next to nothing up a creek.
    /// </summary>
    public float Open(int x, int y) => _open[y * Width + x];

    /// <summary>
    /// Distance from the shore at a point: the line's where there is one (<see cref="Line"/>), else the cover's
    /// (see <see cref="Shore"/>), blended between cells; the nearest cell's beyond the edges.
    /// </summary>
    public double ShoreAt(double lat, double lon)
    {
        if (Line is { } line && line.Frame.Point(lat, lon) is var p && line.Contains(p)) return line.ShoreAt(p);
        return Blend(_shore, lat, lon);
    }

    /// <summary>The cover's own distance from the shore at a point (see <see cref="Shore"/>), whatever the line says.</summary>
    public double CoverShoreAt(double lat, double lon) => Blend(_shore, lat, lon);

    /// <summary>How much a surveyed line decides the shore at a point (0..1: see <see cref="ShoreField.Weight"/>); 0 without one.</summary>
    public double LineWeightAt(double lat, double lon) =>
        Line is { } line && line.Frame.Point(lat, lon) is var p && line.Contains(p) ? line.WeightAt(p) : 0;

    /// <summary>How open the water is round a point (see <see cref="Open"/>), blended between cells.</summary>
    public double OpenAt(double lat, double lon) => Blend(_open, lat, lon);

    /// <summary>
    /// The height the ground is drawn at a point whose surveyed height is <paramref name="surveyed"/> (wu above sea
    /// level): the same on land, and the sea's bed out on the water. Surveys give the sea a flat height, level with
    /// its surface (or several, where surveys flown at different tides meet, and now and then nonsense): the bed
    /// has to lie under <see cref="Level"/> and fall away from the shore, for a water surface to lie over it and
    /// meet the land along a line. <paramref name="step"/> lowers the whole bed that much more, across the shore,
    /// for a water surface drawn lower than <see cref="Level"/>.
    /// </summary>
    public double Bed(double lat, double lon, double surveyed, double step = 0)
    {
        double shore = ShoreAt(lat, lon);
        if (shore <= StepFrom) return surveyed;
        double t = Math.Clamp((shore - StepFrom) / (StepTo - StepFrom), 0, 1);
        t = t * t * (3 - 2 * t);
        return surveyed + (Math.Min(surveyed, Level) - surveyed) * t - step * t - Math.Clamp(shore, 0, ShelfWidth) * ShelfSlope;
    }

    private double Blend(float[] values, double lat, double lon)
    {
        double fx = Math.Clamp((lon - West) / (East - West) * Width - 0.5, 0, Width - 1);
        double fy = Math.Clamp((North - lat) / (North - South) * Height - 0.5, 0, Height - 1);
        int x = Math.Min((int)fx, Width - 2), y = Math.Min((int)fy, Height - 2);
        if (Width < 2 || Height < 2) return values[0];
        double tx = fx - x, ty = fy - y;
        double top = values[y * Width + x] * (1 - tx) + values[y * Width + x + 1] * tx;
        double bottom = values[(y + 1) * Width + x] * (1 - tx) + values[(y + 1) * Width + x + 1] * tx;
        return top * (1 - ty) + bottom * ty;
    }

    /// <summary>
    /// The open water around a course, or null if there is none (most courses), or no land cover to find it in.
    /// <paramref name="frame"/> gives the size of the cover's cells in world units.
    /// </summary>
    public static Sea? Find(Horizon horizon, GeoFrame frame)
    {
        if (horizon.Cover is not { } cover || cover.Width < 3 || cover.Height < 3) return null;
        int w = cover.Width, h = cover.Height, n = w * h;
        double dLat = (cover.North - cover.South) / h, dLon = (cover.East - cover.West) / w;
        double Lat(int y) => cover.North - (y + 0.5) * dLat;
        double Lon(int x) => cover.West + (x + 0.5) * dLon;

        var kind = new LandCover[n];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                kind[y * w + x] = cover.At(Lat(y), Lon(x));

        double cell = (dLat * frame.UnitsPerDegreeLat + dLon * frame.UnitsPerDegreeLon) / 2;
        var water = new bool[n];
        for (int k = 0; k < n; k++) water[k] = kind[k] == LandCover.Water;
        var fromBank = ShoreDistance(water, w, h, cell);

        // Bodies of water: cells that touch along a side.
        var body = new int[n];
        var bodies = new List<(int Cells, double Level, bool Open)>();
        var queue = new Queue<int>();
        var heights = new List<double>();
        for (int start = 0; start < n; start++)
        {
            if (!water[start] || body[start] != 0) continue;
            int id = bodies.Count + 1;
            bool onEdge = false;
            double widest = 0;
            heights.Clear();
            body[start] = id;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int k = queue.Dequeue(), x = k % w, y = k / w;
                heights.Add(horizon.Heights.At(Lat(y), Lon(x)));
                widest = Math.Max(widest, fromBank[k]);
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) onEdge = true;
                void Visit(int to)
                {
                    if (kind[to] != LandCover.Water || body[to] != 0) return;
                    body[to] = id;
                    queue.Enqueue(to);
                }
                if (x > 0) Visit(k - 1);
                if (x < w - 1) Visit(k + 1);
                if (y > 0) Visit(k - w);
                if (y < h - 1) Visit(k + w);
            }
            // Its level is the height in the middle of all its cells'. It is level if most of it is within a couple
            // of wu of that: the sea itself is often surveyed in patches a tide apart.
            heights.Sort();
            double level = heights[heights.Count / 2];
            int near = heights.Count(v => Math.Abs(v - level) <= LevelWithin);
            bool big = heights.Count >= BigCells || (onEdge && heights.Count >= EdgeCells);
            bodies.Add((heights.Count, level, big && widest >= FromBank && near >= heights.Count * 0.7));
        }

        int biggest = -1;
        for (int i = 0; i < bodies.Count; i++)
            if (bodies[i].Open && (biggest < 0 || bodies[i].Cells > bodies[biggest].Cells)) biggest = i;
        if (biggest < 0) return null;
        double seaLevel = bodies[biggest].Level;

        var sea = new bool[n];
        for (int k = 0; k < n; k++)
        {
            if (body[k] == 0) continue;
            var b = bodies[body[k] - 1];
            sea[k] = b.Open && Math.Abs(b.Level - seaLevel) <= LevelWithin;
        }
        // Beyond the national survey's own edge there is no land cover at all: out at sea, if it touches the sea.
        for (int k = 0; k < n; k++)
            if (sea[k]) queue.Enqueue(k);
        while (queue.Count > 0)
        {
            int k = queue.Dequeue(), x = k % w, y = k / w;
            void Visit(int to)
            {
                if (sea[to] || kind[to] != LandCover.Unknown) return;
                sea[to] = true;
                queue.Enqueue(to);
            }
            if (x > 0) Visit(k - 1);
            if (x < w - 1) Visit(k + 1);
            if (y > 0) Visit(k - w);
            if (y < h - 1) Visit(k + w);
        }

        // Land that isn't there: the surf broke in a ring round each, with nothing drawn in the middle.
        var looked = new bool[n];
        var patch = new List<int>();
        for (int start = 0; start < n; start++)
        {
            if (sea[start] || looked[start]) continue;
            patch.Clear();
            patch.Add(start);
            looked[start] = true;
            bool stays = false;
            for (int at = 0; at < patch.Count; at++)
            {
                int k = patch[at], x = k % w, y = k / w;
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) stays = true;
                else if (patch.Count <= IsletCells && horizon.Heights.At(Lat(y), Lon(x)) > seaLevel + IsletHeight) stays = true;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (x + dx < 0 || y + dy < 0 || x + dx >= w || y + dy >= h) continue;
                        int to = (y + dy) * w + x + dx;
                        if (sea[to] || looked[to]) continue;
                        looked[to] = true;
                        patch.Add(to);
                    }
            }
            if (!stays && patch.Count <= IsletCells)
                foreach (int k in patch) sea[k] = true;
        }

        return new Sea(w, h, cover.West, cover.South, cover.East, cover.North, sea, cell, seaLevel);
    }

    /// <summary>
    /// Signed distance from the shore for every cell (wu, positive on the water), by two sweeps over the grid that
    /// carry the nearest shore along rows, columns and diagonals, then smoothed over a couple of cells. The survey's
    /// edge isn't a shore: the sea goes on past it.
    /// </summary>
    private static float[] ShoreDistance(bool[] sea, int w, int h, double cell)
    {
        const float far = 1e6f, diagonal = 1.41421356f;
        float[] Sweep(bool from)
        {
            // Distance (in cells) from each cell to the nearest one where sea == from.
            var d = new float[w * h];
            for (int k = 0; k < d.Length; k++) d[k] = sea[k] == from ? 0 : far;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int k = y * w + x;
                    float v = d[k];
                    if (x > 0) v = Math.Min(v, d[k - 1] + 1);
                    if (y > 0) v = Math.Min(v, d[k - w] + 1);
                    if (x > 0 && y > 0) v = Math.Min(v, d[k - w - 1] + diagonal);
                    if (x < w - 1 && y > 0) v = Math.Min(v, d[k - w + 1] + diagonal);
                    d[k] = v;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int k = y * w + x;
                    float v = d[k];
                    if (x < w - 1) v = Math.Min(v, d[k + 1] + 1);
                    if (y < h - 1) v = Math.Min(v, d[k + w] + 1);
                    if (x < w - 1 && y < h - 1) v = Math.Min(v, d[k + w + 1] + diagonal);
                    if (x > 0 && y < h - 1) v = Math.Min(v, d[k + w - 1] + diagonal);
                    d[k] = v;
                }
            return d;
        }
        var toLand = Sweep(false);
        var toSea = Sweep(true);
        var s = new float[w * h];
        // (The shore runs along the cells' sides, half a cell from the middles either side of it. A grid that is all
        // sea has no shore: everywhere is far out.)
        const float furthest = 100;
        for (int k = 0; k < s.Length; k++)
            s[k] = (float)((sea[k] ? Math.Min(toLand[k], furthest) - 0.5f : 0.5f - Math.Min(toSea[k], furthest)) * cell);

        var t = new float[s.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    t[y * w + x] = (s[y * w + Math.Max(x - 1, 0)] + 2 * s[y * w + x] + s[y * w + Math.Min(x + 1, w - 1)]) / 4;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    s[y * w + x] = (t[Math.Max(y - 1, 0) * w + x] + 2 * t[y * w + x] + t[Math.Min(y + 1, h - 1) * w + x]) / 4;
        }
        return s;
    }

    /// <summary>The share of cells that are sea in the square of <see cref="OpenReach"/> cells each way round every cell.</summary>
    private static float[] Openness(bool[] sea, int w, int h)
    {
        // Running totals: sums[y, x] is the count of sea cells above and to the left.
        var sums = new int[(w + 1) * (h + 1)];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                sums[(y + 1) * (w + 1) + x + 1] = (sea[y * w + x] ? 1 : 0) + sums[y * (w + 1) + x + 1] + sums[(y + 1) * (w + 1) + x] - sums[y * (w + 1) + x];
        var open = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int x0 = Math.Max(x - OpenReach, 0), x1 = Math.Min(x + OpenReach + 1, w), y0 = Math.Max(y - OpenReach, 0), y1 = Math.Min(y + OpenReach + 1, h);
                int count = sums[y1 * (w + 1) + x1] - sums[y0 * (w + 1) + x1] - sums[y1 * (w + 1) + x0] + sums[y0 * (w + 1) + x0];
                open[y * w + x] = count / (float)((x1 - x0) * (y1 - y0));
            }
        return open;
    }
}
