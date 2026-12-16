using System.IO.Compression;
using System.Net;
using System.Text.Json;
using GrimesGolf.Core.Course;

/// <summary>
/// <c>shore &lt;course folder, or folder of courses&gt; [course id]...</c>: fetches the coast beside each course that has a
/// sea (<see cref="SeaSheet"/>) as a surveyed line and keeps it in the course's <c>horizon.cover</c>
/// (<see cref="Shoreline"/>), so the sea's edge follows the real shore. Run by <c>tools/make-course.ps1</c> for a new
/// course, and over a folder of courses to give the ones made before it theirs. A course without a sea is left alone.
/// <para>
/// In the United States the line is NOAA's Continually Updated Shoreline Product (CUSP: mean high water from lidar and
/// imagery, to a few meters, Great Lakes included), read from the vector tiles NOAA's Shoreline Data Explorer draws
/// (zoom 15, the full detail). Anywhere else, or where CUSP has nothing, it's OpenStreetMap's coastline from the Overpass
/// API. Every request has a timeout and a few retries with growing waits, goes one at a time with a pause between, and
/// is kept in <c>%LOCALAPPDATA%\SquareRange\shore-cache</c>, so running it again asks nothing it asked before.
/// </para>
/// </summary>
internal static class Shore
{
    /// <summary>How far past the course's ground the line is fetched for (wu): the field it's drawn into, and some.</summary>
    private const double Reach = ShoreField.Margin + 150;

    private const int Zoom = 15;
    private const string CuspTiles = "https://nsde.ngs.noaa.gov/cusp/tiles/{0}/{1}/{2}.pbf";
    public const string CuspCredit = "Shoreline: NOAA National Geodetic Survey, Continually Updated Shoreline Product";

    private static readonly string[] Overpass =
    [
        "https://overpass-api.de/api/interpreter",
        "https://overpass.private.coffee/api/interpreter",
        "https://maps.mail.ru/osm/tools/overpass/api/interpreter",
    ];

    /// <summary>Lines CUSP draws in the water rather than along the shore: they'd only confuse which side is the sea.</summary>
    private static readonly string[] OffShore = ["Breakwater", "Jetty", "Groin", "Pier", "Dolphin", "Piling"];

    private static readonly string Cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SquareRange", "shore-cache");

    private static readonly HttpClient Http = MakeClient();
    private static DateTime _lastRequest = DateTime.MinValue;

    private static HttpClient MakeClient()
    {
        var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate })
        {
            Timeout = TimeSpan.FromSeconds(90),
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GrimesGolf-course-tool/1.0");
        return http;
    }

    /// <param name="raiseVersion">Raise the version in <c>course.json</c> of each course whose cover is written.</param>
    /// <param name="onlyWithout">Leave alone a course whose cover has a line already.</param>
    public static int Run(string root, string[] ids, string source, bool raiseVersion = false, bool onlyWithout = false)
    {
        List<CoursePack> packs;
        if (File.Exists(Path.Combine(root, CoursePack.ManifestFile))) packs = [CoursePack.Read(root)];
        else
        {
            var (found, problems) = CourseLibrary.Find(root);
            foreach (var problem in problems) Console.Error.WriteLine(problem);
            packs = found.Where(p => ids.Length == 0 || ids.Contains(p.Id)).ToList();
        }
        int failed = 0;
        foreach (var pack in packs)
        {
            try { Console.WriteLine($"{pack.Id,-48} {Add(pack, source, raiseVersion, onlyWithout)}"); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or HttpRequestException or TaskCanceledException or JsonException)
            {
                Console.WriteLine($"{pack.Id,-48} failed: {ex.Message}");
                failed++;
            }
        }
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Fetches and keeps one course's shoreline; says what it did.</summary>
    private static string Add(CoursePack pack, string source, bool raiseVersion, bool onlyWithout)
    {
        string coverFile = Path.Combine(pack.Folder, CoursePack.HorizonCoverFile);
        if (!File.Exists(coverFile)) return "no land around";
        var course = pack.Load(ground: true, trees: false, shapeWater: false);
        if (course.Terrain is not { } terrain || course.Frame is not { } frame) return "no ground";
        if (pack.LoadHorizon() is not { Cover: { } cover } horizon) return "land around can't be read";
        if (onlyWithout && cover.Shoreline is { } had) return $"has a line already ({had.Source})";
        var plain = new Horizon(horizon.Heights, cover.WithShoreline(null));
        if (SeaSheet.Find(plain, frame, terrain) is null || Sea.Find(plain, frame) is not { } sea) return "no sea";

        var box = terrain.Area.Expand(Reach);
        double west = frame.Lon(box.Min), south = frame.Lat(box.Min), east = frame.Lon(box.Max), north = frame.Lat(box.Max);
        bool american = InUnitedStates((south + north) / 2, (west + east) / 2);
        Shoreline? line = null;
        string tried = "";
        if (source is "auto" or "cusp" && (american || source == "cusp"))
        {
            var pieces = CuspPieces(west, south, east, north);
            line = Make("NOAA CUSP", CuspCredit, pieces);
            tried = $"CUSP {pieces.Count} pieces";
        }
        if (line == null && source is "auto" or "osm")
        {
            var pieces = OsmPieces(west, south, east, north);
            line = Make("OpenStreetMap", null, pieces);
            tried += (tried.Length > 0 ? ", " : "") + $"OpenStreetMap {pieces.Count} ways";
        }
        // A "sea" that is really a big lake or a broad river has no coast in CUSP or OpenStreetMap's coastline: its
        // shore is the outline OpenStreetMap draws round the water itself.
        if (line == null && source is "auto" or "water")
        {
            var pieces = OsmWaterPieces(west, south, east, north);
            line = Make(SeaSheet.WaterSource, null, pieces);
            tried += (tried.Length > 0 ? ", " : "") + $"OpenStreetMap water {pieces.Count} ways";
        }
        if (line == null) return $"no shoreline found ({tried}); keeps the land cover's sea";

        string part = coverFile + ".part";
        using (var s = File.Create(part)) cover.WithShoreline(line).Save(s);
        // (Read back before it takes the place of the old one: a cover that doesn't load is never kept.)
        using (var s = File.OpenRead(part))
            if (LandCoverGrid.Load(s).Shoreline is not { } back || back.Lines.Count != line.Lines.Count)
                throw new InvalidDataException("the cover with its shoreline didn't read back");
        File.Move(part, coverFile, overwrite: true);
        string raised = raiseVersion ? $", version {RaiseVersion(pack.Folder)}" : "";
        int points = line.Lines.Sum(l => l.Count);
        double length = line.Lines.Sum(l => Enumerable.Range(1, l.Count - 1).Sum(i => frame.Point(l[i].Lat, l[i].Lon).DistanceTo(frame.Point(l[i - 1].Lat, l[i - 1].Lon))));
        return $"{line.Source}: {line.Lines.Count} lines, {points} points, {length / 1000:0.0} km ({tried}){raised}";

        Shoreline? Make(string name, string? credit, List<IReadOnlyList<GeoPoint>> pieces)
        {
            var lines = Shoreline.Oriented(Shoreline.Join(pieces), sea, frame);
            return lines.Count == 0 ? null : new Shoreline(name, credit, west, south, east, north, lines);
        }
    }

    /// <summary>Raises the version in a course folder's <c>course.json</c>, touching nothing else in it; returns the new one.</summary>
    internal static int RaiseVersion(string folder)
    {
        string manifest = Path.Combine(folder, CoursePack.ManifestFile);
        string text = File.ReadAllText(manifest);
        var match = System.Text.RegularExpressions.Regex.Match(text, "(\"version\"\\s*:\\s*)(\\d+)");
        int next = match.Success ? int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) + 1 : 2;
        text = match.Success
            ? text[..match.Groups[2].Index] + next.ToString(System.Globalization.CultureInfo.InvariantCulture) + text[(match.Groups[2].Index + match.Groups[2].Length)..]
            : throw new InvalidDataException($"{manifest} has no version to raise");
        File.WriteAllText(manifest, text);
        return next;
    }

    /// <summary>Whether a point is where CUSP may have a shore: the states, Alaska, Hawaii, Puerto Rico and the islands.</summary>
    private static bool InUnitedStates(double lat, double lon) =>
        (lat is >= 24 and <= 50 && lon is >= -125.5 and <= -66.5)      // the lower 48, the Great Lakes
        || (lat is >= 51 and <= 72 && (lon <= -129.5 || lon >= 172))   // Alaska
        || (lat is >= 18.5 and <= 22.6 && lon is >= -160.8 and <= -154.5)   // Hawaii
        || (lat is >= 17.5 and <= 18.7 && lon is >= -68 and <= -64.3)       // Puerto Rico, the Virgin Islands
        || (lat is >= 13 and <= 21 && lon is >= 144 and <= 146.5);          // Guam, the Marianas

    // ---- CUSP --------------------------------------------------------------------------------------------------------

    private static List<IReadOnlyList<GeoPoint>> CuspPieces(double west, double south, double east, double north)
    {
        var (x0, y0) = TileOf(north, west);
        var (x1, y1) = TileOf(south, east);
        var pieces = new List<IReadOnlyList<GeoPoint>>();
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
            {
                byte[] tile = Fetch(string.Format(CuspTiles, Zoom, x, y), Path.Combine(Cache, "cusp", $"{Zoom}", $"{x}", $"{y}.pbf"), absentOk: true);
                if (tile.Length > 0) pieces.AddRange(VectorTile.Lines(Unzipped(tile), Zoom, x, y, "tiles",
                    attrs => !(attrs.TryGetValue("ATTRIBUTE", out var a) && OffShore.Any(o => a.Contains(o, StringComparison.OrdinalIgnoreCase)))));
            }
        return pieces;
    }

    private static (int X, int Y) TileOf(double lat, double lon)
    {
        double n = 1 << Zoom;
        int x = (int)Math.Floor((lon + 180) / 360 * n);
        int y = (int)Math.Floor((1 - Math.Asinh(Math.Tan(lat * Math.PI / 180)) / Math.PI) / 2 * n);
        return (x, y);
    }

    private static byte[] Unzipped(byte[] data)
    {
        if (data.Length < 2 || data[0] != 0x1f || data[1] != 0x8b) return data;
        using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var o = new MemoryStream();
        gz.CopyTo(o);
        return o.ToArray();
    }

    // ---- OpenStreetMap -----------------------------------------------------------------------------------------------

    private static List<IReadOnlyList<GeoPoint>> OsmPieces(double west, double south, double east, double north) =>
        OverpassLines(west, south, east, north, bbox => $"[out:json][timeout:90];way[\"natural\"=\"coastline\"]({bbox});(._;>;);out body;");

    /// <summary>
    /// The outlines OpenStreetMap draws round lakes, reservoirs and rivers near a course (<c>natural=water</c>,
    /// <c>waterway=riverbank</c>, <c>landuse=reservoir</c>, as ways and as the ways of multipolygons, those near the
    /// box only): every pond is among them, but <see cref="Shoreline.Oriented"/> keeps only the stretches the land
    /// cover's open water lies along.
    /// </summary>
    private static List<IReadOnlyList<GeoPoint>> OsmWaterPieces(double west, double south, double east, double north) =>
        OverpassLines(west, south, east, north, bbox =>
            $"[out:json][timeout:120];(way[\"natural\"=\"water\"]({bbox});way[\"waterway\"=\"riverbank\"]({bbox});way[\"landuse\"=\"reservoir\"]({bbox});)->.a;" +
            $"(rel[\"natural\"=\"water\"]({bbox});rel[\"waterway\"=\"riverbank\"]({bbox});rel[\"landuse\"=\"reservoir\"]({bbox});)->.r;" +
            $"(way.a;way(r.r)({bbox}););(._;>;);out body;");

    private static List<IReadOnlyList<GeoPoint>> OverpassLines(double west, double south, double east, double north, Func<string, string> makeQuery)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string bbox = string.Format(inv, "{0:0.######},{1:0.######},{2:0.######},{3:0.######}", south, west, north, east);
        string query = makeQuery(bbox);
        string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(query)))[..16].ToLowerInvariant();
        string cached = Path.Combine(Cache, "osm", key + ".json");
        var servers = Environment.GetEnvironmentVariable("OVERPASS_COASTLINE_URL") is { Length: > 0 } own ? [own] : Overpass;
        byte[]? data = null;
        Exception? last = null;
        foreach (var server in servers)
        {
            try { data = Fetch(server + "?data=" + Uri.EscapeDataString(query), cached, absentOk: false, IsJson); break; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { last = ex; }
        }
        if (data == null) throw new HttpRequestException($"no Overpass server answered ({last?.Message})");

        using var doc = JsonDocument.Parse(data);
        var nodes = new Dictionary<long, GeoPoint>();
        var ways = new List<long[]>();
        foreach (var e in doc.RootElement.GetProperty("elements").EnumerateArray())
        {
            string type = e.GetProperty("type").GetString() ?? "";
            if (type == "node") nodes[e.GetProperty("id").GetInt64()] = new GeoPoint(e.GetProperty("lat").GetDouble(), e.GetProperty("lon").GetDouble());
            else if (type == "way" && e.TryGetProperty("nodes", out var refs)) ways.Add(refs.EnumerateArray().Select(r => r.GetInt64()).ToArray());
        }
        return ways.Select(w => (IReadOnlyList<GeoPoint>)w.Where(nodes.ContainsKey).Select(id => nodes[id]).ToArray()).Where(l => l.Count >= 2).ToList();

        static bool IsJson(byte[] body) => body.SkipWhile(b => b is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t').FirstOrDefault() == (byte)'{';
    }

    // ---- fetching ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// The body at a URL, from the cache if it was fetched before. With <paramref name="absentOk"/>, a 403 or 404 (a tile
    /// with nothing in it) is an empty body, and kept as one. A body <paramref name="looksRight"/> turns down is asked for
    /// again, and never cached.
    /// </summary>
    private static byte[] Fetch(string url, string cached, bool absentOk, Func<byte[], bool>? looksRight = null)
    {
        if (File.Exists(cached) && File.ReadAllBytes(cached) is var kept && (looksRight == null || looksRight(kept))) return kept;
        Exception? last = null;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (attempt > 0) Thread.Sleep(TimeSpan.FromSeconds(3 * attempt * attempt));
            // (One request at a time, a moment apart: these are free public services.)
            var wait = _lastRequest.AddMilliseconds(250) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) Thread.Sleep(wait);
            _lastRequest = DateTime.UtcNow;
            try
            {
                using var response = Http.GetAsync(url).GetAwaiter().GetResult();
                byte[] body;
                if (absentOk && response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) body = [];
                else if ((int)response.StatusCode is 429 or >= 500) throw new HttpRequestException($"{(int)response.StatusCode} from {new Uri(url).Host}");
                else
                {
                    response.EnsureSuccessStatusCode();
                    body = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                    // (A busy Overpass server answers 200 with a page of HTML saying so: tried again, never kept.)
                    if (looksRight != null && !looksRight(body)) throw new HttpRequestException($"not an answer from {new Uri(url).Host}");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
                File.WriteAllBytes(cached + ".part", body);
                File.Move(cached + ".part", cached, overwrite: true);
                return body;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                last = ex;
            }
        }
        throw new HttpRequestException($"{new Uri(url).Host} didn't answer: {last?.Message}", last);
    }
}

/// <summary>
/// The lines in one layer of a Mapbox vector tile (protocol buffers: layers of features, each a list of drawing
/// commands in tile units), as latitude and longitude, each clipped to the tile's own square so the pieces of a line
/// cut by the tiles meet end to end.
/// </summary>
internal static class VectorTile
{
    public static List<IReadOnlyList<GeoPoint>> Lines(byte[] tile, int zoom, int tx, int ty, string layerName, Func<Dictionary<string, string>, bool> keep)
    {
        var lines = new List<IReadOnlyList<GeoPoint>>();
        foreach (var (field, layer) in Messages(tile))
        {
            if (field != 3) continue;
            string name = "";
            uint extent = 4096;
            var keys = new List<string>();
            var values = new List<string>();
            var features = new List<byte[]>();
            int pos = 0;
            while (pos < layer.Length)
            {
                var (f, wire) = Key(layer, ref pos);
                if (wire == 2)
                {
                    var bytes = Bytes(layer, ref pos);
                    if (f == 1) name = System.Text.Encoding.UTF8.GetString(bytes);
                    else if (f == 2) features.Add(bytes);
                    else if (f == 3) keys.Add(System.Text.Encoding.UTF8.GetString(bytes));
                    else if (f == 4) values.Add(Value(bytes));
                }
                else if (f == 5 && wire == 0) extent = (uint)Varint(layer, ref pos);
                else Skip(layer, ref pos, wire);
            }
            if (name != layerName) continue;
            foreach (var feature in features)
            {
                var tags = new List<ulong>();
                var geometry = new List<ulong>();
                ulong type = 0;
                int p = 0;
                while (p < feature.Length)
                {
                    var (f, wire) = Key(feature, ref p);
                    if (f == 2 && wire == 2) tags = Packed(Bytes(feature, ref p));
                    else if (f == 3 && wire == 0) type = Varint(feature, ref p);
                    else if (f == 4 && wire == 2) geometry = Packed(Bytes(feature, ref p));
                    else Skip(feature, ref p, wire);
                }
                if (type != 2) continue;
                var attrs = new Dictionary<string, string>();
                for (int i = 0; i + 1 < tags.Count; i += 2)
                    if ((int)tags[i] < keys.Count && (int)tags[i + 1] < values.Count) attrs[keys[(int)tags[i]]] = values[(int)tags[i + 1]];
                if (!keep(attrs)) continue;
                foreach (var piece in Decode(geometry))
                    foreach (var clipped in Clip(piece, extent))
                        lines.Add(clipped.Select(q => ToGeo(q, extent, zoom, tx, ty)).ToArray());
            }
        }
        return lines;
    }

    private static GeoPoint ToGeo((double X, double Y) q, uint extent, int zoom, int tx, int ty)
    {
        double n = 1 << zoom;
        double x = (tx + q.X / extent) / n, y = (ty + q.Y / extent) / n;
        return new GeoPoint(Math.Atan(Math.Sinh(Math.PI * (1 - 2 * y))) * 180 / Math.PI, x * 360 - 180);
    }

    /// <summary>The line pieces a LineString feature's commands draw (move to, then line to; zigzag-coded steps).</summary>
    private static List<List<(double X, double Y)>> Decode(List<ulong> g)
    {
        var pieces = new List<List<(double, double)>>();
        long x = 0, y = 0;
        List<(double, double)>? current = null;
        int i = 0;
        while (i < g.Count)
        {
            uint command = (uint)g[i] & 7, count = (uint)g[i] >> 3;
            i++;
            if (command == 7) continue;
            for (uint c = 0; c < count && i + 1 < g.Count; c++)
            {
                x += Zig(g[i]); y += Zig(g[i + 1]);
                i += 2;
                if (command == 1)
                {
                    if (current is { Count: >= 2 }) pieces.Add(current);
                    current = [];
                }
                current?.Add((x, y));
            }
        }
        if (current is { Count: >= 2 }) pieces.Add(current);
        return pieces;
        static long Zig(ulong v) => (long)(v >> 1) ^ -(long)(v & 1);
    }

    /// <summary>The parts of a line inside the square 0..extent (a tile carries a margin of its neighbors' ground).</summary>
    private static List<List<(double X, double Y)>> Clip(List<(double X, double Y)> line, double extent)
    {
        var parts = new List<List<(double, double)>>();
        List<(double, double)>? part = null;
        for (int i = 1; i < line.Count; i++)
        {
            var a = line[i - 1]; var b = line[i];
            double t0 = 0, t1 = 1, dx = b.X - a.X, dy = b.Y - a.Y;
            bool inside = true;
            // (Liang-Barsky: the part of the segment between each pair of the square's sides.)
            foreach (var (p, q) in new[] { (-dx, a.X), (dx, extent - a.X), (-dy, a.Y), (dy, extent - a.Y) })
            {
                if (p == 0) { if (q < 0) { inside = false; break; } continue; }
                double r = q / p;
                if (p < 0) { if (r > t1) { inside = false; break; } if (r > t0) t0 = r; }
                else { if (r < t0) { inside = false; break; } if (r < t1) t1 = r; }
            }
            if (!inside) { if (part is { Count: >= 2 }) parts.Add(part); part = null; continue; }
            var from = (a.X + dx * t0, a.Y + dy * t0);
            var to = (a.X + dx * t1, a.Y + dy * t1);
            if (part == null || t0 > 0) { if (part is { Count: >= 2 }) parts.Add(part); part = [from]; }
            part.Add(to);
            if (t1 < 1) { if (part.Count >= 2) parts.Add(part); part = null; }
        }
        if (part is { Count: >= 2 }) parts.Add(part);
        return parts;
    }

    private static IEnumerable<(int Field, byte[] Bytes)> Messages(byte[] data)
    {
        int pos = 0;
        while (pos < data.Length)
        {
            var (f, wire) = Key(data, ref pos);
            if (wire == 2) yield return (f, Bytes(data, ref pos));
            else Skip(data, ref pos, wire);
        }
    }

    private static string Value(byte[] bytes)
    {
        int pos = 0;
        while (pos < bytes.Length)
        {
            var (f, wire) = Key(bytes, ref pos);
            if (f == 1 && wire == 2) return System.Text.Encoding.UTF8.GetString(Bytes(bytes, ref pos));
            if (wire == 0) return Varint(bytes, ref pos).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Skip(bytes, ref pos, wire);
        }
        return "";
    }

    private static (int Field, int Wire) Key(byte[] b, ref int pos)
    {
        ulong k = Varint(b, ref pos);
        return ((int)(k >> 3), (int)(k & 7));
    }

    private static ulong Varint(byte[] b, ref int pos)
    {
        ulong r = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (pos >= b.Length) throw new InvalidDataException("A vector tile ends in the middle of a number.");
            byte c = b[pos++];
            r |= (ulong)(c & 0x7f) << shift;
            if (c < 0x80) return r;
        }
        throw new InvalidDataException("A vector tile has a number too long.");
    }

    private static byte[] Bytes(byte[] b, ref int pos)
    {
        int n = (int)Varint(b, ref pos);
        if (n < 0 || pos + n > b.Length) throw new InvalidDataException("A vector tile is cut short.");
        var r = b.AsSpan(pos, n).ToArray();
        pos += n;
        return r;
    }

    private static List<ulong> Packed(byte[] b)
    {
        var r = new List<ulong>();
        int pos = 0;
        while (pos < b.Length) r.Add(Varint(b, ref pos));
        return r;
    }

    private static void Skip(byte[] b, ref int pos, int wire)
    {
        switch (wire)
        {
            case 0: Varint(b, ref pos); break;
            case 1: pos += 8; break;
            case 2: Bytes(b, ref pos); break;
            case 5: pos += 4; break;
            default: throw new InvalidDataException($"A vector tile has a field of unknown kind {wire}.");
        }
    }
}
