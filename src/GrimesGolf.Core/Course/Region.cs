namespace GrimesGolf.Core.Course;

/// <summary>
/// The part of the world a course is in, for how it looks: its turf, the land around it, its haze and how high the sun
/// stands (docs/regional-scenery-plan.md). Chosen from where the course is (<see cref="Regions.Of"/>), or named in its
/// <c>course.json</c> (<c>"region": "lowcountry"</c>) for the course on a boundary or known for looking unlike its
/// surroundings.
/// </summary>
public enum Region
{
    /// <summary>Pine and hardwood, bermuda grass: the look the game began with (north Alabama), and the one for anywhere unknown.</summary>
    Southeast,
    /// <summary>The Atlantic and Gulf coasts from Virginia to Texas: marsh, live oak, palmetto.</summary>
    Lowcountry,
    /// <summary>Peninsular Florida, the Caribbean, southern Mexico.</summary>
    Tropical,
    /// <summary>The Northeast, the Great Lakes and the Midwest: hardwood, deep green bentgrass.</summary>
    Northeast,
    /// <summary>The Great Plains: open grassland, straw-colored out of play.</summary>
    Plains,
    /// <summary>The Rockies and the high country of the West: conifer, clear dry air.</summary>
    Mountain,
    /// <summary>The Southwest and the Great Basin: green only where it's watered.</summary>
    Desert,
    /// <summary>California's coast and valleys: golden hills, oak.</summary>
    California,
    /// <summary>West of the Cascades, Oregon to British Columbia: dark conifer, soft light.</summary>
    PacificNorthwest,
    /// <summary>Alaska, and the north woods of Minnesota, Michigan, Maine and Canada: spruce and birch, a low sun.</summary>
    Boreal,
    Hawaii,
    /// <summary>Britain and Ireland: fescue, gorse, gray-green light.</summary>
    Links,
}

/// <summary>
/// What the ground is where nobody waters or mows it. Grass almost everywhere (long, and the region's color). The
/// others are lies of their own (<see cref="Hole.LieOf"/>): the desert floor, which is all of a desert course beyond
/// its grass; pine straw, the floor of mapped woods where pines grow; and the sand and marsh a map marks out.
/// </summary>
public enum NativeGround { Grass, Desert, PineStraw, Sand, Marsh }

/// <summary>A color (linear red, green and blue, 0 to 1), for the core to hand the scenery without knowing what draws it.</summary>
public readonly record struct Rgb(float R, float G, float B)
{
    /// <summary>This color moved toward <paramref name="to"/> by <paramref name="t"/> (0 = this, 1 = that).</summary>
    public Rgb Mix(Rgb to, float t) => new(R + (to.R - R) * t, G + (to.G - G) * t, B + (to.B - B) * t);
}

/// <summary>
/// How a region looks. The turf colors come in pairs (the mower's stripes, or the mottle of rough); the land colors are
/// for the kilometers around the course, by <see cref="LandCover"/>.
/// </summary>
/// <param name="Haze">How thick the air is beside the Southeast's (1): the humid coast above, the desert and mountains well below.</param>
public sealed record RegionLook(
    string Name,
    Rgb Rough, Rgb RoughAlt, Rgb DeepRough, Rgb DeepRoughAlt, Rgb Fairway, Rgb FairwayAlt, Rgb Green, Rgb GreenAlt,
    Rgb Forest, Rgb Evergreen, Rgb Shrub, Rgb Grass, Rgb Pasture, Rgb Crops, Rgb Barren, Rgb Wetland, Rgb Developed,
    float Haze)
{
    /// <summary>What the unwatered ground is, and its two colors where that isn't grass.</summary>
    public NativeGround Native { get; init; }
    public Rgb NativeA { get; init; }
    public Rgb NativeB { get; init; }

    /// <summary>What the floor of mapped woods is: pine straw where pines are most of them, else grass like the rest.</summary>
    public NativeGround Woods { get; init; }

    /// <summary>The two colors of a kind of native ground here (the lighter and darker of its patches).</summary>
    public (Rgb A, Rgb B) Ground(NativeGround kind) => kind switch
    {
        NativeGround.Desert => (NativeA, NativeB),
        NativeGround.PineStraw => (new Rgb(0.29f, 0.20f, 0.11f), new Rgb(0.41f, 0.30f, 0.17f)),
        // (In the desert the sand of a wash is the desert's own color, a little paler.)
        NativeGround.Sand => Native == NativeGround.Desert ? (NativeB, NativeB.Mix(new Rgb(0.80f, 0.72f, 0.56f), 0.5f))
                                                           : (new Rgb(0.60f, 0.52f, 0.36f), new Rgb(0.76f, 0.68f, 0.50f)),
        NativeGround.Marsh => (Wetland.Mix(new Rgb(0.34f, 0.36f, 0.14f), 0.6f), new Rgb(0.46f, 0.43f, 0.19f)),
        _ => (DeepRough, DeepRoughAlt),
    };

    /// <summary>The color of land of a kind seen from far off.</summary>
    public Rgb Land(LandCover kind) => kind switch
    {
        LandCover.Water => new Rgb(0.05f, 0.11f, 0.13f),
        LandCover.Developed => Developed,
        LandCover.Barren => Barren,
        LandCover.Forest => Forest,
        LandCover.Evergreen => Evergreen,
        LandCover.Shrub => Shrub,
        LandCover.Grass => Grass,
        LandCover.Crops => Crops,
        LandCover.Wetland => Wetland,
        // (Snow and old ice, a little gray and blue beside fresh snow. In the desert it's a salt flat or pale rock the survey took for snow.)
        LandCover.Ice => Native == NativeGround.Desert ? Barren : new Rgb(0.70f, 0.76f, 0.82f),
        _ => Pasture,   // and anything unknown
    };
}

public static class Regions
{
    /// <summary>
    /// The region a place is in, from its latitude and longitude (degrees; west is negative) and its height above sea
    /// level (feet). Drawn with straight lines and a rough coastline, which is right for most courses and wrong for
    /// some near a boundary: those name their region in <c>course.json</c>.
    /// </summary>
    public static Region Of(double lat, double lon, double feet = 0)
    {
        if (lat is > 18 and < 23 && lon is > -161 and < -154) return Region.Hawaii;
        if (lat is > 49.5 and < 61 && lon is > -11 and < 2) return Region.Links;
        // (Elsewhere outside North America nothing is known yet: the first look.)
        if (lon is < -170 or > -50 || lat is < 7 or > 72) return Region.Southeast;
        if (lat > 54 && lon < -129) return Region.Boreal;                                   // Alaska
        if (lat < 27 && lon > -90) return Region.Tropical;                                  // the Caribbean, the Keys
        if (lat < 32.5 && lon < -97 && !(lat > 32 && lon < -116.9))                         // Mexico (and south Texas, below)
        {
            if (lat < 22) return Region.Tropical;
            if (lon < -99.5 || lat < 25.8) return Region.Desert;
        }

        if (lon < -104.3)
        {
            // West of the Cascades and the coast ranges, down to the redwoods.
            if (lat >= 40 && lon < -121.3) return Region.PacificNorthwest;
            if (lat > 50) return Region.Boreal;
            // California this side of the Sierra and the deserts: the line leans west going north.
            double sierra = lat < 34.5 ? -116.9 : -118.5 - (lat - 35) * 0.4;
            if (lat is >= 32 and < 40 && lon < sierra) return feet > 4500 ? Region.Mountain : Region.California;
            // The Southwest, and the Great Basin north of it, below the pines.
            bool southwest = lat < 37.5 && feet < 6800, basin = lat < 42 && lon < -114 && feet < 5800;
            return southwest || basin ? Region.Desert : Region.Mountain;
        }

        // The plains run to about the 96th meridian, a little further east in Texas and Oklahoma.
        if (lon < (lat < 37 ? -97 : -96)) return lat > 50 ? Region.Boreal : Region.Plains;

        if (lat < 29 && lon > -83.5) return Region.Tropical;                                 // peninsular Florida
        bool northFlorida = lat < 30.8 && lon > -87.7;
        if (lat < 37 && (northFlorida || KmToSouthernCoast(lat, lon) < 70)) return Region.Lowcountry;
        // The north woods: above Lake Superior's south shore, and northern New England.
        if (lat > 46.3 || (lat > 44.8 && lon > -71.5)) return Region.Boreal;
        // The hardwood north begins about the Ohio River and the Potomac; the high Appalachians look like it further south.
        if (lat >= 38.5 || (feet > 3000 && lat > 35)) return Region.Northeast;
        return Region.Southeast;
    }

    /// <summary>The Gulf and Atlantic shore from Brownsville round to Virginia Beach, as a few straight runs (latitude, longitude).</summary>
    private static readonly (double Lat, double Lon)[] SouthernCoast =
    [
        (26.0, -97.2), (27.8, -97.2), (29.3, -94.8), (29.8, -93.3), (29.3, -90.5), (30.3, -88.0), (30.4, -87.2), (29.7, -85.0),
        (30.0, -84.0), (29.0, -82.8), (30.3, -81.4), (32.0, -81.0), (32.8, -79.9), (33.7, -78.9), (34.2, -77.9), (34.7, -76.6),
        (35.2, -75.6), (36.8, -76.0),
    ];

    private static double KmToSouthernCoast(double lat, double lon)
    {
        // (Flat-earth distances are plenty near enough over 100 km.)
        double kx = 111.32 * Math.Cos(lat * Math.PI / 180), ky = 110.57, best = double.MaxValue;
        for (int i = 0; i + 1 < SouthernCoast.Length; i++)
        {
            var (a, b) = (SouthernCoast[i], SouthernCoast[i + 1]);
            double ax = (a.Lon - lon) * kx, ay = (a.Lat - lat) * ky, bx = (b.Lon - lon) * kx, by = (b.Lat - lat) * ky;
            double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
            double t = len2 == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / len2, 0, 1);
            best = Math.Min(best, Math.Sqrt((ax + t * dx) * (ax + t * dx) + (ay + t * dy) * (ay + t * dy)));
        }
        return best;
    }

    /// <summary>A region by the name written in a course's files: its enum name, any case, with or without hyphens and spaces. Null if it's none.</summary>
    public static Region? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string plain = new(text.Where(char.IsLetter).ToArray());
        return Enum.TryParse<Region>(plain, ignoreCase: true, out var region) && Enum.IsDefined(region) ? region : null;
    }

    /// <summary>
    /// How high the sun stands (degrees above the horizon) on a summer afternoon at a latitude: 48° in north Alabama,
    /// where the game's light was set, lower to the north and higher to the south, within what still looks like afternoon.
    /// </summary>
    public static double SunHeight(double lat) => Math.Clamp(48 - (Math.Abs(lat) - 34.5) * 0.8, 26, 60);

    /// <summary>
    /// How high trees grow (feet above sea level) at a latitude: about 11,500 ft in Colorado, 6,500 to 7,000 ft in the
    /// Washington Cascades and 2,000 to 3,000 ft behind Anchorage, down to the sea on the Arctic coast. Above it the
    /// land around a course is drawn as tundra and rock. Latitude alone is a rough guide (the line is higher deep in
    /// a continent than beside an ocean, and far lower in New England), which is as much as distant scenery needs.
    /// </summary>
    public static double TreelineFeet(double lat) => Along(Treeline, Math.Abs(lat));

    /// <summary>
    /// How high the snow that lasts the summer begins (feet above sea level) at a latitude: only the highest peaks in
    /// Colorado, the volcanoes' shoulders in the Cascades, about 5,000 ft in south-central Alaska. Always above
    /// <see cref="TreelineFeet"/>, with rock and tundra between.
    /// </summary>
    public static double SnowlineFeet(double lat) => Along(Snowline, Math.Abs(lat));

    private static readonly (double Lat, double Feet)[] Treeline = [(30, 12000), (39, 11500), (47, 6750), (61, 2500), (68, 0)];
    private static readonly (double Lat, double Feet)[] Snowline = [(30, 15500), (39, 13200), (47, 7800), (61, 5000), (72, 1500)];

    /// <summary>A height read off a table of (latitude, feet), straight between its rows and level beyond its ends.</summary>
    private static double Along((double Lat, double Feet)[] table, double lat)
    {
        if (lat <= table[0].Lat) return table[0].Feet;
        for (int i = 1; i < table.Length; i++)
            if (lat <= table[i].Lat)
                return table[i - 1].Feet + (table[i].Feet - table[i - 1].Feet) * (lat - table[i - 1].Lat) / (table[i].Lat - table[i - 1].Lat);
        return table[^1].Feet;
    }

    public static RegionLook Look(Region region) => Looks[(int)region];

    private static Rgb C(float r, float g, float b) => new(r, g, b);

    // The Southeast's numbers are the ones the game has always drawn; every other region is those, moved.
    private static readonly RegionLook Base = new("Southeast",
        Rough: C(0.22f, 0.42f, 0.17f), RoughAlt: C(0.30f, 0.50f, 0.20f), DeepRough: C(0.12f, 0.25f, 0.09f), DeepRoughAlt: C(0.17f, 0.31f, 0.11f),
        Fairway: C(0.33f, 0.58f, 0.24f), FairwayAlt: C(0.38f, 0.63f, 0.27f), Green: C(0.42f, 0.70f, 0.30f), GreenAlt: C(0.46f, 0.74f, 0.33f),
        Forest: C(0.045f, 0.105f, 0.035f), Evergreen: C(0.035f, 0.085f, 0.04f), Shrub: C(0.15f, 0.24f, 0.09f), Grass: C(0.23f, 0.33f, 0.12f),
        Pasture: C(0.24f, 0.35f, 0.12f), Crops: C(0.31f, 0.34f, 0.15f), Barren: C(0.40f, 0.36f, 0.27f), Wetland: C(0.06f, 0.12f, 0.05f),
        Developed: C(0.25f, 0.30f, 0.20f), Haze: 1);

    // Straw: grass that isn't watered (fescue gone to seed, prairie in summer). Sage: desert and dry-country scrub.
    private static readonly Rgb Straw = C(0.52f, 0.44f, 0.22f), Sage = C(0.30f, 0.31f, 0.20f), DeepGreen = C(0.10f, 0.33f, 0.12f);

    /// <summary>The mown grass pulled toward a color (the unmown rough further), over the same land colors.</summary>
    private static RegionLook Turf(RegionLook of, string name, Rgb toward, float mown, float rough) => of with
    {
        Name = name,
        Fairway = of.Fairway.Mix(toward, mown), FairwayAlt = of.FairwayAlt.Mix(toward, mown),
        Green = of.Green.Mix(toward, mown * 0.7f), GreenAlt = of.GreenAlt.Mix(toward, mown * 0.7f),
        Rough = of.Rough.Mix(toward, (mown + rough) / 2), RoughAlt = of.RoughAlt.Mix(toward, (mown + rough) / 2),
        DeepRough = of.DeepRough.Mix(toward, rough), DeepRoughAlt = of.DeepRoughAlt.Mix(toward, rough),
    };

    private static readonly RegionLook[] Looks = Build();

    private static RegionLook[] Build()
    {
        var looks = new RegionLook[Enum.GetValues<Region>().Length];
        looks[(int)Region.Southeast] = Base with { Woods = NativeGround.PineStraw };
        // Bright bermuda, marsh grass the color of straw, thick sea air.
        looks[(int)Region.Lowcountry] = Turf(Base, "Lowcountry and Gulf coast", C(0.36f, 0.62f, 0.20f), 0.35f, 0.15f) with
        {
            Wetland = C(0.24f, 0.27f, 0.10f), Grass = C(0.30f, 0.34f, 0.13f), Barren = C(0.62f, 0.57f, 0.42f), Haze = 1.35f,
            Woods = NativeGround.PineStraw,
        };
        looks[(int)Region.Tropical] = Turf(Base, "Florida and the tropics", C(0.30f, 0.66f, 0.22f), 0.45f, 0.25f) with
        {
            Forest = C(0.05f, 0.13f, 0.04f), Wetland = C(0.14f, 0.22f, 0.08f), Barren = C(0.66f, 0.62f, 0.48f), Haze = 1.25f,
        };
        // Bentgrass and bluegrass: deeper and bluer.
        looks[(int)Region.Northeast] = Turf(Base, "Northeast and Great Lakes", DeepGreen, 0.38f, 0.3f) with
        {
            Forest = C(0.04f, 0.115f, 0.04f), Pasture = C(0.20f, 0.36f, 0.12f), Crops = C(0.30f, 0.36f, 0.14f), Haze = 0.9f,
        };
        // Watered fairways through grass left to brown.
        looks[(int)Region.Plains] = Turf(Base, "Prairie and plains", DeepGreen, 0.2f, 0f) with
        {
            DeepRough = C(0.40f, 0.36f, 0.17f), DeepRoughAlt = C(0.50f, 0.43f, 0.21f),
            Rough = Base.Rough.Mix(Straw, 0.35f), RoughAlt = Base.RoughAlt.Mix(Straw, 0.35f),
            Grass = C(0.42f, 0.38f, 0.19f), Pasture = C(0.38f, 0.38f, 0.17f), Crops = C(0.44f, 0.40f, 0.17f), Shrub = C(0.30f, 0.31f, 0.15f), Haze = 0.6f,
        };
        looks[(int)Region.Mountain] = Turf(Base, "Rocky Mountain", DeepGreen, 0.4f, 0.1f) with
        {
            DeepRough = Base.DeepRough.Mix(Straw, 0.45f), DeepRoughAlt = Base.DeepRoughAlt.Mix(Straw, 0.45f),
            Forest = C(0.05f, 0.11f, 0.045f), Evergreen = C(0.03f, 0.075f, 0.045f), Shrub = Sage, Grass = C(0.38f, 0.36f, 0.19f),
            Pasture = C(0.32f, 0.37f, 0.16f), Barren = C(0.42f, 0.39f, 0.35f), Haze = 0.4f,
        };
        // Emerald on tan: the rough is watered too, and what isn't is desert floor.
        looks[(int)Region.Desert] = Turf(Base, "Desert Southwest", C(0.20f, 0.56f, 0.18f), 0.35f, 0.1f) with
        {
            Native = NativeGround.Desert, NativeA = C(0.47f, 0.37f, 0.25f), NativeB = C(0.60f, 0.49f, 0.34f),
            Forest = C(0.10f, 0.14f, 0.07f), Evergreen = C(0.07f, 0.11f, 0.06f), Shrub = C(0.40f, 0.35f, 0.24f), Grass = C(0.46f, 0.40f, 0.26f),
            Pasture = C(0.40f, 0.38f, 0.22f), Crops = C(0.34f, 0.38f, 0.17f), Barren = C(0.54f, 0.43f, 0.31f), Developed = C(0.40f, 0.36f, 0.27f), Haze = 0.3f,
        };
        looks[(int)Region.California] = Turf(Base, "California", DeepGreen, 0.25f, 0.05f) with
        {
            DeepRough = Base.DeepRough.Mix(Straw, 0.55f), DeepRoughAlt = Base.DeepRoughAlt.Mix(Straw, 0.55f),
            Forest = C(0.06f, 0.11f, 0.04f), Shrub = C(0.22f, 0.24f, 0.11f), Grass = C(0.52f, 0.44f, 0.20f), Pasture = C(0.46f, 0.41f, 0.19f),
            Barren = C(0.50f, 0.44f, 0.33f), Haze = 0.8f,
        };
        looks[(int)Region.PacificNorthwest] = Turf(Base, "Pacific Northwest", C(0.08f, 0.34f, 0.11f), 0.45f, 0.4f) with
        {
            Forest = C(0.035f, 0.095f, 0.04f), Evergreen = C(0.02f, 0.065f, 0.035f), Pasture = C(0.18f, 0.35f, 0.11f), Grass = C(0.24f, 0.33f, 0.13f), Haze = 1.1f,
        };
        looks[(int)Region.Boreal] = Turf(Base, "Boreal north", C(0.12f, 0.36f, 0.16f), 0.45f, 0.35f) with
        {
            Forest = C(0.045f, 0.10f, 0.04f), Evergreen = C(0.022f, 0.06f, 0.04f), Shrub = C(0.17f, 0.21f, 0.10f), Grass = C(0.25f, 0.30f, 0.13f),
            Wetland = C(0.13f, 0.16f, 0.07f), Barren = C(0.38f, 0.37f, 0.35f), Haze = 0.55f,
        };
        looks[(int)Region.Hawaii] = Turf(Base, "Hawaii", C(0.24f, 0.68f, 0.24f), 0.5f, 0.3f) with
        {
            Forest = C(0.04f, 0.14f, 0.045f), Shrub = C(0.16f, 0.27f, 0.09f), Barren = C(0.16f, 0.13f, 0.12f), Haze = 0.9f,   // (lava)
        };
        // Fescue: pale fairways that run into wispy, straw-colored rough.
        looks[(int)Region.Links] = Turf(Base, "Links", C(0.40f, 0.52f, 0.24f), 0.5f, 0f) with
        {
            DeepRough = C(0.38f, 0.38f, 0.18f), DeepRoughAlt = C(0.47f, 0.44f, 0.21f),
            Rough = Base.Rough.Mix(Straw, 0.3f), RoughAlt = Base.RoughAlt.Mix(Straw, 0.3f),
            Shrub = C(0.14f, 0.20f, 0.08f), Grass = C(0.27f, 0.36f, 0.14f), Pasture = C(0.22f, 0.40f, 0.13f), Haze = 1.2f,
        };
        return looks;
    }
}
