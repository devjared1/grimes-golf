namespace GrimesGolf.Core.Course;

/// <summary>
/// Soft shade baked into the ground when a course loads, for the scenery only: hollows, bunker faces and the feet of
/// banks are a little darker than open ground (less of the sky reaches them), and so is the ground under each tree's
/// crown. It grounds trees and gives the land shape at any distance, where the sun's own shadows have run out.
/// <para>
/// A grid over the course's area: <see cref="Width"/> cells along Z (east) by <see cref="Height"/> along X (north),
/// rows running north, one byte a cell (255 = open ground in full light).
/// </para>
/// </summary>
public sealed class GroundShade
{
    /// <summary>The darkest the ground gets from the lie of the land, and from standing under trees (shares of full light).</summary>
    public const double DeepestHollow = 0.62, DeepestCanopy = 0.6;

    /// <summary>How far (wu) the land around a spot is looked at for what it hides of the sky.</summary>
    private static readonly double[] Reaches = [3, 8, 20];

    public int Width { get; }
    public int Height { get; }
    public P2 Min { get; }
    public double Cell { get; }
    public byte[] Values { get; }

    private GroundShade(int width, int height, P2 min, double cell, byte[] values) =>
        (Width, Height, Min, Cell, Values) = (width, height, min, cell, values);

    /// <summary>The shade at a point (1 = full light); full light outside the grid.</summary>
    public double At(P2 p)
    {
        int ix = (int)Math.Floor((p.X - Min.X) / Cell), iz = (int)Math.Floor((p.Z - Min.Z) / Cell);
        return ix < 0 || iz < 0 || ix >= Height || iz >= Width ? 1 : Values[ix * Width + iz] / 255.0;
    }

    /// <summary>
    /// Bakes the shade for the box from <paramref name="min"/> to <paramref name="max"/> at <paramref name="cell"/>
    /// world units a cell. <paramref name="heightAt"/> is the ground's height (null = flat: only trees shade it);
    /// <paramref name="crowns"/> are the trees' trunks and how far each crown reaches.
    /// </summary>
    public static GroundShade Bake(Func<P2, double>? heightAt, IEnumerable<(P2 At, double Reach)> crowns, P2 min, P2 max, double cell = 2)
    {
        int width = Math.Max(1, (int)Math.Ceiling((max.Z - min.Z) / cell)), height = Math.Max(1, (int)Math.Ceiling((max.X - min.X) / cell));
        var light = new float[width * height];
        Array.Fill(light, 1f);

        if (heightAt != null)
        {
            // Heights once, at cell centers; then, for each cell, how high the land stands above it in eight
            // directions at a few distances: the more of the horizon is raised, the less sky lights the spot.
            var h = new float[width * height];
            Parallel.For(0, height, ix =>
            {
                for (int iz = 0; iz < width; iz++)
                    h[ix * width + iz] = (float)heightAt(new P2(min.X + (ix + 0.5) * cell, min.Z + (iz + 0.5) * cell));
            });
            Parallel.For(0, height, ix =>
            {
                for (int iz = 0; iz < width; iz++)
                {
                    float here = h[ix * width + iz];
                    double hidden = 0;
                    for (int d = 0; d < 8; d++)
                    {
                        double dx = Math.Cos(d * Math.PI / 4), dz = Math.Sin(d * Math.PI / 4), steepest = 0;
                        foreach (double reach in Reaches)
                        {
                            int jx = Math.Clamp(ix + (int)Math.Round(dx * reach / cell), 0, height - 1);
                            int jz = Math.Clamp(iz + (int)Math.Round(dz * reach / cell), 0, width - 1);
                            steepest = Math.Max(steepest, (h[jx * width + jz] - here) / reach);
                        }
                        // The share of the sky that way lost behind a rise at this angle.
                        hidden += Math.Sin(Math.Atan(steepest));
                    }
                    light[ix * width + iz] = (float)Math.Max(DeepestHollow, 1 - 1.5 * hidden / 8);
                }
            });
        }

        // Under each crown: darkest by the trunk, fading to nothing a little past the crown's edge. Crowns that
        // overlap deepen each other, down to the floor.
        var canopy = new float[width * height];
        Array.Fill(canopy, 1f);
        foreach (var (at, reach) in crowns)
        {
            double r = reach * 1.25;
            if (r <= 0) continue;
            int x0 = (int)Math.Floor((at.X - r - min.X) / cell), x1 = (int)Math.Ceiling((at.X + r - min.X) / cell);
            int z0 = (int)Math.Floor((at.Z - r - min.Z) / cell), z1 = (int)Math.Ceiling((at.Z + r - min.Z) / cell);
            for (int ix = Math.Max(x0, 0); ix <= Math.Min(x1, height - 1); ix++)
                for (int iz = Math.Max(z0, 0); iz <= Math.Min(z1, width - 1); iz++)
                {
                    double dx = min.X + (ix + 0.5) * cell - at.X, dz = min.Z + (iz + 0.5) * cell - at.Z;
                    double t = Math.Sqrt(dx * dx + dz * dz) / r;
                    if (t >= 1) continue;
                    double under = 1 - t * t;
                    canopy[ix * width + iz] *= (float)(1 - 0.3 * under * under);
                }
        }

        var values = new byte[width * height];
        for (int i = 0; i < values.Length; i++)
            values[i] = (byte)Math.Round(255 * light[i] * Math.Max(DeepestCanopy, canopy[i]));
        return new GroundShade(width, height, min, cell, values);
    }
}
