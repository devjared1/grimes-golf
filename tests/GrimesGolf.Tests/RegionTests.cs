using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>A course looks like where it is: its region comes from its place, or is named in its course.json (<see cref="Regions"/>).</summary>
public class RegionTests
{
    [Theory]
    [InlineData(34.48, -87.29, 650, Region.Southeast)]           // Moulton, Alabama
    [InlineData(35.19, -79.47, 500, Region.Southeast)]           // the Carolina sandhills, well inland
    [InlineData(32.61, -80.08, 10, Region.Lowcountry)]           // Kiawah Island
    [InlineData(30.20, -81.39, 10, Region.Lowcountry)]           // Ponte Vedra Beach
    [InlineData(29.95, -90.07, 0, Region.Lowcountry)]            // New Orleans
    [InlineData(28.50, -81.40, 100, Region.Tropical)]            // Orlando
    [InlineData(18.45, -66.10, 30, Region.Tropical)]             // Puerto Rico
    [InlineData(43.85, -87.73, 600, Region.Northeast)]           // the Wisconsin shore of Lake Michigan
    [InlineData(40.99, -74.00, 100, Region.Northeast)]           // New Jersey
    [InlineData(36.10, -81.80, 3600, Region.Northeast)]          // the high country of North Carolina
    [InlineData(41.90, -101.10, 3300, Region.Plains)]            // the Nebraska sandhills
    [InlineData(29.42, -98.49, 650, Region.Plains)]              // San Antonio
    [InlineData(39.44, -104.90, 6300, Region.Mountain)]          // south of Denver
    [InlineData(39.20, -120.10, 6300, Region.Mountain)]          // Lake Tahoe
    [InlineData(35.20, -111.65, 6900, Region.Mountain)]          // Flagstaff
    [InlineData(33.50, -111.90, 1500, Region.Desert)]            // Scottsdale
    [InlineData(33.80, -116.50, 450, Region.Desert)]             // Palm Springs
    [InlineData(36.10, -115.20, 2100, Region.Desert)]            // Las Vegas
    [InlineData(22.90, -109.90, 100, Region.Desert)]             // Los Cabos
    [InlineData(36.57, -121.95, 50, Region.California)]          // the Monterey peninsula
    [InlineData(32.90, -117.25, 300, Region.California)]         // La Jolla
    [InlineData(43.19, -124.39, 80, Region.PacificNorthwest)]    // Bandon, Oregon
    [InlineData(47.20, -122.57, 300, Region.PacificNorthwest)]   // Puget Sound
    [InlineData(61.20, -149.90, 100, Region.Boreal)]             // Anchorage
    [InlineData(47.50, -92.50, 1400, Region.Boreal)]             // the Minnesota iron range
    [InlineData(21.00, -156.64, 200, Region.Hawaii)]             // Maui
    [InlineData(56.34, -2.80, 20, Region.Links)]                 // St Andrews
    [InlineData(-33.90, 151.20, 50, Region.Southeast)]           // somewhere nothing is known of: the first look
    public void ACourseIsInTheRegionOfItsPlace(double lat, double lon, double feet, Region region) =>
        Assert.Equal(region, Regions.Of(lat, lon, feet));

    [Fact]
    public void ARegionIsNamedInAnyCase()
    {
        Assert.Equal(Region.Lowcountry, Regions.Parse("lowcountry"));
        Assert.Equal(Region.PacificNorthwest, Regions.Parse("pacific-northwest"));
        Assert.Equal(Region.Hawaii, Regions.Parse(" Hawaii "));
        Assert.Null(Regions.Parse("atlantis"));
        Assert.Null(Regions.Parse("3"));
        Assert.Null(Regions.Parse(null));
    }

    [Fact]
    public void TheFirstLookIsTheOneTheGameHasAlwaysDrawn()
    {
        var look = Regions.Look(Region.Southeast);
        Assert.Equal(new Rgb(0.33f, 0.58f, 0.24f), look.Fairway);
        Assert.Equal(new Rgb(0.12f, 0.25f, 0.09f), look.DeepRough);
        Assert.Equal(new Rgb(0.045f, 0.105f, 0.035f), look.Land(LandCover.Forest));
        Assert.Equal(1, look.Haze);
        Assert.Equal(48, Regions.SunHeight(34.5), 3);
    }

    [Fact]
    public void EveryRegionHasALookOfItsOwn()
    {
        var looks = Enum.GetValues<Region>().Select(Regions.Look).ToList();
        Assert.All(looks, Assert.NotNull);
        Assert.Equal(looks.Count, looks.Select(l => l.Name).Distinct().Count());
        Assert.Equal(looks.Count, looks.Select(l => (l.Fairway, l.DeepRough, l.Haze)).Distinct().Count());
        // The sun is lower in Alaska than in Hawaii, and never so low or high that it stops looking like afternoon.
        Assert.True(Regions.SunHeight(61) < Regions.SunHeight(34.5) && Regions.SunHeight(34.5) < Regions.SunHeight(21));
        Assert.InRange(Regions.SunHeight(89), 20, 65);
    }

    [Fact]
    public void TreesStopAndSnowStartsLowerTheFurtherNorth()
    {
        // Colorado, the Washington Cascades, the mountains behind Anchorage.
        Assert.Equal(11500, Regions.TreelineFeet(39), 0);
        Assert.InRange(Regions.TreelineFeet(47), 6500, 7000);
        Assert.InRange(Regions.TreelineFeet(61.2), 2000, 3000);
        // Summer snow: only Colorado's highest peaks (the highest is 14,440 ft), but down to about 5,000 ft in Alaska.
        Assert.InRange(Regions.SnowlineFeet(39), 12800, 14000);
        Assert.InRange(Regions.SnowlineFeet(61.2), 4500, 5500);
        for (double lat = 0; lat <= 90; lat += 0.5)
        {
            // Never rising toward the pole, rock and tundra always between the trees and the snow, and the same either side of the equator.
            Assert.True(Regions.TreelineFeet(lat + 0.5) <= Regions.TreelineFeet(lat));
            Assert.True(Regions.SnowlineFeet(lat + 0.5) <= Regions.SnowlineFeet(lat));
            Assert.True(Regions.SnowlineFeet(lat) >= Regions.TreelineFeet(lat) + 1000);
            Assert.Equal(Regions.TreelineFeet(lat), Regions.TreelineFeet(-lat));
            Assert.Equal(Regions.SnowlineFeet(lat), Regions.SnowlineFeet(-lat));
        }
        // Nothing in the Appalachians (6,684 ft at most) reaches either.
        Assert.True(Regions.TreelineFeet(35.8) > 6700);
    }

    [Fact]
    public void ACourseFolderCanNameItsRegion()
    {
        string folder = Path.Combine(Path.GetTempPath(), "grimes-region-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // Two nodes in South Carolina's Lowcountry.
            File.WriteAllText(Path.Combine(folder, CoursePack.MapFile),
                """<osm><node id="1" lat="32.6100" lon="-80.0800"/><node id="2" lat="32.6130" lon="-80.0800"/><way id="9"><nd ref="1"/><nd ref="2"/><tag k="golf" v="hole"/><tag k="ref" v="1"/><tag k="par" v="4"/></way></osm>""");
            void Manifest(string more) => File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), $$"""{ "id": "ocean", "name": "Ocean", "version": 1{{more}} }""");
            Manifest("");
            Assert.Equal(Region.Lowcountry, CoursePack.Read(folder).Load().Region);
            Manifest(""", "region": "hawaii" """);
            Assert.Equal(Region.Hawaii, CoursePack.Read(folder).Load().Region);
            Manifest(""", "region": "nowhere" """);
            Assert.Equal(Region.Lowcountry, CoursePack.Read(folder).Load().Region);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>A hole running 300 m north from its tee, with a fairway 30 m wide from 40 m out to the green.</summary>
    private static Hole DesertHole(NativeGround native, params Shape[] turf) =>
        new(1, "", 4, new P2(0, 0), new P2(300, 0), new P2(200, 0),
            [new Polygon([new P2(40, -15), new P2(280, -15), new P2(280, 15), new P2(40, 15)])],
            [new Ellipse(new P2(300, 0), 10, 10)], [], [], new Bounds(new P2(-200, -400), new P2(500, 400)))
        { Native = native, Turf = turf };

    [Fact]
    public void BeyondTheGrassOfADesertCourseIsDesert()
    {
        var hole = DesertHole(NativeGround.Desert);
        Assert.Equal(Lie.Fairway, hole.LieAt(new P2(150, 0)));
        Assert.Equal(Lie.Rough, hole.LieAt(new P2(150, 20)));          // the first cut
        Assert.Equal(Lie.DeepRough, hole.LieAt(new P2(150, 35)));      // watered rough, near the fairway
        Assert.Equal(Lie.Desert, hole.LieAt(new P2(150, 80)));
        Assert.Equal(Lie.OutOfBounds, hole.LieAt(new P2(150, 450)));
        // The same hole anywhere else is grass all the way out.
        Assert.Equal(Lie.DeepRough, DesertHole(NativeGround.Grass).LieAt(new P2(150, 80)));
    }

    [Fact]
    public void WhereTheMapMarksTheGrassTheDesertBeginsAtItsEdge()
    {
        var grass = new Polygon([new P2(0, 15), new P2(300, 15), new P2(300, 100), new P2(0, 100)]);
        var hole = DesertHole(NativeGround.Desert, grass);
        Assert.Equal(Lie.DeepRough, hole.LieAt(new P2(150, 80)));      // on the mapped grass, far from the fairway
        Assert.Equal(Lie.Desert, hole.LieAt(new P2(150, 120)));
        Assert.Equal(Lie.Desert, hole.LieAt(new P2(150, -35)));        // not mapped as grass on this side
        Assert.Equal(Lie.Rough, hole.LieAt(new P2(150, -20)));         // (the first cut is always grass)
    }

    [Fact]
    public void TheDesertFloorRunsFasterThanRoughAndCanBeTuned()
    {
        var floor = CourseGround.DefaultSurfaceFor(Lie.Desert);
        Assert.True(floor.RollingResistance < CourseGround.DefaultSurfaceFor(Lie.Rough).RollingResistance);
        Assert.True(floor.Firmness > CourseGround.DefaultSurfaceFor(Lie.Fairway).Firmness);
        Assert.Contains(PhysicsTuning.SurfaceKinds, k => k.Lie == Lie.Desert);
        Assert.Equal(floor.RollingResistance, CourseGround.SurfaceFor(Lie.Desert).RollingResistance, 6);
    }

    [Fact]
    public void ACourseInTheDesertHasDesertBeyondItsGrassAndOneElsewhereDoesNot()
    {
        string folder = Path.Combine(Path.GetTempPath(), "grimes-desert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            void Map(string lat, string lon) => File.WriteAllText(Path.Combine(folder, CoursePack.MapFile),
                $"""<osm><node id="1" lat="{lat}.5000" lon="{lon}"/><node id="2" lat="{lat}.5030" lon="{lon}"/><way id="9"><nd ref="1"/><nd ref="2"/><tag k="golf" v="hole"/><tag k="ref" v="1"/><tag k="par" v="4"/></way></osm>""");
            File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), """{ "id": "there", "name": "There", "version": 1 }""");
            Map("33", "-111.9000");   // Scottsdale
            var desert = CoursePack.Read(folder).Load();
            Assert.Equal(Region.Desert, desert.Region);
            Assert.All(desert.Holes, h => Assert.Equal(NativeGround.Desert, h.Native));
            string there = CourseFingerprint.Of(desert);
            Map("34", "-87.3000");    // north Alabama
            var green = CoursePack.Read(folder).Load();
            Assert.All(green.Holes, h => Assert.Equal(NativeGround.Grass, h.Native));
            Assert.NotEqual(there, CourseFingerprint.Of(green));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void TheFloorOfTheWoodsIsPineStrawBeyondTheFirstCut()
    {
        // Woods along the right of the hole, drawn (as mappers do) a little over the fairway's edge.
        var woods = new NativeArea(NativeGround.PineStraw, new Polygon([new P2(0, 10), new P2(300, 10), new P2(300, 120), new P2(0, 120)]));
        var hole = DesertHole(NativeGround.Grass) with { NativeAreas = [woods] };
        Assert.Equal(Lie.Fairway, hole.LieAt(new P2(150, 12)));
        Assert.Equal(Lie.Rough, hole.LieAt(new P2(150, 20)));
        Assert.Equal(Lie.PineStraw, hole.LieAt(new P2(150, 60)));
        Assert.Equal(Lie.DeepRough, hole.LieAt(new P2(150, -60)));     // no woods on the other side
        // Where the map marks the grass too, it is grass under the trees.
        var grass = new Polygon([new P2(0, 15), new P2(300, 15), new P2(300, 70), new P2(0, 70)]);
        Assert.Equal(Lie.DeepRough, (hole with { Turf = [grass] }).LieAt(new P2(150, 60)));
        Assert.Equal(Lie.PineStraw, (hole with { Turf = [grass] }).LieAt(new P2(150, 90)));
    }

    [Fact]
    public void MappedSandAndMarshAreWhatTheyAreUpToTheFairwaysEdge()
    {
        var sand = new NativeArea(NativeGround.Sand, new Polygon([new P2(100, 10), new P2(200, 10), new P2(200, 60), new P2(100, 60)]));
        var marsh = new NativeArea(NativeGround.Marsh, new Polygon([new P2(100, -60), new P2(200, -60), new P2(200, -10), new P2(100, -10)]));
        var hole = DesertHole(NativeGround.Grass) with { NativeAreas = [sand, marsh] };
        Assert.Equal(Lie.Fairway, hole.LieAt(new P2(150, 12)));
        Assert.Equal(Lie.Waste, hole.LieAt(new P2(150, 18)));          // where the first cut would be
        Assert.Equal(Lie.Marsh, hole.LieAt(new P2(150, -18)));
        Assert.Equal(Lie.Rough, hole.LieAt(new P2(50, 18)));
        Assert.Equal("Waste area", HoleRound.LieName(Lie.Waste));
        Assert.Equal("Pine straw", HoleRound.LieName(Lie.PineStraw));
    }

    [Fact]
    public void EachNativeGroundPlaysItsOwnWayAndCanBeTuned()
    {
        foreach (var lie in new[] { Lie.Desert, Lie.PineStraw, Lie.Waste, Lie.Marsh })
        {
            Assert.Contains(PhysicsTuning.SurfaceKinds, k => k.Lie == lie);
            Assert.Equal(CourseGround.DefaultSurfaceFor(lie).RollingResistance, CourseGround.SurfaceFor(lie).RollingResistance, 6);
        }
        double Rolling(Lie lie) => CourseGround.DefaultSurfaceFor(lie).RollingResistance;
        Assert.True(Rolling(Lie.PineStraw) < Rolling(Lie.Rough));
        Assert.True(Rolling(Lie.Waste) < Rolling(Lie.Bunker) && Rolling(Lie.Waste) > Rolling(Lie.Rough));
        Assert.True(Rolling(Lie.Marsh) > Rolling(Lie.DeepRough));
    }

    [Fact]
    public void ACoursesMapGivesItsWoodsSandAndMarsh()
    {
        string folder = Path.Combine(Path.GetTempPath(), "grimes-native-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // A hole running north, with a square of something from 30 to about 50 m east of its middle.
            void Map(string lat, string lon, string tags)
            {
                double la = double.Parse(lat) + 0.5, lo = double.Parse(lon);
                string N(int id, double dLat, double dLon) => FormattableString.Invariant($"<node id=\"{id}\" lat=\"{la + dLat:0.000000}\" lon=\"{lo + dLon:0.000000}\"/>");
                File.WriteAllText(Path.Combine(folder, CoursePack.MapFile),
                    "<osm>" + N(1, 0, 0) + N(2, 0.003, 0) + N(3, 0.001, 0.00033) + N(4, 0.002, 0.00033) + N(5, 0.002, 0.0006) + N(6, 0.001, 0.0006)
                    + """<way id="9"><nd ref="1"/><nd ref="2"/><tag k="golf" v="hole"/><tag k="ref" v="1"/><tag k="par" v="4"/></way>"""
                    + $"""<way id="10"><nd ref="3"/><nd ref="4"/><nd ref="5"/><nd ref="6"/><nd ref="3"/>{tags}</way></osm>""");
            }
            File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), """{ "id": "there", "name": "There", "version": 1 }""");
            Lie Beside(Course c) => c.Holes[0].LieAt(c.Holes[0].Tee + new P2(165, 38));

            Map("34", "-87.3000", """<tag k="natural" v="wood"/>""");            // north Alabama
            var pines = CoursePack.Read(folder).Load();
            Assert.Equal(Lie.PineStraw, Beside(pines));
            Map("43", "-87.7000", """<tag k="natural" v="wood"/>""");            // Wisconsin: woods, but not pines
            Assert.Equal(Lie.DeepRough, Beside(CoursePack.Read(folder).Load()));
            Map("34", "-87.3000", """<tag k="natural" v="sand"/>""");
            var dunes = CoursePack.Read(folder).Load();
            Assert.Equal(Lie.Waste, Beside(dunes));
            Assert.NotEqual(CourseFingerprint.Of(pines), CourseFingerprint.Of(dunes));
            Map("34", "-87.3000", """<tag k="natural" v="sand"/><tag k="golf" v="bunker"/>""");
            Assert.Equal(Lie.Bunker, Beside(CoursePack.Read(folder).Load()));
            Map("34", "-87.3000", """<tag k="natural" v="wetland"/>""");
            Assert.Equal(Lie.Marsh, Beside(CoursePack.Read(folder).Load()));
            Map("34", "-87.3000", "");
            string plain = CourseFingerprint.Of(CoursePack.Read(folder).Load());
            Assert.Equal(Lie.DeepRough, Beside(CoursePack.Read(folder).Load()));
            Assert.NotEqual(plain, CourseFingerprint.Of(dunes));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void TheLandAroundCanHoldMountains()
    {
        // The second .dem format: counts a tenth of a unit high, so heights can span 3,000 wu (the first stops at 655).
        using var dem = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(dem, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        using (var w = new BinaryWriter(gz))
        {
            w.Write("SQDEM2"u8);
            w.Write(2); w.Write(2);
            w.Write(-105.0); w.Write(38.0); w.Write(-104.0); w.Write(39.0);
            w.Write(1800f); w.Write(0.1f);
            foreach (short change in new short[] { 0, 30000, 5, 10 }) w.Write(change);   // rows: 0, 3000 wu; 0.5, 1.5 wu
        }
        dem.Position = 0;
        var grid = ElevationGrid.Load(dem);
        Assert.Equal(1800, grid.At(38.9, -104.9), 3);
        Assert.Equal(4800, grid.At(38.9, -104.1), 1);
        Assert.Equal(1801.5, grid.At(38.1, -104.1), 1);
    }
}
