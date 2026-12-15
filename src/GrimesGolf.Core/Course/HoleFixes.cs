using System.Text.Json;

namespace GrimesGolf.Core.Course;

/// <summary>
/// Hand-made corrections to a course's holes where the map is wrong and can't be fixed on OpenStreetMap from here: the
/// order the holes are played in, and the par of a hole. Kept in <c>course.json</c> under <see cref="Key"/> (from
/// <c>tools/hole-fixes/&lt;id&gt;.json</c>, which <c>tools/make-course.ps1</c> puts there each time it makes the course):
/// <code>"holeFixes": { "order": [10, 11, 12, 13, 14, 15, 16, 17, 18, 1, 2, 3, 4, 5, 6, 7, 8, 9], "par": { "11": 5 }, "why": "..." }</code>
/// <c>order</c> lists, for each hole as played from 1, the number the map gives it (as the map's holes are numbered once
/// read: <see cref="OsmCourse"/> settles duplicate and missing numbers first); it must name each of the course's holes
/// once, or it's passed over. <c>par</c> sets a hole's par by its number as played (3 to 6). <c>why</c> is for people.
/// Both change play, so they're in the course's fingerprint. Every version of the app from before this one passes over
/// the key (as it does any it doesn't know) and plays the holes as mapped, so a course that gets fixes needs its
/// version raised: a player with an older app then plays it as before, and online play between the two finds the
/// courses' fingerprints differ, as it would for any change to a course.
/// </summary>
public sealed record HoleFixes(IReadOnlyList<int> Order, IReadOnlyDictionary<int, int> Pars, string Why)
{
    /// <summary>The key in <c>course.json</c>.</summary>
    public const string Key = "holeFixes";

    /// <summary>
    /// Reads the manifest's <see cref="Key"/> (its raw JSON; "" for none). Entries that can't be read are left out, and
    /// null comes back if nothing is left: a course never fails to load over its fixes.
    /// </summary>
    public static HoleFixes? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var order = new List<int>();
            if (root.TryGetProperty("order", out var o) && o.ValueKind == JsonValueKind.Array)
                foreach (var e in o.EnumerateArray())
                {
                    if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out int n)) { order.Clear(); break; }
                    order.Add(n);
                }
            var pars = new SortedDictionary<int, int>();
            if (root.TryGetProperty("par", out var p) && p.ValueKind == JsonValueKind.Object)
                foreach (var e in p.EnumerateObject())
                    if (int.TryParse(e.Name, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int hole)
                        && e.Value.ValueKind == JsonValueKind.Number && e.Value.TryGetInt32(out int par) && par is >= 3 and <= 6)
                        pars[hole] = par;
            string why = root.TryGetProperty("why", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() ?? "" : "";
            return order.Count == 0 && pars.Count == 0 ? null : new HoleFixes(order, pars, why);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The holes renumbered by <see cref="Order"/> (where it names each of them once) and with <see cref="Pars"/> set,
    /// in order of their numbers as played; what changed is added to <paramref name="notes"/>.
    /// </summary>
    /// <param name="holes">The map's holes by number, 1 to n.</param>
    /// <param name="parOf">A hole's par as mapped (null: none tagged).</param>
    /// <param name="withPar">The hole with its par set.</param>
    public List<(int Number, T Hole)> Apply<T>(IReadOnlyList<(int Number, T Hole)> holes, Func<T, int?> parOf, Func<T, int, T> withPar, List<string> notes)
    {
        var result = holes.ToList();
        if (Order.Count > 0)
        {
            var byNumber = holes.ToDictionary(h => h.Number, h => h.Hole);
            bool fits = Order.Count == holes.Count && Order.Distinct().Count() == Order.Count && Order.All(byNumber.ContainsKey);
            if (!fits) notes.Add($"The course's hole order fix ({Order.Count} holes) doesn't fit its {holes.Count} holes; playing them as mapped.");
            else if (Order.Select((n, i) => n != i + 1).Any(x => x))
            {
                result = Order.Select((n, i) => (i + 1, byNumber[n])).ToList();
                notes.Add("Holes played in the course's fixed order (as played: the map's number): " +
                          string.Join(", ", Order.Select((n, i) => (Played: i + 1, Mapped: n)).Where(x => x.Played != x.Mapped).Select(x => $"{x.Played}: {x.Mapped}")) +
                          (Why.Length > 0 ? $". {Why}" : "."));
            }
        }
        foreach (var (hole, par) in Pars)
        {
            int i = result.FindIndex(h => h.Number == hole);
            if (i < 0) { notes.Add($"The course's fixes set a par for hole {hole}, which it doesn't have."); continue; }
            var mapped = parOf(result[i].Hole);
            if (mapped == par) continue;
            result[i] = (hole, withPar(result[i].Hole, par));
            notes.Add($"Hole {hole}'s par is {par} by the course's fixes ({(mapped is { } m ? $"mapped as {m}" : "no par mapped")}).");
        }
        return result;
    }
}
