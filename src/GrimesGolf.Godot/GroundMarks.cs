using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The marks play leaves on the ground: a divot where an iron was struck off the turf, a pitch mark where a ball
/// came down on a green. They're drawn onto the ground (decals), stay for the hole, and change nothing about how
/// the ball rolls. Only the newest few are kept.
/// </summary>
public partial class GroundMarks : Node3D
{
    private const int Most = 24;
    private static Texture2D? _divot, _pitch;
    private readonly Queue<Decal> _marks = new();

    /// <summary>A divot at <paramref name="at"/> (on the ground), torn along <paramref name="dir"/>, if a shot of this carry from this lie takes one.</summary>
    public void Struck(Vector3 at, Lie lie, Vector3 dir, double carryYards)
    {
        // Irons and wedges off the turf take one; chips don't, nor do the long clubs that sweep the ball away.
        if (lie is not (Lie.Fairway or Lie.Rough or Lie.Fringe) || carryYards < 45 || carryYards > 205) return;
        float length = lie == Lie.Rough ? 0.2f : 0.26f;
        Add(_divot ??= Draw(divot: true), at + dir * (length * 0.6f), dir, new Vector3(0.11f, 0.4f, length));
    }

    /// <summary>A pitch mark where a ball fell on a green at <paramref name="fall"/> wu/s (none from a chip's gentle landing).</summary>
    public void Landed(Vector3 at, Lie lie, Vector3 dir, float fall)
    {
        if (lie != Lie.Green || fall < 9) return;
        float size = Mathf.Lerp(0.035f, 0.06f, Mathf.Clamp((fall - 9) / 16f, 0, 1));
        Add(_pitch ??= Draw(divot: false), at, dir, new Vector3(size, 0.3f, size * 1.2f));
    }

    public void Clear()
    {
        foreach (var m in _marks) m.QueueFree();
        _marks.Clear();
    }

    private void Add(Texture2D picture, Vector3 at, Vector3 dir, Vector3 size)
    {
#if GG_IOS
        return;
#else
        if (dir.LengthSquared() < 1e-4f) dir = Vector3.Forward;
        var mark = new Decal
        {
            TextureAlbedo = picture, Size = size, Position = at,
            Rotation = new Vector3(0, Mathf.Atan2(-dir.X, -dir.Z), 0),
            UpperFade = 0.01f, LowerFade = 0.01f, NormalFade = 0.3f,
            DistanceFadeEnabled = true, DistanceFadeBegin = 60, DistanceFadeLength = 30,
            // (Not onto the ball, the flag or the shot's trail: only what's on the first layer, the ground among it.)
            CullMask = 1,
        };
        AddChild(mark);
        _marks.Enqueue(mark);
        if (_marks.Count > Most) _marks.Dequeue().QueueFree();
#endif
    }

    /// <summary>
    /// Paints a mark: a divot is a strip of bare soil, square at the back where the club went in and ragged at the
    /// front; a pitch mark is a small dark dent with a pale bruised rim.
    /// </summary>
    private static Texture2D Draw(bool divot)
    {
        const int n = 64;
        var image = Image.CreateEmpty(n, n, true, Image.Format.Rgba8);
        var rng = new RandomNumberGenerator { Seed = divot ? 11u : 12u };
        var grain = new FastNoiseLite { Frequency = 0.11f, Seed = 3 };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;   // v: -1 at the front of the mark, 1 at the back
                float g = grain.GetNoise2D(x, y);
                Color c; float a;
                if (divot)
                {
                    // Narrower and more torn toward the front.
                    float half = Mathf.Lerp(0.5f, 0.85f, Mathf.Clamp((v + 1) / 1.4f, 0, 1)) + g * 0.12f;
                    float inside = Mathf.Min(half - Mathf.Abs(u), Mathf.Min(0.92f - v, v + 0.9f + g * 0.35f));
                    a = Mathf.SmoothStep(0, 0.12f, inside) * 0.92f;
                    // Soil, darker and damper at the deep back edge, with crumbs.
                    float deep = Mathf.SmoothStep(0.2f, 0.95f, v);
                    c = new Color(0.33f, 0.24f, 0.15f).Lerp(new Color(0.2f, 0.14f, 0.09f), deep) * (0.85f + 0.3f * rng.Randf());
                    // A frayed lip of pale grass roots around it.
                    if (inside < 0.1f) c = c.Lerp(new Color(0.55f, 0.52f, 0.3f), 0.6f);
                }
                else
                {
                    float r = Mathf.Sqrt(u * u + v * v) + g * 0.08f;
                    a = Mathf.SmoothStep(0.95f, 0.55f, r) * 0.75f;
                    c = new Color(0.16f, 0.24f, 0.1f).Lerp(new Color(0.5f, 0.56f, 0.3f), Mathf.SmoothStep(0.3f, 0.8f, r));
                }
                image.SetPixel(x, y, new Color(c.R, c.G, c.B, a));
            }
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
