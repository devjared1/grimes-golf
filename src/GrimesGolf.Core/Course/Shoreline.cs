namespace GrimesGolf.Core.Course;

/// <summary>
/// The coast beside a course as a line: where the sea meets the land, from a survey of the shore (NOAA's Continually
/// Updated Shoreline Product in the United States, OpenStreetMap's coastline elsewhere), fetched when the course is
/// made (<c>CourseTool shore</c>) and kept after the cells of its <c>horizon.cover</c> (<see cref="LandCoverGrid"/>).
/// The 30 m land cover finds the sea (<see cref="Sea"/>); this puts its edge where the shore really is, to within a few
/// meters, and smooth rather than in the cover's steps (<see cref="ShoreField"/>).
/// <para>
/// Each line runs with the water on its right (as OpenStreetMap draws its coastline), which the course tool works out
/// against the land cover when it fetches the line (<see cref="Oriented"/>), so loading a course needs nothing but the
/// line. <see cref="West"/> to <see cref="North"/> is the box it was fetched for: inside it, a shore with no line near it
/// isn't a coast the survey knows (the cover's shore stands there).
/// </para>
/// <para>
/// In the file: "SHORE1", the length in bytes of what follows, then the source's name and its credit (each a length
/// and UTF-8 text; an empty credit is none), the box (four doubles), the number of lines, and for each its number of
/// points and the points as latitude and longitude in ten-millionths of a degree, each the change from the one before
/// (the first from 0). Versions of the app from before it stop reading after the cells (or the credit), so a course
/// with a shoreline still installs and loads there, with the cover's sea.
/// </para>
/// </summary>
public sealed class Shoreline
{
    /// <summary>The tag the section starts with.</summary>
    internal static ReadOnlySpan<byte> Tag => "SHORE1"u8;

    /// <summary>At most this many points are read (a broken file is never worth running out of memory over).</summary>
    public const int MaxPoints = 4_000_000;

    private const double Unit = 1e7;

    public Shoreline(string source, string? credit, double west, double south, double east, double north, IReadOnlyList<IReadOnlyList<GeoPoint>> lines)
    {
        Source = source; Credit = string.IsNullOrEmpty(credit) ? null : credit;
        West = west; South = south; East = east; North = north;
        Lines = lines;
    }

    /// <summary>Where the line came from ("NOAA CUSP", "OpenStreetMap"), for the course tool's reports.</summary>
    public string Source { get; }

    /// <summary>Who to credit for it, shown with the course's other credits; null where the course's map credit already covers it.</summary>
    public string? Credit { get; }

    public double West { get; }
    public double South { get; }
    public double East { get; }
    public double North { get; }

    /// <summary>The shore, each line with the water on its right.</summary>
    public IReadOnlyList<IReadOnlyList<GeoPoint>> Lines { get; }

    /// <summary>Whether a point is inside the box the line was fetched for.</summary>
    public bool Covers(double lat, double lon) => lat >= South && lat <= North && lon >= West && lon <= East;

    /// <summary>Writes the section, tag and all.</summary>
    public void Write(BinaryWriter w)
    {
        using var body = new MemoryStream();
        using (var b = new BinaryWriter(body, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            void Text(string? s)
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(s ?? "");
                b.Write(bytes.Length);
                b.Write(bytes);
            }
            Text(Source);
            Text(Credit);
            b.Write(West); b.Write(South); b.Write(East); b.Write(North);
            b.Write(Lines.Count);
            foreach (var line in Lines)
            {
                b.Write(line.Count);
                long lat = 0, lon = 0;
                foreach (var p in line)
                {
                    long la = (long)Math.Round(p.Lat * Unit), lo = (long)Math.Round(p.Lon * Unit);
                    b.Write((int)(la - lat)); b.Write((int)(lo - lon));
                    lat = la; lon = lo;
                }
            }
        }
        w.Write(Tag);
        w.Write((int)body.Length);
        w.Write(body.GetBuffer(), 0, (int)body.Length);
    }

    /// <summary>Reads the section after its tag. Throws <see cref="InvalidDataException"/> (or an end of stream) if it's broken.</summary>
    internal static Shoreline Read(BinaryReader r)
    {
        int length = r.ReadInt32();
        if (length <= 0 || length > MaxPoints * 8 + (1 << 20)) throw new InvalidDataException("Bad shoreline length.");
        var body = r.ReadBytes(length);
        if (body.Length != length) throw new EndOfStreamException();
        using var b = new BinaryReader(new MemoryStream(body));
        string Text()
        {
            int n = b.ReadInt32();
            if (n < 0 || n > 4096) throw new InvalidDataException("Bad shoreline text.");
            return System.Text.Encoding.UTF8.GetString(b.ReadBytes(n));
        }
        string source = Text(), credit = Text();
        double west = b.ReadDouble(), south = b.ReadDouble(), east = b.ReadDouble(), north = b.ReadDouble();
        if (!(east > west && north > south)) throw new InvalidDataException("Bad shoreline box.");
        int count = b.ReadInt32();
        if (count < 0 || count > MaxPoints) throw new InvalidDataException("Bad shoreline count.");
        var lines = new List<IReadOnlyList<GeoPoint>>(count);
        long total = 0;
        for (int i = 0; i < count; i++)
        {
            int n = b.ReadInt32();
            total += n;
            if (n < 0 || total > MaxPoints) throw new InvalidDataException("Bad shoreline line.");
            var line = new GeoPoint[n];
            long lat = 0, lon = 0;
            for (int k = 0; k < n; k++)
            {
                lat += b.ReadInt32(); lon += b.ReadInt32();
                line[k] = new GeoPoint(lat / Unit, lon / Unit);
            }
            lines.Add(line);
        }
        return new Shoreline(source, credit, west, south, east, north, lines);
    }

    /// <summary>
    /// Pieces of shore (as a survey hands them over: cut where its tiles or its sources meet, each running either way)
    /// joined into lines wherever one ends within <paramref name="within"/> degrees of where another begins or ends.
    /// </summary>
    public static List<List<GeoPoint>> Join(IEnumerable<IReadOnlyList<GeoPoint>> pieces, double within = 2e-5)
    {
        var open = pieces.Where(p => p.Count >= 2).Select(p => new List<GeoPoint>(p)).ToList();
        bool Near(GeoPoint a, GeoPoint b) => Math.Abs(a.Lat - b.Lat) <= within && Math.Abs(a.Lon - b.Lon) <= within;
        // Ends are looked up by a grid of cells a little bigger than the tolerance.
        double cell = Math.Max(within * 4, 1e-7);
        (long, long) Key(GeoPoint p) => ((long)Math.Floor(p.Lat / cell), (long)Math.Floor(p.Lon / cell));
        var ends = new Dictionary<(long, long), List<int>>();
        void Index(int i, GeoPoint p)
        {
            var k = Key(p);
            if (!ends.TryGetValue(k, out var list)) ends[k] = list = [];
            list.Add(i);
        }
        for (int i = 0; i < open.Count; i++) { Index(i, open[i][0]); Index(i, open[i][^1]); }
        var used = new bool[open.Count];
        int? Partner(int self, GeoPoint at)
        {
            var (a, b) = Key(at);
            for (long da = -1; da <= 1; da++)
                for (long db = -1; db <= 1; db++)
                    if (ends.TryGetValue((a + da, b + db), out var list))
                        foreach (int j in list)
                            if (j != self && !used[j] && (Near(open[j][0], at) || Near(open[j][^1], at))) return j;
            return null;
        }
        var joined = new List<List<GeoPoint>>();
        for (int i = 0; i < open.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            var line = open[i];
            // On from its end, then back from its start.
            for (int side = 0; side < 2; side++)
            {
                while (Partner(i, line[^1]) is { } j)
                {
                    used[j] = true;
                    var next = open[j];
                    if (!Near(next[0], line[^1])) next.Reverse();
                    line.AddRange(next.Skip(1));
                }
                line.Reverse();
            }
            // (Back the way it was found: reversed twice.)
            if (line.Count >= 2) joined.Add(line);
        }
        return joined;
    }

    /// <summary>
    /// Lines turned to run with the water on their right, by asking the land cover's sea which side of each is the
    /// water (<see cref="Sea.ShoreAt"/>, a little way out to either side along its length). A line the cover can't
    /// decide (a pond's bank, or the shore of an islet too small for 30 m cells) is left out: the cover's own shore
    /// stands there. It's how the distance changes across the line that counts, not which side of the cover's shore
    /// the line is on: a beach the cover puts well inland or well out to sea is still turned the right way.
    /// </summary>
    /// <remarks>
    /// A closed line (an island, a rock, a pond) is turned or left out whole. An open one is decided along its length,
    /// a stretch at a time: joining a survey's pieces end to end runs a beach on into the banks of a marsh's creeks
    /// wherever they meet, and the creeks' banks, which the cover can't tell apart, mustn't outvote the beach.
    /// </remarks>
    public static List<IReadOnlyList<GeoPoint>> Oriented(IEnumerable<IReadOnlyList<GeoPoint>> lines, Sea sea, GeoFrame frame)
    {
        const double off = 30, decided = 0.2, far = 400, window = 150, shortest = 30;
        var kept = new List<IReadOnlyList<GeoPoint>>();
        foreach (var line in lines)
        {
            int n = line.Count - 1;
            if (n < 1) continue;
            // Each piece's vote (+1: the water's on its right, as far as the cover can say) and length.
            var vote = new double[n];
            var length = new double[n];
            for (int i = 0; i < n; i++)
            {
                var a = frame.Point(line[i].Lat, line[i].Lon);
                var b = frame.Point(line[i + 1].Lat, line[i + 1].Lon);
                var d = b - a;
                double l = d.Length;
                if (l < 1e-9) continue;
                var right = new P2(-d.Z, d.X) * (1 / l);
                var m = (a + b) * 0.5;
                double Shore(P2 p) => Math.Clamp(sea.ShoreAt(frame.Lat(p), frame.Lon(p)), -far, far);
                vote[i] = (Shore(m + right * off) - Shore(m - right * off)) / (off * 4);
                length[i] = l;
            }
            if (line[0] == line[^1])
            {
                double mean = vote.Zip(length, (v, l) => v * l).Sum() / Math.Max(length.Sum(), 1e-9);
                if (mean > decided) kept.Add(line);
                else if (mean < -decided) kept.Add(line.Reverse().ToArray());
                continue;
            }
            // Each piece's side, from the votes of the line within a window's length either way along it.
            var side = new int[n];
            double sum = 0, weight = 0;
            int lo = 0, hi = 0;
            var start = new double[n + 1];
            for (int i = 0; i < n; i++) start[i + 1] = start[i] + length[i];
            for (int i = 0; i < n; i++)
            {
                double centre = (start[i] + start[i + 1]) / 2;
                while (hi < n && start[hi] < centre + window) { sum += vote[hi] * length[hi]; weight += length[hi]; hi++; }
                while (lo < hi && start[lo + 1] < centre - window) { sum -= vote[lo] * length[lo]; weight -= length[lo]; lo++; }
                double mean = weight > 1e-9 ? sum / weight : 0;
                side[i] = mean > decided ? 1 : mean < -decided ? -1 : 0;
            }
            // A stretch the cover can't decide (a headland too thin for its cells) goes the way the line on both sides
            // of it does, if they agree: it's the same shore running on. (At an end, it may be a creek's bank.)
            for (int i = 0; i < n;)
            {
                int j = i;
                while (j < n && side[j] == side[i]) j++;
                if (side[i] == 0)
                {
                    int before = i > 0 ? side[i - 1] : 0, after = j < n ? side[j] : 0;
                    int fill = before == after ? before : 0;
                    for (int k = i; k < j; k++) side[k] = fill;
                }
                i = j;
            }
            // Each stretch on one side, kept as a line of its own.
            for (int i = 0; i < n;)
            {
                int j = i;
                while (j < n && side[j] == side[i]) j++;
                if (side[i] != 0 && start[j] - start[i] >= shortest)
                {
                    var stretch = new GeoPoint[j - i + 1];
                    for (int k = i; k <= j; k++) stretch[k - i] = line[k];
                    if (side[i] < 0) Array.Reverse(stretch);
                    kept.Add(stretch);
                }
                i = j;
            }
        }
        return kept;
    }
}

/// <summary>A point by latitude and longitude (degrees).</summary>
public readonly record struct GeoPoint(double Lat, double Lon);
