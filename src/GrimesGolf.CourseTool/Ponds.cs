using System.Collections.Concurrent;
using System.Globalization;
using GrimesGolf.Core.Course;

/// <summary>
/// <c>ponds &lt;folder of courses&gt; [course id]... [--tsv &lt;file&gt;] [--fingerprints &lt;file&gt;]</c>: for every pond
/// of every course (or those named), what its level was worked out from (<see cref="PondSurvey"/>): the level its lowest
/// bank gives, the flat the elevation data has inside it and how much of the inside that covers, and the level it was
/// given. Changes nothing. Prints a summary and the ponds whose level isn't the lowest bank's; <c>--tsv</c> writes a row
/// per pond; <c>--fingerprints</c> a line per course with its fingerprint, to compare before and after a change to the
/// ground. Also lists the tee pads leveled below the water of a pond beside them (<see cref="Terrain.PadsBelowWater"/>).
/// </summary>
internal static class Ponds
{
    public static int Run(string root, string[] rest)
    {
        string? tsv = null, prints = null;
        var ids = new List<string>();
        for (int i = 0; i < rest.Length; i++)
        {
            if (rest[i] == "--tsv" && i + 1 < rest.Length) tsv = rest[++i];
            else if (rest[i] == "--fingerprints" && i + 1 < rest.Length) prints = rest[++i];
            else ids.Add(rest[i]);
        }
        var (packs, problems) = CourseLibrary.Find(root);
        foreach (var problem in problems) Console.Error.WriteLine(problem);
        var chosen = packs.Where(p => ids.Count == 0 || ids.Contains(p.Id)).ToList();
        var found = new ConcurrentDictionary<string, List<(int N, PondSurvey Pond, double Area, int Hole)>>();
        var fingerprints = new ConcurrentDictionary<string, string>();
        var lowTees = new ConcurrentDictionary<string, List<(Shape Pad, double Level, double Floor, int Hole)>>();
        Parallel.ForEach(chosen, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, pack =>
        {
            try
            {
                // (Without the trees unless the fingerprint is wanted: they don't touch the ponds.)
                var course = prints != null ? pack.Load() : pack.Load(ground: true, trees: false, shapeWater: true);
                if (prints != null) fingerprints[pack.Id] = CourseFingerprint.Of(course);
                if (course.Terrain is { } terrain)
                    found[pack.Id] = terrain.Ponds.Select((p, n) => (n, p, p.Cells * terrain.Cell * terrain.Cell,
                        course.Holes.Count == 0 ? 0 : course.Holes.MinBy(h => (h.Route ?? [h.Tee, h.Pin]).Min(r => p.Water.DistanceTo(r)))!.Number)).ToList();
                if (course.Terrain is { } t && course.TeePads is { Count: > 0 } pads && t.PadsBelowWater(pads) is { Count: > 0 } low)
                    lowTees[pack.Id] = low.Select(x => (x.Pad, x.Level, x.Floor, course.Holes.Count == 0 ? 0 : course.Holes.MinBy(h => x.Pad.DistanceTo(h.Tee))!.Number)).ToList();
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or System.Xml.XmlException)
            {
                Console.Error.WriteLine($"{pack.Id}: {ex.Message}");
            }
        });

        string F(double v) => double.IsNaN(v) ? "" : v.ToString("0.00", CultureInfo.InvariantCulture);
        var all = found.Keys.Order().SelectMany(id => found[id].Select(x => (Id: id, x.N, x.Pond, x.Area, x.Hole))).ToList();
        if (tsv != null)
            File.WriteAllLines(tsv, all.Select(x => string.Join('\t', x.Id, x.N, F(x.Pond.Water.Box.Center.X), F(x.Pond.Water.Box.Center.Z), x.Pond.Cells, F(x.Area),
                    F(x.Pond.BankLevel), x.Pond.CoreCells, F(x.Pond.Flat), F(x.Pond.FlatShare), F(x.Pond.BankBelowFlat), F(x.Pond.Highest),
                    x.Pond.Level is { } l ? F(l) : "", x.Hole, F(x.Pond.LowestAt.X), F(x.Pond.LowestAt.Z)))
                .Prepend("course\tpond\tx\tz\tcells\tarea\tbank_level\tcore_cells\tflat\tflat_share\tbank_below_flat\thighest\tlevel\thole\tlow_x\tlow_z"));
        if (prints != null) File.WriteAllLines(prints, fingerprints.Keys.Order().Select(id => $"{id}\t{fingerprints[id]}"));

        bool Clear(PondSurvey p) => p.FlatShare >= Terrain.FlatShare && p.BankBelowFlat <= Terrain.FlatMaxBankBelow;
        var flats = all.Where(x => Clear(x.Pond)).ToList();
        var moved = all.Where(x => x.Pond.Level is { } l && Math.Abs(l - x.Pond.BankLevel) > 1e-9).ToList();
        Console.WriteLine($"{found.Count} courses with ground, {all.Count} ponds; {all.Count(x => x.Pond.Level != null)} lie level.");
        Console.WriteLine($"  Too small to look for a flat (under {Terrain.FlatMinCore} points {Terrain.FlatCore:0} wu inside): {all.Count(x => x.Pond.CoreCells < Terrain.FlatMinCore)}.");
        Console.WriteLine($"  A clear flat ({Terrain.FlatShare:P0} of the inside within {Terrain.FlatTolerance} wu): {flats.Count}; agreeing with the lowest bank (within {Terrain.FlatAgrees} wu): {flats.Count(x => Math.Abs(x.Pond.Flat - x.Pond.BankLevel) <= Terrain.FlatAgrees)}.");
        Console.WriteLine($"  Set by the flat: {moved.Count} ({moved.Count(x => x.Pond.Level > x.Pond.BankLevel)} up, {moved.Count(x => x.Pond.Level < x.Pond.BankLevel)} down); level only because of a flat: {all.Count(x => x.Pond.Level != null && Clear(x.Pond) && x.Pond.Highest - x.Pond.BankLevel > 3)}.");
        foreach (var x in moved.OrderByDescending(x => Math.Abs(x.Pond.Level!.Value - x.Pond.BankLevel)))
            Console.WriteLine($"    {x.Id,-44} pond {x.N,3} at {x.Pond.Water.Box.Center.X,7:0},{x.Pond.Water.Box.Center.Z,7:0}  {x.Area,9:#,0} sq wu  bank {x.Pond.BankLevel,7:0.00}  flat {x.Pond.Flat,7:0.00} ({x.Pond.FlatShare:P0})  level {x.Pond.Level,7:0.00}  ({x.Pond.Level - x.Pond.BankLevel:+0.00;-0.00})  by hole {x.Hole}");
        Console.WriteLine($"Tee pads below the water of a pond beside them (less than {TeeGround.PondFreeboard} wu above it): {lowTees.Values.Sum(l => l.Count)}, on {lowTees.Count} courses; " +
                          $"{lowTees.Values.Sum(l => l.Count(x => x.Level < x.Floor - TeeGround.PondFreeboard))} under the water itself.");
        foreach (var id in lowTees.Keys.Order())
            foreach (var x in lowTees[id].OrderBy(x => x.Hole))
                Console.WriteLine($"    {id,-44} tee at {x.Pad.Box.Center.X,7:0},{x.Pad.Box.Center.Z,7:0}  by hole {x.Hole,2}  level {x.Level,7:0.00}  water {x.Floor - TeeGround.PondFreeboard,7:0.00}  ({x.Level - x.Floor + TeeGround.PondFreeboard:+0.00;-0.00})");
        return 0;
    }
}
