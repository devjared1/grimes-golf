// Shared by fetch-elevation.ps1 and fetch-horizon.ps1 (loaded with Add-Type -Path): downloading GeoTIFFs, whole from an
// ArcGIS ImageServer or a window of a cloud-optimized GeoTIFF read by HTTP ranges, and writing the app's .dem and
// .cover files from them. Windows PowerShell compiles it with its own C# 5 compiler, so it keeps to C# 5 (no string
// interpolation, no ?., no expression-bodied members) and .NET Framework 4 (no ZLibStream: zlib is read with
// DeflateStream after its two-byte header).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;

namespace GrimesGolf.Tools
{
    /// <summary>
    /// HTTP with a timeout on every request, retries with backoff, and one deadline for the whole run, so a fetch either
    /// finishes or fails clearly instead of waiting on a server that stopped answering.
    /// </summary>
    public static class Net
    {
        /// <summary>When the run gives up (UTC). Every request is cut short to end by then.</summary>
        public static DateTime Deadline = DateTime.MaxValue;
        /// <summary>The longest one request may take, start to end of the download.</summary>
        public static int TimeoutMs = 120000;
        /// <summary>What happened (retries, fallbacks), for the script to show: Windows PowerShell jobs don't see Console.</summary>
        public static readonly List<string> Log = new List<string>();

        static Net()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 8;
        }

        public static double SecondsLeft { get { return Deadline == DateTime.MaxValue ? 1e9 : (Deadline - DateTime.UtcNow).TotalSeconds; } }

        /// <summary>
        /// The body of a GET (bytes from..to inclusive when to >= 0), or null if the server says there's no such file (404,
        /// or 403 from S3 for a key that doesn't exist). Retries timeouts, dropped connections, 429 and 5xx answers, waiting
        /// 5, 15, 45 s between tries, until <paramref name="tries"/> or the deadline runs out; then throws.
        /// </summary>
        public static byte[] Get(string url, long from, long to, string what, int tries)
        {
            Exception last = null;
            for (int attempt = 1; attempt <= tries; attempt++)
            {
                double left = SecondsLeft;
                if (left < 3) break;
                int timeout = (int)Math.Min(TimeoutMs, left * 1000);
                try
                {
                    return Once(url, from, to, timeout);
                }
                catch (WebException ex)
                {
                    var response = ex.Response as HttpWebResponse;
                    int code = response == null ? 0 : (int)response.StatusCode;
                    if (response != null) response.Close();
                    if (code == 404 || (code == 403 && url.Contains(".s3."))) return null;
                    if (code != 0 && code != 408 && code != 429 && code < 500) throw new IOException(what + ": " + ex.Message, ex);
                    last = ex;
                }
                catch (IOException ex) { last = ex; }
                catch (TimeoutException ex) { last = ex; }
                if (attempt == tries) break;
                int wait = attempt == 1 ? 5 : attempt == 2 ? 15 : 45;
                if (SecondsLeft < wait + 10) break;
                Log.Add(string.Format("{0}: no answer ({1}); trying again in {2} s", what, last.Message, wait));
                System.Threading.Thread.Sleep(wait * 1000);
            }
            throw new IOException(what + " failed" + (last == null ? " (out of time)" : ": " + last.Message), last);
        }

        private static byte[] Once(string url, long from, long to, int timeoutMs)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = Math.Min(timeoutMs, 60000);
            request.UserAgent = "GrimesGolf-course-tools";
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (to >= 0) request.AddRange(from, to);
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                var buffer = new byte[1 << 16];
                int n;
                while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ms.Write(buffer, 0, n);
                    if (clock.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("the download took over " + timeoutMs / 1000 + " s");
                }
                byte[] body = ms.ToArray();
                // A server that ignores Range sends the whole file: cut out the part asked for.
                if (to >= 0 && response.StatusCode == HttpStatusCode.OK && body.Length > to - from + 1)
                {
                    var part = new byte[to - from + 1];
                    Array.Copy(body, from, part, 0, part.Length);
                    return part;
                }
                return body;
            }
        }
    }

    /// <summary>
    /// A grid on latitude and longitude, rows north to south: heights (<see cref="F"/>) or class codes (<see cref="B"/>).
    /// <see cref="West"/> and <see cref="North"/> are the outer edges of the first cell.
    /// </summary>
    public sealed class Grid
    {
        public int Width, Height;
        public double West, North, DX, DY;
        public float[] F;
        public byte[] B;
        /// <summary>The file's no-data value, if it says one.</summary>
        public double? NoData;

        public double East { get { return West + DX * Width; } }
        public double South { get { return North - DY * Height; } }
        public double Lon(int x) { return West + (x + 0.5) * DX; }
        public double Lat(int y) { return North - (y + 0.5) * DY; }

        /// <summary>How many cells have no height (the very large or small values services mark no-data with).</summary>
        public int MissingHeights()
        {
            int count = 0;
            foreach (float z in F) if (!(z > -500 && z < 9000) || (NoData.HasValue && z == (float)NoData.Value)) count++;
            return count;
        }

        public bool Holds(double lat, double lon)
        {
            return lon >= West && lon <= East && lat >= South && lat <= North;
        }

        /// <summary>The height at a point, between the four nearest cells; NaN outside the grid.</summary>
        public float HeightAt(double lat, double lon)
        {
            if (!Holds(lat, lon)) return float.NaN;
            double fx = (lon - West) / DX - 0.5, fy = (North - lat) / DY - 0.5;
            int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
            double tx = fx - x0, ty = fy - y0;
            int xa = Math.Max(0, Math.Min(Width - 1, x0)), xb = Math.Max(0, Math.Min(Width - 1, x0 + 1));
            int ya = Math.Max(0, Math.Min(Height - 1, y0)), yb = Math.Max(0, Math.Min(Height - 1, y0 + 1));
            double top = F[ya * Width + xa] * (1 - tx) + F[ya * Width + xb] * tx;
            double bottom = F[yb * Width + xa] * (1 - tx) + F[yb * Width + xb] * tx;
            return (float)(top * (1 - ty) + bottom * ty);
        }

        /// <summary>The code of the cell holding a point; -1 outside the grid.</summary>
        public int Code(double lat, double lon)
        {
            if (!Holds(lat, lon)) return -1;
            int x = Math.Min(Width - 1, (int)((lon - West) / DX)), y = Math.Min(Height - 1, (int)((North - lat) / DY));
            return B[y * Width + x];
        }
    }

    /// <summary>Reads GeoTIFFs in EPSG:4326: uncompressed, Deflate or LZW, tiled or in strips, with any of the three predictors.</summary>
    public static class Tiff
    {
        private sealed class Ifd
        {
            public int Width, Height, Bits = 1, Format = 1, Compression = 1, Predictor = 1, TileW, TileH, RowsPerStrip;
            public long[] Offsets, Counts;
            public double[] Scale, Tie;
            public string NoData;
        }

        /// <summary>A whole GeoTIFF file (what an ImageServer sends).</summary>
        public static Grid Read(byte[] file)
        {
            var ifds = Ifds(file, null);
            if (ifds.Count == 0) throw new InvalidDataException("No image in the TIFF.");
            var d = ifds[0];
            if (d.Scale == null || d.Tie == null) throw new InvalidDataException("Missing GeoTIFF georeferencing.");
            var g = NewGrid(d, 0, 0, d.Width, d.Height, d.Scale[0], d.Scale[1], d.Tie[3], d.Tie[4]);
            int chunkW = d.TileW > 0 ? d.TileW : d.Width, chunkH = d.TileW > 0 ? d.TileH : (d.RowsPerStrip > 0 ? d.RowsPerStrip : d.Height);
            int across = (d.Width + chunkW - 1) / chunkW;
            for (int t = 0; t < d.Offsets.Length; t++)
            {
                long count = d.Counts != null ? d.Counts[t] : file.Length - d.Offsets[t];
                count = Math.Min(count, file.Length - d.Offsets[t]);
                var raw = new byte[count];
                Array.Copy(file, d.Offsets[t], raw, 0, count);
                Place(d, Decode(d, raw, chunkW, chunkH), g, (t % across) * chunkW, (t / across) * chunkH, 0, 0, chunkW, chunkH);
            }
            return g;
        }

        /// <summary>
        /// The part of a cloud-optimized GeoTIFF that covers a box, read by HTTP ranges from the coarsest of its images
        /// whose cells are no bigger than <paramref name="cellDeg"/> (degrees of latitude). Null if there's no such file.
        /// </summary>
        public static Grid ReadWindow(string url, double west, double south, double east, double north, double cellDeg, string what)
        {
            byte[] head = Net.Get(url, 0, 65535, what, 4);
            if (head == null) return null;
            Func<long, long, byte[]> fetch = (at, n) => Net.Get(url, at, at + n - 1, what, 4);
            var ifds = Ifds(head, fetch);
            if (ifds.Count == 0) throw new InvalidDataException(what + ": no image in the file.");
            var full = ifds[0];
            if (full.Scale == null || full.Tie == null) throw new InvalidDataException(what + ": missing georeferencing.");
            // Overviews are the same area in fewer cells.
            Ifd use = full;
            foreach (var d in ifds)
            {
                if (d.TileW == 0) continue;
                double dy = full.Scale[1] * full.Height / d.Height;
                if (dy <= cellDeg * 1.01 && d.Width < use.Width) use = d;
            }
            double dx = full.Scale[0] * full.Width / use.Width, dyUse = full.Scale[1] * full.Height / use.Height;
            double w0 = full.Tie[3], n0 = full.Tie[4];
            int x0 = Math.Max(0, (int)Math.Floor((west - w0) / dx)), x1 = Math.Min(use.Width, (int)Math.Ceiling((east - w0) / dx));
            int y0 = Math.Max(0, (int)Math.Floor((n0 - north) / dyUse)), y1 = Math.Min(use.Height, (int)Math.Ceiling((n0 - south) / dyUse));
            if (x1 <= x0 || y1 <= y0) return null;
            var g = NewGrid(use, x0, y0, x1 - x0, y1 - y0, dx, dyUse, w0, n0);
            g.NoData = ParseNoData(full.NoData);
            int across = (use.Width + use.TileW - 1) / use.TileW;
            for (int ty = y0 / use.TileH; ty <= (y1 - 1) / use.TileH; ty++)
                for (int tx = x0 / use.TileW; tx <= (x1 - 1) / use.TileW; tx++)
                {
                    int t = ty * across + tx;
                    if (use.Counts[t] == 0) continue;   // (a sparse tile: all no-data)
                    byte[] raw = Net.Get(url, use.Offsets[t], use.Offsets[t] + use.Counts[t] - 1, what, 4);
                    if (raw == null) throw new IOException(what + ": a part of the file is missing.");
                    Place(use, Decode(use, raw, use.TileW, use.TileH), g, tx * use.TileW, ty * use.TileH, x0, y0, use.TileW, use.TileH);
                }
            return g;
        }

        private static double? ParseNoData(string s)
        {
            double v;
            if (s != null && double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return v;
            return null;
        }

        private static Grid NewGrid(Ifd d, int x0, int y0, int w, int h, double dx, double dy, double west, double north)
        {
            if (!((d.Bits == 32 && d.Format == 3) || (d.Bits == 8 && d.Format == 1))) throw new InvalidDataException("Expected float32 heights or 8-bit classes.");
            var g = new Grid { Width = w, Height = h, DX = dx, DY = dy, West = west + x0 * dx, North = north - y0 * dy, NoData = ParseNoData(d.NoData) };
            if (d.Bits == 32) g.F = new float[w * h]; else g.B = new byte[w * h];
            return g;
        }

        /// <summary>Copies a decoded tile or strip at (cx, cy) of the image into the grid, which starts at (gx, gy).</summary>
        private static void Place(Ifd d, byte[] cells, Grid g, int cx, int cy, int gx, int gy, int cw, int ch)
        {
            for (int r = 0; r < ch; r++)
            {
                int y = cy + r - gy;
                if (y < 0 || y >= g.Height) continue;
                for (int c = 0; c < cw; c++)
                {
                    int x = cx + c - gx;
                    if (x < 0 || x >= g.Width) continue;
                    int i = r * cw + c;
                    if (g.F != null) { if (4 * i + 3 < cells.Length) g.F[y * g.Width + x] = BitConverter.ToSingle(cells, 4 * i); }
                    else if (i < cells.Length) g.B[y * g.Width + x] = cells[i];
                }
            }
        }

        private static byte[] Decode(Ifd d, byte[] raw, int w, int h)
        {
            int bytes = d.Bits / 8;
            byte[] b;
            if (d.Compression == 1) b = raw;
            else if (d.Compression == 8 || d.Compression == 32946) b = Inflate(raw, w * h * bytes);
            else if (d.Compression == 5) b = Lzw(raw, w * h * bytes);
            else throw new InvalidDataException("TIFF compression " + d.Compression + " isn't read here.");
            int rowBytes = w * bytes;
            if (d.Predictor == 2)
                for (int r = 0; r < h && (r + 1) * rowBytes <= b.Length; r++)
                {
                    int o = r * rowBytes;
                    if (bytes == 1) for (int i = 1; i < w; i++) b[o + i] += b[o + i - 1];
                    else if (bytes == 4)
                        for (int i = 1; i < w; i++)
                            BitConverter.GetBytes(BitConverter.ToInt32(b, o + 4 * i) + BitConverter.ToInt32(b, o + 4 * i - 4)).CopyTo(b, o + 4 * i);
                }
            else if (d.Predictor == 3)
            {
                // Floating point: each row is bytes differenced, then stored most significant byte first, a plane per byte.
                var row = new byte[rowBytes];
                for (int r = 0; r < h && (r + 1) * rowBytes <= b.Length; r++)
                {
                    int o = r * rowBytes;
                    for (int i = 1; i < rowBytes; i++) b[o + i] += b[o + i - 1];
                    for (int i = 0; i < w; i++)
                        for (int k = 0; k < bytes; k++) row[bytes * i + k] = b[o + (bytes - 1 - k) * w + i];
                    Array.Copy(row, 0, b, o, rowBytes);
                }
            }
            return b;
        }

        private static byte[] Inflate(byte[] raw, int size)
        {
            int skip = raw.Length > 2 && (raw[0] & 0x0F) == 8 ? 2 : 0;   // the zlib header
            var output = new byte[size];
            using (var ds = new DeflateStream(new MemoryStream(raw, skip, raw.Length - skip), CompressionMode.Decompress))
            {
                int at = 0, n;
                while (at < size && (n = ds.Read(output, at, size - at)) > 0) at += n;
            }
            return output;
        }

        /// <summary>TIFF's LZW: codes of 9 to 12 bits, most significant bit first, widening one code early.</summary>
        private static byte[] Lzw(byte[] raw, int size)
        {
            var output = new byte[size];
            var prefix = new int[4096];
            var suffix = new byte[4096];
            var length = new int[4096];
            for (int i = 0; i < 256; i++) { suffix[i] = (byte)i; length[i] = 1; prefix[i] = -1; }
            int next = 258, bits = 9, old = -1, at = 0;
            long bitPos = 0, totalBits = (long)raw.Length * 8;
            var stack = new byte[4096];
            while (bitPos + bits <= totalBits && at < size)
            {
                int code = 0;
                for (int k = 0; k < bits; k++)
                {
                    long p = bitPos + k;
                    code = (code << 1) | ((raw[p >> 3] >> (7 - (int)(p & 7))) & 1);
                }
                bitPos += bits;
                if (code == 257) break;
                if (code == 256) { next = 258; bits = 9; old = -1; continue; }
                int emit = code;
                byte first;
                int depth = 0;
                if (code < next)
                {
                    for (int c = code; c >= 0; c = prefix[c]) stack[depth++] = suffix[c];
                    first = stack[depth - 1];
                }
                else
                {
                    if (old < 0) throw new InvalidDataException("Bad LZW data.");
                    int c0 = old;
                    for (int c = c0; c >= 0; c = prefix[c]) stack[depth++] = suffix[c];
                    first = stack[depth - 1];
                    // The new code is old's string and its own first byte.
                    Array.Copy(stack, 0, stack, 1, depth);
                    stack[0] = first;
                    depth++;
                }
                for (int k = depth - 1; k >= 0 && at < size; k--) output[at++] = stack[k];
                if (old >= 0 && next < 4096)
                {
                    prefix[next] = old;
                    suffix[next] = first;
                    length[next] = length[old] + 1;
                    next++;
                }
                old = emit;
                if (next + 1 >= (1 << bits) && bits < 12) bits++;
            }
            return output;
        }

        private static List<Ifd> Ifds(byte[] b, Func<long, long, byte[]> fetch)
        {
            if (b.Length < 16 || b[0] != 'I' || b[1] != 'I') throw new InvalidDataException("Expected a little-endian TIFF" + (b.Length > 0 && b[0] == '{' || b.Length > 0 && b[0] == '<' ? ": the server sent " + Encoding.ASCII.GetString(b, 0, Math.Min(300, b.Length)) : "."));
            bool big = BitConverter.ToUInt16(b, 2) == 43;
            long offset = big ? (long)BitConverter.ToUInt64(b, 8) : BitConverter.ToUInt32(b, 4);
            var list = new List<Ifd>();
            while (offset > 0 && offset + 16 < b.Length && list.Count < 32)
            {
                long count = big ? (long)BitConverter.ToUInt64(b, (int)offset) : BitConverter.ToUInt16(b, (int)offset);
                long p = offset + (big ? 8 : 2);
                var d = new Ifd();
                for (long i = 0; i < count; i++, p += big ? 20 : 12)
                {
                    int tag = BitConverter.ToUInt16(b, (int)p), type = BitConverter.ToUInt16(b, (int)p + 2);
                    long n = big ? (long)BitConverter.ToUInt64(b, (int)p + 4) : BitConverter.ToUInt32(b, (int)p + 4);
                    int size = type == 3 ? 2 : type == 12 || type == 16 || type == 17 ? 8 : type == 1 || type == 2 || type == 6 || type == 7 ? 1 : 4;
                    long valueAt = p + (big ? 12 : 8);
                    long at = n * size <= (big ? 8 : 4) ? valueAt : big ? (long)BitConverter.ToUInt64(b, (int)valueAt) : BitConverter.ToUInt32(b, (int)valueAt);
                    byte[] src = b;
                    long srcAt = at;
                    if (at + n * size > b.Length)
                    {
                        if (fetch == null) continue;
                        src = fetch(at, n * size);
                        srcAt = 0;
                    }
                    Func<long, long> val = k => type == 3 ? BitConverter.ToUInt16(src, (int)(srcAt + 2 * k)) : type == 16 ? (long)BitConverter.ToUInt64(src, (int)(srcAt + 8 * k)) : type == 1 ? src[srcAt + k] : (long)BitConverter.ToUInt32(src, (int)(srcAt + 4 * k));
                    switch (tag)
                    {
                        case 256: d.Width = (int)val(0); break;
                        case 257: d.Height = (int)val(0); break;
                        case 258: d.Bits = (int)val(0); break;
                        case 259: d.Compression = (int)val(0); break;
                        case 278: d.RowsPerStrip = (int)val(0); break;
                        case 317: d.Predictor = (int)val(0); break;
                        case 322: d.TileW = (int)val(0); break;
                        case 323: d.TileH = (int)val(0); break;
                        case 339: d.Format = (int)val(0); break;
                        case 273: case 324: d.Offsets = new long[n]; for (long k = 0; k < n; k++) d.Offsets[k] = val(k); break;
                        case 279: case 325: d.Counts = new long[n]; for (long k = 0; k < n; k++) d.Counts[k] = val(k); break;
                        case 33550: d.Scale = new double[n]; for (long k = 0; k < n; k++) d.Scale[k] = BitConverter.ToDouble(src, (int)(srcAt + 8 * k)); break;
                        case 33922: d.Tie = new double[n]; for (long k = 0; k < n; k++) d.Tie[k] = BitConverter.ToDouble(src, (int)(srcAt + 8 * k)); break;
                        case 42113: d.NoData = Encoding.ASCII.GetString(src, (int)srcAt, (int)n).TrimEnd('\0'); break;
                    }
                }
                if (d.Offsets != null) list.Add(d);
                offset = big ? (long)BitConverter.ToUInt64(b, (int)p) : BitConverter.ToUInt32(b, (int)p);
            }
            return list;
        }
    }

    /// <summary>Free elevation and land cover for anywhere, from the AWS open data buckets (no account or key).</summary>
    public static class World
    {
        // (Shown under the hole's name in the game, a line each, so kept short; the full wording is in assets/CREDITS.md.)
        public const string DemCredit = "Copernicus DEM © DLR e.V. 2010-2014, © Airbus 2014-2018, provided under COPERNICUS by the EU and ESA";
        public const string CoverCredit = "© ESA WorldCover project 2021, modified Copernicus Sentinel data (CC BY 4.0)";

        /// <summary>
        /// Which surveys cover a place: "hawaii", "alaska" or "conus" (USGS 3DEP and a national land cover), or "world"
        /// (only the models here). Boxes drawn round them, so a little of Canada and Mexico counts as "conus".
        /// </summary>
        public static string SourceAt(double lat, double lon)
        {
            if (lat >= 18.5 && lat <= 22.6 && lon >= -160.8 && lon <= -154.5) return "hawaii";
            if (lat >= 51 && (lon <= -129.9 || lon >= 172)) return "alaska";
            if (lat >= 24.3 && lat <= 49.5 && lon >= -125 && lon <= -66.8) return "conus";
            return "world";
        }

        /// <summary>
        /// Heights from the Copernicus 30 m model (GLO-30), sampled onto a grid of the given size over the box. Its files
        /// are a degree square each, and there is none for a square that is all sea: there the height is 0. Throws if a
        /// file that exists can't be read.
        /// </summary>
        public static Grid Heights(double west, double south, double east, double north, int width, int height)
        {
            var g = new Grid { Width = width, Height = height, West = west, North = north, DX = (east - west) / width, DY = (north - south) / height, F = new float[width * height] };
            var tiles = new List<Grid>();
            for (int lat = (int)Math.Floor(south); lat <= (int)Math.Floor(north - 1e-9); lat++)
                for (int lon = (int)Math.Floor(west); lon <= (int)Math.Floor(east - 1e-9); lon++)
                {
                    string name = string.Format("Copernicus_DSM_COG_10_{0}{1:00}_00_{2}{3:000}_00_DEM", lat < 0 ? "S" : "N", Math.Abs(lat), lon < 0 ? "W" : "E", Math.Abs(lon));
                    var tile = Tiff.ReadWindow("https://copernicus-dem-30m.s3.amazonaws.com/" + name + "/" + name + ".tif",
                        Math.Max(west, lon) - 0.002, Math.Max(south, lat) - 0.002, Math.Min(east, lon + 1) + 0.002, Math.Min(north, lat + 1) + 0.002, 1.0 / 3600, "Copernicus DEM " + name.Substring(22, 14));
                    if (tile != null) tiles.Add(tile);
                }
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    double la = g.Lat(y), lo = g.Lon(x);
                    float z = 0;
                    foreach (var t in tiles) if (t.Holds(la, lo)) { z = t.HeightAt(la, lo); break; }
                    g.F[y * width + x] = z > -1000 && z < 9000 ? z : 0;
                }
            return g;
        }

        /// <summary>
        /// ESA WorldCover classes (10 m, read from its 20 m overview) for each cell center of a grid, mapped onto NLCD codes
        /// (<see cref="Cover.FromWorldCover"/>). Its files are 3 degrees square, with none for open sea: water there.
        /// </summary>
        public static byte[] Classes(Grid onto)
        {
            var tiles = new List<Grid>();
            for (int lat = Floor3(onto.South); lat <= Floor3(onto.North - 1e-9); lat += 3)
                for (int lon = Floor3(onto.West); lon <= Floor3(onto.East - 1e-9); lon += 3)
                {
                    string name = string.Format("{0}{1:00}{2}{3:000}", lat < 0 ? "S" : "N", Math.Abs(lat), lon < 0 ? "W" : "E", Math.Abs(lon));
                    var tile = Tiff.ReadWindow("https://esa-worldcover.s3.eu-central-1.amazonaws.com/v200/2021/map/ESA_WorldCover_10m_2021_v200_" + name + "_Map.tif",
                        Math.Max(onto.West, lon) - 0.002, Math.Max(onto.South, lat) - 0.002, Math.Min(onto.East, lon + 3) + 0.002, Math.Min(onto.North, lat + 3) + 0.002,
                        Math.Min(onto.DY, 0.000185), "ESA WorldCover " + name);
                    if (tile != null) tiles.Add(tile);
                }
            var codes = new byte[onto.Width * onto.Height];
            for (int y = 0; y < onto.Height; y++)
                for (int x = 0; x < onto.Width; x++)
                {
                    double la = onto.Lat(y), lo = onto.Lon(x);
                    int c = 80;   // (no file: open sea)
                    foreach (var t in tiles) if (t.Holds(la, lo)) { c = t.Code(la, lo); break; }
                    codes[y * onto.Width + x] = Cover.FromWorldCover(c);
                }
            return codes;
        }

        /// <summary>
        /// Takes the facets out of heights sampled from a coarser model: three passes of a running mean
        /// <paramref name="cells"/> wide each way (the model's cell in the grid's own), which is close to a bell curve.
        /// </summary>
        public static void Smooth(Grid g, double cells)
        {
            int reach = (int)Math.Round(cells / 2);
            if (reach < 1) return;
            for (int pass = 0; pass < 3; pass++)
            {
                for (int y = 0; y < g.Height; y++) Mean(g.F, y * g.Width, 1, g.Width, reach);
                for (int x = 0; x < g.Width; x++) Mean(g.F, x, g.Width, g.Height, reach);
            }
        }

        private static void Mean(float[] f, int start, int step, int count, int reach)
        {
            var sums = new double[count + 1];
            for (int i = 0; i < count; i++) sums[i + 1] = sums[i] + f[start + i * step];
            for (int i = 0; i < count; i++)
            {
                int a = Math.Max(0, i - reach), b = Math.Min(count - 1, i + reach);
                f[start + i * step] = (float)((sums[b + 1] - sums[a]) / (b - a + 1));
            }
        }

        private static int Floor3(double v) { return (int)Math.Floor(v / 3) * 3; }
    }

    /// <summary>
    /// The .cover format and the tables that turn other land cover products' classes into the NLCD codes it holds, so the
    /// app reads every source the same way (LandCoverGrid.FromNlcd).
    /// </summary>
    public static class Cover
    {
        // Each table: a source's class -> the NLCD code that stands for it. 0 = no data (left for another source to fill).
        // NLCD codes: 11 water, 12 ice/snow, 21-24 developed (open space to high intensity), 31 barren, 41 deciduous,
        // 42 evergreen, 43 mixed forest, 51 dwarf shrub, 52 shrub, 71 grassland, 72 sedge, 74 moss, 81 pasture, 82 crops,
        // 90 woody wetland, 95 herbaceous wetland. Snow and ice go to 12, which the app draws as ice
        // (beside the snow it draws from height); versions from before that drew it as water.
        //
        // ESA WorldCover 2021 (worldwide):
        //   10 tree cover -> 41 · 20 shrubland -> 52 · 30 grassland -> 71 · 40 cropland -> 82 · 50 built-up -> 23 ·
        //   60 bare/sparse -> 31 · 70 snow and ice -> 12 · 80 permanent water -> 11 · 90 herbaceous wetland -> 95 ·
        //   95 mangroves -> 90 · 100 moss and lichen -> 74
        // CEC North American Land Change Monitoring System 2010, 30 m (Alaska, Canada, Mexico):
        //   1 temperate/sub-polar needleleaf forest -> 42 · 2 sub-polar taiga needleleaf -> 42 · 3 tropical broadleaf
        //   evergreen -> 42 · 4 tropical broadleaf deciduous -> 41 · 5 temperate broadleaf deciduous -> 41 · 6 mixed forest
        //   -> 43 · 7 tropical shrubland -> 52 · 8 temperate shrubland -> 52 · 9 tropical grassland -> 71 · 10 temperate
        //   grassland -> 71 · 11 polar shrubland-lichen-moss -> 51 · 12 polar grassland-lichen-moss -> 72 · 13 polar
        //   barren-lichen-moss -> 74 · 14 wetland -> 95 · 15 cropland -> 82 · 16 barren -> 31 · 17 urban -> 23 · 18 water
        //   -> 11 · 19 snow and ice -> 12
        // NOAA C-CAP regional land cover, 30 m (Hawaii; the coastal lower 48):
        //   2 high intensity developed -> 24 · 3 medium -> 23 · 4 low -> 22 · 5 developed open space -> 21 · 6 cultivated
        //   -> 82 · 7 pasture/hay -> 81 · 8 grassland -> 71 · 9 deciduous forest -> 41 · 10 evergreen forest -> 42 · 11 mixed
        //   forest -> 43 · 12 scrub/shrub -> 52 · 13-14 palustrine forested and scrub/shrub wetland -> 90 · 15 palustrine
        //   emergent wetland -> 95 · 16-17 estuarine forested and scrub/shrub wetland -> 90 · 18 estuarine emergent wetland
        //   -> 95 · 19 unconsolidated shore -> 31 · 20 bare land -> 31 · 21 open water -> 11 · 22-23 aquatic beds -> 11 ·
        //   24 tundra -> 72 · 25 snow and ice -> 12
        public static byte FromWorldCover(int c)
        {
            switch (c)
            {
                case 10: return 41; case 20: return 52; case 30: return 71; case 40: return 82; case 50: return 23;
                case 60: return 31; case 70: return 12; case 80: return 11; case 90: return 95; case 95: return 90;
                case 100: return 74; default: return 0;
            }
        }

        public static byte FromCec(int c)
        {
            byte[] table = { 0, 42, 42, 42, 41, 41, 43, 52, 52, 71, 71, 51, 72, 74, 95, 82, 31, 23, 11, 12 };
            return c >= 0 && c < table.Length ? table[c] : (byte)0;
        }

        public static byte FromCcap(int c)
        {
            byte[] table = { 0, 0, 24, 23, 22, 21, 82, 81, 71, 41, 42, 43, 52, 90, 90, 95, 90, 90, 95, 31, 31, 11, 11, 11, 72, 12 };
            return c >= 0 && c < table.Length ? table[c] : (byte)0;
        }

        /// <summary>NLCD's own codes as they are (250 and anything else unknown is no data).</summary>
        public static byte FromNlcd(int c)
        {
            return (byte)(c == 11 || c == 12 || (c >= 21 && c <= 24) || c == 31 || (c >= 41 && c <= 43) || c == 51 || c == 52 || (c >= 71 && c <= 74) || c == 81 || c == 82 || c == 90 || c == 95 ? c : 0);
        }

        public static int Missing(byte[] codes)
        {
            int count = 0;
            foreach (byte c in codes) if (c == 0) count++;
            return count;
        }

        /// <summary>Puts <paramref name="from"/>'s codes into the cells of <paramref name="codes"/> that have none; how many it filled.</summary>
        public static int FillGaps(byte[] codes, byte[] from)
        {
            int used = 0;
            for (int i = 0; i < codes.Length; i++) if (codes[i] == 0 && from[i] != 0) { codes[i] = from[i]; used++; }
            return used;
        }

        public static byte[] Map(byte[] codes, string table)
        {
            Func<int, byte> f = table == "cec" ? (Func<int, byte>)FromCec : table == "ccap" ? (Func<int, byte>)FromCcap : table == "worldcover" ? (Func<int, byte>)FromWorldCover : FromNlcd;
            var lookup = new byte[256];
            for (int i = 0; i < 256; i++) lookup[i] = f(i);
            var result = new byte[codes.Length];
            for (int i = 0; i < codes.Length; i++) result[i] = lookup[codes[i]];
            return result;
        }

        /// <summary>
        /// Writes the .cover format: gzipped, "SQCOV1", width, height, west/south/east/north, a byte per cell. When
        /// <paramref name="credit"/> isn't empty it follows the cells as "CREDIT", its length and its UTF-8 text: versions
        /// of the app from before it stop reading after the cells, so they read the file as before.
        /// </summary>
        public static string Write(string outPath, Grid g, byte[] codes, string credit)
        {
            using (var file = File.Create(outPath))
            using (var gz = new GZipStream(file, CompressionLevel.Optimal))
            using (var w = new BinaryWriter(gz))
            {
                w.Write(new char[] { 'S', 'Q', 'C', 'O', 'V', '1' });
                w.Write(g.Width); w.Write(g.Height);
                w.Write(g.West); w.Write(g.South); w.Write(g.East); w.Write(g.North);
                w.Write(codes);
                if (!string.IsNullOrEmpty(credit))
                {
                    byte[] text = Encoding.UTF8.GetBytes(credit);
                    w.Write(new char[] { 'C', 'R', 'E', 'D', 'I', 'T' });
                    w.Write(text.Length);
                    w.Write(text);
                }
            }
            int forest = codes.Count(c => c >= 41 && c <= 43), farm = codes.Count(c => c == 81 || c == 82), water = codes.Count(c => c == 11);
            return string.Format("{0} x {1} cells: {2:0}% forest, {3:0}% pasture and crops, {4:0}% water",
                g.Width, g.Height, 100.0 * forest / codes.Length, 100.0 * farm / codes.Length, 100.0 * water / codes.Length);
        }
    }

    /// <summary>The .dem format (see fetch-elevation.ps1).</summary>
    public static class Dem
    {
        /// <summary>Whether <see cref="Write"/> filled any cells from the fill grid (and so the file needs its credit).</summary>
        public static bool UsedFill;

        /// <summary>
        /// Writes heights as a .dem. Cells with no data (and the service's blended spikes beside them, and lone spikes)
        /// take their height from <paramref name="fill"/> where it's given and covers them; otherwise from the cell to the
        /// left, then the one above, as before there was a fill.
        /// </summary>
        public static string Write(Grid g, string outPath, bool coarse, Grid fill)
        {
            UsedFill = false;
            int width = g.Width, height = g.Height;
            var z = g.F;
            // No-data is very large/small values. Next to it, along a coast, the service's interpolation blends heights with
            // it, leaving spikes hundreds or thousands of metres high (Newport had 174 cells over 1000 m), so the cells within
            // two of no-data count as no-data too.
            var noData = new bool[z.Length];
            for (int i = 0; i < z.Length; i++) noData[i] = !(z[i] > -500 && z[i] < 9000) || (g.NoData.HasValue && z[i] == (float)g.NoData.Value);
            var drop = (bool[])noData.Clone();
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (noData[y * width + x])
                        for (int yy = Math.Max(0, y - 2); yy <= Math.Min(height - 1, y + 2); yy++)
                            for (int xx = Math.Max(0, x - 2); xx <= Math.Min(width - 1, x + 2); xx++) drop[yy * width + xx] = true;
            // A few spikes stand on their own too (Hualalai: 4 cells over 300 m where 99.9% are under 80 m), so a cell 150 m
            // beyond nearly all the rest counts as no-data as well. Real ground is continuous, so it's never that far out.
            var sample = new List<float>();
            for (int i = 0; i < z.Length; i += 7) if (!drop[i]) sample.Add(z[i]);
            sample.Sort();
            if (sample.Count > 0)
            {
                float low = sample[sample.Count / 1000] - 150, high = sample[sample.Count - 1 - sample.Count / 1000] + 150;
                for (int i = 0; i < z.Length; i++) if (z[i] < low || z[i] > high) drop[i] = true;
            }
            // Out at sea (or over the border) the national survey has nothing: the fill, at sea level over open sea.
            int filled = 0;
            if (fill != null)
                for (int i = 0; i < z.Length; i++)
                    if (drop[i])
                    {
                        float f = fill.HeightAt(g.Lat(i / width), g.Lon(i % width));
                        if (float.IsNaN(f)) continue;
                        z[i] = f; drop[i] = false; filled++;
                    }
            UsedFill = filled > 0;
            // Fill no-data from the left neighbor, then the row above.
            float min = float.MaxValue, max = float.MinValue; int holes = 0;
            for (int i = 0; i < z.Length; i++)
            {
                if (drop[i]) { holes++; z[i] = i % width > 0 ? z[i - 1] : i >= width ? z[i - width] : float.NaN; }
                if (!float.IsNaN(z[i])) { min = Math.Min(min, z[i]); max = Math.Max(max, z[i]); }
            }
            if (min > max) throw new InvalidDataException("No heights at all in the area.");
            for (int i = 0; i < z.Length; i++) if (float.IsNaN(z[i])) z[i] = min;
            // Heights are stored as 16-bit counts above the lowest: hundredths of a unit reach 650, tenths 6500.
            bool tenths = max - min > 650;
            if (tenths && !coarse) throw new InvalidDataException("Elevation range too large for hundredth-unit storage.");
            if (max - min > 6500) throw new InvalidDataException("Elevation range too large.");
            float step = tenths ? 0.1f : 0.01f;

            using (var file = File.Create(outPath))
            using (var gz = new GZipStream(file, CompressionLevel.Optimal))
            using (var w = new BinaryWriter(gz))
            {
                w.Write(new char[] { 'S', 'Q', 'D', 'E', 'M', tenths ? '2' : '1' });
                w.Write(width); w.Write(height);
                w.Write(g.West); w.Write(g.South); w.Write(g.East); w.Write(g.North);
                w.Write(min);
                if (tenths) w.Write(step);
                for (int y = 0; y < height; y++)
                {
                    int prev = 0;
                    for (int x = 0; x < width; x++)
                    {
                        int count = (int)Math.Round((z[y * width + x] - min) / step);
                        w.Write((short)(count - prev));
                        prev = count;
                    }
                }
            }
            return string.Format("{0} x {1} cells, {2:0} to {3:0} ft, {4} no-data cells filled{5}", width, height, min * 3.28084, max * 3.28084, holes + filled,
                filled > 0 ? string.Format(" ({0} from the Copernicus model)", filled) : "");
        }
    }
}
