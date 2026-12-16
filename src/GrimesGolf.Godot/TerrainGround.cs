using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The ground of a course with real heights: one mesh following the <see cref="Terrain"/> grid (in chunks, so
/// off-screen parts are culled), with the land around it (<see cref="HorizonGround"/>) or a flat apron running out to
/// the horizon, colored by a coverage texture of
/// the playing areas (fairway and tees, greens, bunkers, water). Coverage is anti-aliased when it's rasterized, so
/// edges stay smooth even though the texture is about a world unit per texel.
/// </summary>
public static class TerrainGround
{
    private const string Shader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2D mask : filter_linear_mipmap, repeat_disable;
        uniform sampler2D cut : filter_linear_mipmap, repeat_disable;   // first cut of rough (R; deep rough elsewhere), ponds with a level surface (G), cart paths (B), bridges (A)
        uniform vec3 deep_a : source_color; uniform vec3 deep_b : source_color;
        // Ground that isn't grass and isn't golf's: the desert floor beyond a desert course's grass (R: Hole.Native),
        // and what the map marks (Hole.NativeAreas): pine straw under the woods (G), sand (B), marsh (A). Two colors each.
        uniform sampler2D native_mask : filter_linear_mipmap, repeat_disable;
        uniform float native_on = 0.0;
        uniform vec3 native_a : source_color; uniform vec3 native_b : source_color;
        uniform vec3 straw_a : source_color; uniform vec3 straw_b : source_color;
        uniform vec3 waste_a : source_color; uniform vec3 waste_b : source_color;
        uniform vec3 marsh_a : source_color; uniform vec3 marsh_b : source_color;
        // Each native ground's own photos (assets/ground: desert, straw, dune, marsh; layers in that order), as two arrays
        // so the four sets take two samplers, not eight. Off (0) where they couldn't be loaded: the ground then borrows
        // the sand and grass photos as it did before it had its own.
        uniform sampler2DArray native_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2DArray native_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform float native_photos = 0.0;
        uniform vec3 native_mean[4];   // each color photo's average (linear), which its detail is measured against
        uniform vec4 native_tile = vec4(2.8, 2.2, 6.0, 2.7);   // wu per tile: desert, straw, dune, marsh
        uniform vec2 mask_origin;   // course coords (X north, Z east) of the texture's corner
        uniform vec2 mask_size;     // world units covered along X and Z
        uniform vec3 rough_a : source_color; uniform vec3 rough_b : source_color;
        uniform vec3 fair_a : source_color;  uniform vec3 fair_b : source_color;
        uniform vec3 green_a : source_color; uniform vec3 green_b : source_color;
        uniform vec3 sand : source_color;
        uniform vec3 concrete : source_color;
        uniform vec3 water : source_color;  // water that follows the ground (creeks, ditches)
        uniform vec3 pond_bed : source_color;   // under a pond's own water surface
        // Photo detail per area: tile size (wu), color variation, bumpiness (see Scenery.TurfLook).
        uniform vec3 rough_look; uniform vec3 fair_look; uniform vec3 green_look;
        uniform float sand_tile = 3.5;
        global uniform vec4 cup_hole;
        varying float steep;   // 0 on level ground, rising with the slope
        varying vec3 world_pos;
        """ + Scenery.TurfGlsl + Scenery.CloudGlsl + Scenery.ShadeGlsl + Scenery.WaterGlsl + """
        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            steep = 1.0 - normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz).y;
        """ + Scenery.TurfVertex + """
        }
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float noise(vec2 p) {
            vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
        }
        // photo_detail and photo_bump (Scenery.TurfGlsl) for one layer of the native ground's photos.
        vec3 native_detail(float layer, vec2 p, float tile, float strength) {
            vec3 mean = max(native_mean[int(layer)], vec3(0.01));
            vec3 d = mix(texture(native_albedo, vec3(p / tile, layer)).rgb, texture(native_albedo, vec3(turn(p) / (tile * 3.7), layer)).rgb, 0.35) / mean;
            float patch = dot(textureLod(native_albedo, vec3(turn(p) / 41.0, layer), 6.0).rgb / mean, vec3(1.0 / 3.0));
            return max(mix(vec3(1.0), d, strength) * (1.0 + (patch - 1.0) * 1.5), vec3(0.0));
        }
        vec3 native_bump(float layer, vec2 p, float tile) {
            return mix(texture(native_normal, vec3(p / tile, layer)).rgb, texture(native_normal, vec3(turn(p) / (tile * 3.7), layer)).rgb, 0.35);
        }
        // Mowing stripes: bands mown in turn one way and back along x. Grass leaning away from the eye shows its lighter
        // blades, so the bands swap light and dark as the view turns, and fade when looking across them.
        float stripes(float width, vec3 look) {
            float s = step(0.5, fract(world_pos.z / (2.0 * width))) * 2.0 - 1.0;
            return 0.985 + 0.085 * mix(s, s * look.x * 1.4, 0.65);
        }
        float edge(float coverage) { float w = max(fwidth(coverage), 0.02); return smoothstep(0.5 - w, 0.5 + w, coverage); }
        // Coverage for the edges. Near the camera: the full-resolution texture through a cubic B-spline (four bilinear
        // taps), so an edge follows a smooth curve instead of kinking at every one-unit texel. Further off: the mip level for
        // the screen direction that shows the most detail (the usual choice, the coarser one, smears a band of soft
        // edge across the ground seen at a low angle, ending in a straight seam where the level changes).
        vec4 coverage(sampler2D t, vec2 uv) {
            vec2 size = vec2(textureSize(t, 0));
            vec2 px = uv * size;
            float lod = log2(max(min(length(dFdx(px)), length(dFdy(px))), 1e-6));
            vec4 far = textureLod(t, uv, max(lod, 0.0));
            if (lod >= 1.0) return far;
            vec2 i = floor(px - 0.5), f = px - 0.5 - i;
            vec2 w0 = (1.0 - f) * (1.0 - f) * (1.0 - f) / 6.0;
            vec2 w1 = (4.0 - 6.0 * f * f + 3.0 * f * f * f) / 6.0;
            vec2 w2 = (1.0 + 3.0 * f + 3.0 * f * f - 3.0 * f * f * f) / 6.0;
            vec2 w3 = f * f * f / 6.0;
            vec2 g0 = w0 + w1, g1 = w2 + w3;
            vec2 h0 = (i - 0.5 + w1 / g0) / size, h1 = (i + 1.5 + w3 / g1) / size;
            vec4 cubic = g0.y * (g0.x * textureLod(t, vec2(h0.x, h0.y), 0.0) + g1.x * textureLod(t, vec2(h1.x, h0.y), 0.0))
                       + g1.y * (g0.x * textureLod(t, vec2(h0.x, h1.y), 0.0) + g1.x * textureLod(t, vec2(h1.x, h1.y), 0.0));
            return mix(cubic, far, clamp(lod, 0.0, 1.0));
        }
        void fragment() {
            if (cup_hole.w > 0.0 && distance(world_pos.xz, cup_hole.xy) < cup_hole.w) discard;
            vec2 course = vec2(-world_pos.z, world_pos.x);
            vec2 uv = vec2((course.y - mask_origin.y) / mask_size.y, (course.x - mask_origin.x) / mask_size.x);
            vec4 m = coverage(mask, uv);
            float n = noise(world_pos.xz * 0.12) * 0.6 + noise(world_pos.xz * 0.6) * 0.4;
            vec2 p = world_pos.xz;
            // Close by, the edges between surfaces follow the turf itself: where the blades in the photo stand tall the
            // longer grass reaches a little further, and sand creeps in between them. From the tee nothing changes.
            float close = 1.0 - smoothstep(12.0, 45.0, distance(world_pos, CAMERA_POSITION_WORLD));
            // (Each photo is read only where its surface shows: most of the ground is one surface, and reading them all
            // everywhere is what this shader's time would go on.)
            float tall = 0.0;
            if (close > 0.0 && ground_detail > 0.5) tall = (dot(texture(grass_albedo, p / 0.9).rgb, vec3(1.0 / 3.0)) / max(dot(textureLod(grass_albedo, vec2(0.5), 12.0).rgb, vec3(1.0 / 3.0)), 0.01) - 1.0) * close;
            float f = edge(m.r - tall * 0.3), g = edge(m.g - tall * 0.12), s = edge(m.b - tall * 0.35), w = edge(m.a);
            vec4 cutm = coverage(cut, uv);
            float pond = edge(cutm.g), bridge = edge(cutm.a), path = max(edge(cutm.b), bridge);
            // Blurred coverage (a few world units) for what happens just outside sand and water.
            vec4 near = textureLod(mask, uv, 2.0);
            // Each area's color times its photo detail; the rough's look also serves the deep rough.
            float mown = max(f, g), bare = max(max(s, w), path);
            vec3 c = mix(mix(deep_a, deep_b, n), mix(rough_a, rough_b, n), edge(cutm.r));
            float wild = 0.0, straw = 0.0, waste = 0.0, marsh = 0.0;
            if (native_on > 0.5) {
                vec4 nm = coverage(native_mask, uv);
                // Sand and marsh are as mapped; the first cut is grass before the woods' floor or the desert begins.
                waste = edge(nm.b - tall * 0.3);
                marsh = edge(nm.a) * (1.0 - waste);
                float beyond = (1.0 - edge(cutm.r)) * (1.0 - waste) * (1.0 - marsh);
                straw = edge(nm.g - tall * 0.3) * beyond;
                wild = edge(nm.r - tall * 0.3) * beyond * (1.0 - straw);
                // Marsh grass: its own photo (or the long grass's), in its own colors.
                c = mix(c, mix(marsh_a, marsh_b, n), marsh);
            }
            float grit = max(wild, waste);
            bool own = native_photos > 0.5;
            if (mown < 0.999 && bare < 0.999 && grit < 0.999) {
                vec3 grass = marsh < 0.999 || !own ? photo_detail(grass_albedo, p, rough_look.x, rough_look.y) : vec3(1.0);
                if (own && marsh > 0.001) grass = mix(grass, native_detail(3.0, p, native_tile.w, rough_look.y), marsh);
                c *= grass;
            }
            if (max(grit, straw) > 0.001) {
                float patches = noise(p * 0.035) * 0.55 + noise(p * 0.21) * 0.3 + noise(p * 1.9) * 0.15;
                // Fallen needles: the needles' own photo (or the grass photo's fine strands) in their rust, paler in patches.
                if (straw > 0.001) c = mix(c, mix(straw_a, straw_b, patches) * (0.85 + 0.3 * noise(p * 9.0)) * (own ? native_detail(1.0, p, native_tile.y, 1.1) : photo_detail(grass_albedo, p, rough_look.x * 0.7, 1.0)), straw);
                // Bare ground: broad patches of lighter and darker grit, washes running through it, a speckle of stones.
                if (wild > 0.001) c = mix(c, mix(native_a, native_b, patches) * (0.9 + 0.2 * noise(p * 11.0)) * (own ? native_detail(0.0, p, native_tile.x, 1.35) : photo_detail(sand_albedo, p, 6.0, 1.0)), wild);
                // Sand nobody rakes: windblown, lighter on the rises of its ripples.
                if (waste > 0.001) c = mix(c, mix(waste_a, waste_b, patches) * (0.93 + 0.14 * noise(p * 5.0)) * (own ? native_detail(2.0, p, native_tile.z, 1.0) : photo_detail(sand_albedo, p, sand_tile * 1.6, 1.0)), waste);
            }
            vec3 look = normalize(world_pos - CAMERA_POSITION_WORLD);
            // The collar: the fringe's band round each green (painted with the fairway), mown as one ring between the two.
            float collar = f * (1.0 - g) * smoothstep(0.03, 0.2, textureLod(mask, uv, 1.5).g);
            if (mown > 0.001 && bare < 0.999) {
                // Close-mown turf has its own photo: fairways and tees at one size, greens and their collars finer.
                if (f * (1.0 - g) * (1.0 - collar) > 0.001)
                    c = mix(c, mix(fair_a, fair_b, n) * stripes(6.0, look) * photo_detail(fine_albedo, p, fair_look.x, fair_look.y), f);
                else c = mix(c, mix(fair_a, fair_b, n), f);
                if (max(collar, g) > 0.001) {
                    vec3 fine = photo_detail(fine_albedo, p, green_look.x, green_look.y);
                    c = mix(c, mix(mix(fair_a, green_a, 0.45), mix(fair_b, green_b, 0.45), n) * 0.92 * fine, collar);
                    c = mix(c, mix(green_a, green_b, n) * stripes(1.5, look) * fine, g);
                }
            }
            // Cart paths: concrete, weathered in patches with a fine speckle.
            c = mix(c, concrete * (0.9 + 0.14 * n) * (0.95 + 0.1 * noise(p * 4.0)), path);
            // Grass just outside a bunker is its lip: a little longer and shadowed. Banks by water are wet and dark.
            c *= 1.0 - 0.18 * smoothstep(0.05, 0.4, near.b) * (1.0 - s);
            c *= 1.0 - 0.15 * smoothstep(0.05, 0.45, near.a) * (1.0 - w);
            // Sand: darker and damper in the shade under the lip, lighter on the floor.
            // Sand: damp and shaded on the faces under the lip, drier and lighter on the floor.
            float under_lip = max(1.0 - smoothstep(0.55, 0.95, m.b), (1.0 - smoothstep(0.5, 0.95, near.b)) * 0.6);
            float face = smoothstep(0.01, 0.12, steep);
            float soft = max(under_lip, face);
            // Raked on the floor; on the faces, the soft sand that slides down them. Wet sand is darker than wet grass.
            float slid = smoothstep(0.25, 0.75, soft);
            if (s > 0.001) {
                vec3 grains = vec3(1.0);
                if (slid < 0.999) grains = photo_detail(sand_albedo, p, sand_tile, 1.0);
                if (slid > 0.001) grains = mix(grains, photo_detail(face_albedo, p, 2.3, 1.0), slid);
                c = mix(c, sand * grains * mix(1.0, 0.72, soft) * mix(1.0, 0.8, ground_wet), s);
            }
            c = mix(c, mix(water, pond_bed, pond), w);
            // Bridges carry the path over the water.
            c = mix(c, concrete * (0.9 + 0.14 * n), bridge);
            w *= 1.0 - bridge;
            ALBEDO = c * cloud_light(world_pos, TIME, PROJECTION_MATRIX) * ground_shade_at(world_pos) * mix(1.0, 0.76, ground_wet * (1.0 - w));
            // Only the finest grass that's showing is sampled for bumps: rough, then fairway, then green, then sand.
            vec3 bump = vec3(0.5, 0.5, 1.0);
            if (s > 0.5) { if (slid > 0.5) bump = photo_bump(face_normal, p, 2.3); else bump = photo_bump(sand_normal, p, sand_tile); }
            else if (bare < 0.999) { if (mown > 0.5) bump = photo_bump(fine_normal, p, mix(fair_look.x, green_look.x, g)); else if (own && wild > 0.5) bump = native_bump(0.0, p, native_tile.x); else if (own && waste > 0.5) bump = native_bump(2.0, p, native_tile.z); else if (own && straw > 0.5) bump = native_bump(1.0, p, native_tile.y); else if (own && marsh > 0.5) bump = native_bump(3.0, p, native_tile.w); else if (grit > 0.5) bump = photo_bump(sand_normal, p, 6.0); else bump = photo_bump(grass_normal, p, rough_look.x); }
            float open_water = w * (1.0 - pond);
            NORMAL_MAP = mix(bump, water_normal(p, TIME), open_water);
            NORMAL_MAP_DEPTH = mix(mix(mix(mix(rough_look.z, fair_look.z, f), green_look.z, g), 0.8, s), 1.0, w) * (1.0 - w * pond) * (1.0 - 0.85 * path);
            // Close-mown greens have a soft sheen where they face the sun.
            float sheen = g * (1.0 - s) * (1.0 - w);
            // Soaked ground shines: grass most, sand a little.
            float dry = mix(0.9, 0.55, sheen);
            ROUGHNESS = mix(mix(dry, mix(0.6, 0.52, 1.0 - s), ground_wet), 0.04, open_water);
            SPECULAR = mix(mix(mix(0.25, 0.42, sheen), 0.4, ground_wet), 0.5, open_water);
        }
        """;

    private const int Chunk = 128;          // cells per mesh chunk side
    private const double Texel = 1.0;       // world units per coverage texel
    private const float Apron = 4000;       // flat ground beyond the modeled area

    /// <summary>Adds the ground meshes and ponds; returns the ground material (its coverage textures serve <see cref="GrassField"/>).</summary>
    public static ShaderMaterial Build(Node3D parent, Course course, Terrain terrain)
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = Shader } };
        var area = terrain.Area;
        // The soft shade of hollows and of the ground under the trees, baked once for every ground shader.
        var crowns = (course.StandingTrees ?? []).Select(tree =>
        {
            var form = TreeShape.FormOf(tree, course.Region);
            return (tree.At, TreeShape.Width(tree, form) * TreeShape.Reach(form));
        });
        Scenery.SetGroundShade(GroundShade.Bake(terrain.HeightAt, crowns, area.Min, area.Max));
        var (mask, cut) = BuildMask(course, terrain);
        Dress(material, mask, cut, NativeMask(course.Holes[0], course.Holes, area), area);

        for (int i0 = 0; i0 < terrain.CountX - 1; i0 += Chunk)
            for (int j0 = 0; j0 < terrain.CountZ - 1; j0 += Chunk)
                parent.AddChild(new MeshInstance3D
                {
                    Mesh = BuildChunk(terrain, i0, j0, Math.Min(Chunk, terrain.CountX - 1 - i0), Math.Min(Chunk, terrain.CountZ - 1 - j0)),
                    MaterialOverride = material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
        // Beyond the modeled ground: the land around the course if it came with it, else the flat apron. (The iPad keeps the apron.)
        bool horizon = false;
#if !GG_IOS
        horizon = HorizonGround.Build(parent, course, terrain, DryMask(course, terrain));
#endif
        if (!horizon)
        {
            parent.AddChild(new MeshInstance3D { Mesh = BuildApron(terrain), MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            // The sea is drawn all the same where the course has one (the iPad), since it plays: see SeaSheet.
            Ocean.Find(course, terrain)?.Build(parent, DryMask(course, terrain));
        }

        // Ponds: a level water surface over the carved bed.
        var water = Scenery.Water(seeThrough: true);
        foreach (var w in course.Holes[0].Water)
            if (terrain.WaterLevel(w) is { } level && Outline(w) is { } outline)
                foreach (var piece in AroundIslands(outline, w))
                    foreach (var part in OnTheGround(piece, w, area))
                        parent.AddChild(Scenery.Flat(part, (float)level, water));
        return material;
    }

    /// <summary>
    /// The part of a pond's outline over the modeled ground (the outline itself if it's all there). Past its edge the
    /// land around is drawn from coarser heights that weren't carved for the pond nor banked round it, and lie a little
    /// above or below its level as they please: a big lake's sheet carried on over them showed there as shallow water,
    /// shore foam and all, cut off along the edge of the modeled ground.
    /// </summary>
    private static IEnumerable<IReadOnlyList<P2>> OnTheGround(IReadOnlyList<P2> outline, Shape pond, Bounds area)
    {
        var box = pond.Box;
        if (box.Min.X >= area.Min.X && box.Min.Z >= area.Min.Z && box.Max.X <= area.Max.X && box.Max.Z <= area.Max.Z)
            return new[] { outline };
        var ring = outline.Select(q => new Vector2((float)q.X, (float)q.Z)).ToArray();
        var ground = new[] { new Vector2((float)area.Min.X, (float)area.Min.Z), new Vector2((float)area.Max.X, (float)area.Min.Z),
                             new Vector2((float)area.Max.X, (float)area.Max.Z), new Vector2((float)area.Min.X, (float)area.Max.Z) };
        return Geometry2D.IntersectPolygons(ring, ground)
            .Where(part => part.Length >= 3 && !Geometry2D.IsPolygonClockwise(part))
            .Select(part => (IReadOnlyList<P2>)part.Select(v => new P2(v.X, v.Y)).ToList());
    }

    /// <summary>Gives the ground's material its coverage textures (<paramref name="wild"/>: the native ground's, if any), where they lie, and the region's colors.</summary>
    private static void Dress(ShaderMaterial material, ImageTexture mask, ImageTexture cut, ImageTexture? wild, Bounds area)
    {
        material.SetShaderParameter("mask", mask);
        material.SetShaderParameter("cut", cut);
        if (wild != null)
        {
            material.SetShaderParameter("native_mask", wild);
            material.SetShaderParameter("native_on", 1f);
            if (Scenery.NativePhotos() is var (albedo, normal, means))
            {
                material.SetShaderParameter("native_albedo", albedo);
                material.SetShaderParameter("native_normal", normal);
                material.SetShaderParameter("native_mean", means);
                material.SetShaderParameter("native_photos", 1f);
            }
            foreach (var (name, kind) in new[] { ("native", NativeGround.Desert), ("straw", NativeGround.PineStraw), ("waste", NativeGround.Sand), ("marsh", NativeGround.Marsh) })
            {
                var (a, b) = Scenery.Look.Ground(kind);
                material.SetShaderParameter(name + "_a", Scenery.ColorOf(a));
                material.SetShaderParameter(name + "_b", Scenery.ColorOf(b));
            }
        }
        material.SetShaderParameter("deep_a", Scenery.DeepRough); material.SetShaderParameter("deep_b", Scenery.DeepRoughAlt);
        material.SetShaderParameter("mask_origin", new Vector2((float)area.Min.X, (float)area.Min.Z));
        material.SetShaderParameter("mask_size", new Vector2((float)(area.Max.X - area.Min.X), (float)(area.Max.Z - area.Min.Z)));
        material.SetShaderParameter("rough_a", Scenery.Rough); material.SetShaderParameter("rough_b", Scenery.RoughAlt);
        material.SetShaderParameter("fair_a", Scenery.Fairway); material.SetShaderParameter("fair_b", Scenery.FairwayAlt);
        material.SetShaderParameter("green_a", Scenery.Green); material.SetShaderParameter("green_b", Scenery.GreenAlt);
        material.SetShaderParameter("sand", Scenery.SandColor);
        material.SetShaderParameter("concrete", Scenery.Concrete);
        Vector3 Look(Scenery.Turf t) { var (tile, detail, bump) = Scenery.TurfLook(t); return new Vector3(tile, detail, bump); }
        material.SetShaderParameter("rough_look", Look(Scenery.Turf.Rough));
        material.SetShaderParameter("fair_look", Look(Scenery.Turf.Fairway));
        material.SetShaderParameter("green_look", Look(Scenery.Turf.Green));
        material.SetShaderParameter("sand_tile", Scenery.SandTile);
        Scenery.SetTurfTextures(material);
        material.SetShaderParameter("water", Scenery.WaterDeep);
        material.SetShaderParameter("pond_bed", new Color(0.16f, 0.17f, 0.11f));
    }

    /// <summary>
    /// The ground's material for a course without heights (see <c>CourseWorld.BuildFlatGround</c>), where some of its
    /// ground isn't grass; null on a course that is grass throughout, which needs none. It paints one flat sheet with
    /// the deep rough, the first cut and the native ground, by the same coverage and in the same colors as the ground
    /// with heights, so the desert, the needles, the sand and the marsh begin where <see cref="Hole.LieAt"/> has
    /// them. The playing areas are the flat course's own layers, lying over the sheet.
    /// </summary>
    /// <param name="holes">The holes drawn (their tees have a first cut, and turf round them).</param>
    /// <param name="area">What is drawn: beyond it the sheet carries on as the ground is at its edge.</param>
    public static ShaderMaterial? FlatMaterial(Hole hole, IReadOnlyList<Hole> holes, Bounds area)
    {
        // (A little room past the last shape, so that it's the open ground that carries on to the horizon, not a shape cut off at the edge.)
        area = area.Expand(8 * Texel);
        if (NativeMask(hole, holes, area) is not { } wild) return null;
        int w = (int)Math.Ceiling((area.Max.Z - area.Min.Z) / Texel), h = (int)Math.Ceiling((area.Max.X - area.Min.X) / Texel);
        var cut = new byte[w * h * 4];
        foreach (var s in Scenery.FirstCut(hole).Concat(holes.Select(Scenery.TeeCut))) Rasterize(s, area, w, h, cut, 0);
        var material = new ShaderMaterial { Shader = new Shader { Code = Shader } };
        // No fairway, green, sand or water in the sheet itself: an empty texture, where a missing one would read as all four.
        Dress(material, Texture(new byte[4], 1, 1), Texture(cut, w, h), wild, area);
        return material;
    }

    private static ImageTexture Texture(byte[] rgba, int w, int h)
    {
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, rgba);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// A pond's outline as pieces that leave its islands out (the outline itself if it has none). A filled outline
    /// can't have a gap in it, so the pond is cut in two through each island, which leaves the island as a notch in the
    /// edge of both halves.
    /// </summary>
    private static IEnumerable<IReadOnlyList<P2>> AroundIslands(IReadOnlyList<P2> outline, Shape pond)
    {
        if (pond is not Polygon { Holes.Count: > 0 } p) return new[] { outline };
        static Vector2[] Ring(IEnumerable<P2> pts)
        {
            var ring = pts.Select(q => new Vector2((float)q.X, (float)q.Z)).ToArray();
            if (Geometry2D.IsPolygonClockwise(ring)) Array.Reverse(ring);
            return ring;
        }
        static Rect2 BoxOf(Vector2[] ring) =>
            new Rect2(ring[0], Vector2.Zero).Expand(new Vector2(ring.Min(v => v.X), ring.Min(v => v.Y))).Expand(new Vector2(ring.Max(v => v.X), ring.Max(v => v.Y)));

        var all = p.Box.Expand(10);
        var pieces = new List<Vector2[]> { Ring(outline) };
        foreach (var island in p.Holes)
        {
            var cut = Ring(island.Points);
            var reach = BoxOf(cut);
            float mid = reach.GetCenter().X;
            var halves = new[]
            {
                Ring(new[] { all.Min, new P2(mid, all.Min.Z), new P2(mid, all.Max.Z), new P2(all.Min.X, all.Max.Z) }),
                Ring(new[] { new P2(mid, all.Min.Z), new P2(all.Max.X, all.Min.Z), all.Max, new P2(mid, all.Max.Z) }),
            };
            var next = new List<Vector2[]>();
            foreach (var piece in pieces)
            {
                if (!BoxOf(piece).Intersects(reach)) { next.Add(piece); continue; }
                foreach (var half in halves)
                    foreach (var part in Geometry2D.IntersectPolygons(piece, half))
                        foreach (var rest in Geometry2D.ClipPolygons(part, cut))
                            if (!Geometry2D.IsPolygonClockwise(rest) && rest.Length >= 3) next.Add(rest);
            }
            pieces = next;
        }
        return pieces.Select(ring => (IReadOnlyList<P2>)ring.Select(v => new P2(v.X, v.Y)).ToList());
    }

    private static IReadOnlyList<P2>? Outline(Shape s) => s switch { Polygon p => p.Points, Ellipse e => e.Outline(48), _ => null };

    /// <summary>
    /// Height of the drawn ground at a point: the mesh's triangles, which differ slightly from
    /// <see cref="Terrain.HeightAt(P2)"/>'s bilinear blend inside each cell. For things that must sit exactly on it.
    /// </summary>
    public static float MeshHeightAt(Terrain t, P2 p)
    {
        double fx = Math.Clamp((p.X - t.Origin.X) / t.Cell, 0, t.CountX - 1.000001);
        double fz = Math.Clamp((p.Z - t.Origin.Z) / t.Cell, 0, t.CountZ - 1.000001);
        int i = (int)fx, j = (int)fz;
        float tx = (float)(fx - i), tz = (float)(fz - j);
        // Each cell is split along the diagonal from (i + 1, j) to (i, j + 1) (see BuildChunk).
        float h10 = t.HeightAt(i + 1, j), h01 = t.HeightAt(i, j + 1);
        if (tx + tz <= 1)
        {
            float h00 = t.HeightAt(i, j);
            return h00 + tx * (h10 - h00) + tz * (h01 - h00);
        }
        float h11 = t.HeightAt(i + 1, j + 1);
        return h11 + (1 - tx) * (h01 - h11) + (1 - tz) * (h10 - h11);
    }

    private static Vector3 Normal(Terrain t, int i, int j)
    {
        // Height slope along course X and Z, then into Godot axes (x = course Z, z = -course X).
        double gx = (t.HeightAt(i + 1, j) - t.HeightAt(i - 1, j)) / (2 * t.Cell);
        double gz = (t.HeightAt(i, j + 1) - t.HeightAt(i, j - 1)) / (2 * t.Cell);
        return new Vector3((float)-gz, 1, (float)gx).Normalized();
    }

    private static ArrayMesh BuildChunk(Terrain t, int i0, int j0, int ni, int nj)
    {
        var verts = new Vector3[(ni + 1) * (nj + 1)];
        var normals = new Vector3[verts.Length];
        for (int a = 0; a <= ni; a++)
            for (int b = 0; b <= nj; b++)
            {
                int i = i0 + a, j = j0 + b, k = a * (nj + 1) + b;
                verts[k] = Scenery.ToGodot(t.Point(i, j), t.HeightAt(i, j));
                normals[k] = Normal(t, i, j);
            }
        var indices = new int[ni * nj * 6];
        int n = 0;
        for (int a = 0; a < ni; a++)
            for (int b = 0; b < nj; b++)
            {
                int k = a * (nj + 1) + b;
                // Wound so the faces point up (seen from above, Godot's front faces are clockwise).
                indices[n++] = k; indices[n++] = k + nj + 1; indices[n++] = k + 1;
                indices[n++] = k + 1; indices[n++] = k + nj + 1; indices[n++] = k + nj + 2;
            }
        return Surface(verts, normals, indices);
    }

    /// <summary>A ring from the edge of the modeled ground out to the horizon, level with the edge.</summary>
    private static ArrayMesh BuildApron(Terrain t)
    {
        // Walk the grid's edge once around.
        var edge = new List<(int I, int J)>();
        for (int j = 0; j < t.CountZ - 1; j++) edge.Add((0, j));
        for (int i = 0; i < t.CountX - 1; i++) edge.Add((i, t.CountZ - 1));
        for (int j = t.CountZ - 1; j > 0; j--) edge.Add((t.CountX - 1, j));
        for (int i = t.CountX - 1; i > 0; i--) edge.Add((i, 0));

        var center = t.Area.Center;
        var verts = new Vector3[edge.Count * 2];
        var normals = new Vector3[verts.Length];
        for (int e = 0; e < edge.Count; e++)
        {
            var p = t.Point(edge[e].I, edge[e].J);
            float h = t.HeightAt(edge[e].I, edge[e].J);
            var outward = p - center;
            outward *= Apron / outward.Length;
            verts[2 * e] = Scenery.ToGodot(p, h);
            verts[2 * e + 1] = Scenery.ToGodot(p + outward, h);
            normals[2 * e] = normals[2 * e + 1] = Vector3.Up;
        }
        var indices = new List<int>();
        for (int e = 0; e < edge.Count; e++)
        {
            int a = 2 * e, b = 2 * ((e + 1) % edge.Count);
            indices.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
        }
        return Surface(verts, normals, indices.ToArray());
    }

    private static ArrayMesh Surface(Vector3[] verts, Vector3[] normals, int[] indices)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    // ---- coverage texture ------------------------------------------------------------------------

    /// <summary>
    /// RGBA coverage of the playing areas over the terrain: R fairways, tees and the fringe round greens,
    /// G greens, B bunkers, A water; and a second texture with the first cut (R), ponds that have their own level
    /// surface (G), cart paths (B) and their bridges over water (A). Rows run along course X, columns along course Z.
    /// </summary>
    /// <summary>
    /// Where the sea isn't drawn over the modeled ground, on a course that has one (null otherwise): the built surfaces
    /// that play as themselves under its level, as <see cref="Hole.LieAt"/> has them (greens with their fringe, tees,
    /// bunkers, paths and bridges, and the fairways the map has, not those generated along a hole's line). And the
    /// mapped ponds that lie level (<see cref="Terrain.WaterLevel"/>): they have their own water surface, which a ball
    /// splashes into (<see cref="Hole.WaterSurfaceAt"/>), and the sea's sheet and its surf aren't drawn over or under it.
    /// </summary>
    private static Ocean.Dry? DryMask(Course course, Terrain terrain)
    {
        if (course.Holes.Count == 0 || course.Holes[0].Sea == null) return null;
        var area = terrain.Area;
        int w = (int)Math.Ceiling((area.Max.Z - area.Min.Z) / Texel), h = (int)Math.Ceiling((area.Max.X - area.Min.X) / Texel);
        var data = new byte[w * h * 4];
        var hole = course.Holes[0];
        var dry = hole.Greens.Select(g => Scenery.Grown(g, Hole.FringeWidth)).Concat(hole.Tees).Concat(hole.Bunkers)
            .Concat(hole.CartPaths).Concat(hole.Bridges).Concat(hole.Fairways.Where(f => f is not Strip))
            .Concat(hole.Water.Where(x => terrain.WaterLevel(x) != null));
        foreach (var s in dry) Rasterize(s, area, w, h, data, 0);
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        return new Ocean.Dry(ImageTexture.CreateFromImage(image), new Bounds(area.Min, area.Min + new P2(h * Texel, w * Texel)));
    }

    private static (ImageTexture Mask, ImageTexture Cut) BuildMask(Course course, Terrain terrain)
    {
        var area = terrain.Area;
        int w = (int)Math.Ceiling((area.Max.Z - area.Min.Z) / Texel), h = (int)Math.Ceiling((area.Max.X - area.Min.X) / Texel);
        var data = new byte[w * h * 4];
        var cut = new byte[w * h * 4];
        var hole = course.Holes[0];   // a mapped course's holes share their feature lists
        void Paint(byte[] into, IEnumerable<Shape> shapes, int channel)
        {
            foreach (var s in shapes) Rasterize(s, area, w, h, into, channel);
        }
        Paint(data, hole.Fairways.Concat(hole.Tees), 0);
        Paint(data, hole.Greens.Select(g => Scenery.Grown(g, Hole.FringeWidth)), 0);   // fringe
        Paint(data, hole.Greens, 1);
        Paint(data, hole.Bunkers, 2);
        Paint(data, hole.Water, 3);
        // First cut of rough (the rest of the rough is deep rough): the shared areas, plus around every hole's tee.
        Paint(cut, Scenery.FirstCut(hole).Concat(course.Holes.Select(Scenery.TeeCut)), 0);
        Paint(cut, hole.Water.Where(w => terrain.WaterLevel(w) != null), 1);
        BedUnderWaterOnly(hole.Water, terrain, area, w, h, data, cut);
        Paint(cut, hole.CartPaths, 2);
        // (A stone bridge is a model standing over the water, not a path laid on it: see Landmarks.)
        Paint(cut, hole.Bridges.Where(b => !course.Landmarks.IsStoneBridge(b)), 3);

        ImageTexture Texture(byte[] bytes)
        {
            var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, bytes);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }
        return (Texture(data), Texture(cut));
    }

    /// <summary>
    /// Where the ground is neither grass nor golf's (null on a course that is grass throughout), as
    /// <see cref="Hole.LieAt"/> has it. Red: the desert floor, which is everywhere but the turf (the grass the map
    /// marks out, or failing that the ground near the fairways, tees and greens). Green, blue and alpha: the woods'
    /// pine straw (not where the map marks grass), sand and marsh the map marks.
    /// </summary>
    /// <param name="hole">A mapped course's holes share their feature lists: any one of them.</param>
    /// <param name="holes">Every hole drawn, for the turf round each tee.</param>
    private static ImageTexture? NativeMask(Hole hole, IReadOnlyList<Hole> holes, Bounds area)
    {
        bool beach = hole.Sea is { IsCoast: true };
        if (hole.Native == NativeGround.Grass && hole.NativeAreas.Count == 0 && !beach) return null;
        int w = (int)Math.Ceiling((area.Max.Z - area.Min.Z) / Texel), h = (int)Math.Ceiling((area.Max.X - area.Min.X) / Texel);
        var data = new byte[w * h * 4];
        foreach (var patch in hole.NativeAreas)
            if (patch.Kind is NativeGround.PineStraw or NativeGround.Sand or NativeGround.Marsh)
                Rasterize(patch.Shape, area, w, h, data, patch.Kind == NativeGround.PineStraw ? 1 : patch.Kind == NativeGround.Sand ? 2 : 3);
        // The beach the map doesn't draw (SeaSheet.IsBeach), as sand: it plays as waste sand (Hole.LieAt).
        // And the bed under the sea, where grass showed through the shallows.
        if (beach)
            System.Threading.Tasks.Parallel.For(0, h, r =>
            {
                for (int c = 0; c < w; c++)
                {
                    var p = new P2(area.Min.X + (r + 0.5) * Texel, area.Min.Z + (c + 0.5) * Texel);
                    if (hole.Sea!.IsBeach(p) || hole.Sea.Covers(p)) data[(r * w + c) * 4 + 2] = 255;
                }
            });
        if (hole.Native != NativeGround.Grass || hole.Turf.Count > 0)
        {
            var turf = hole.Turf.Count > 0
                ? hole.Turf
                : hole.Fairways.Concat(hole.Tees).Concat(hole.Greens).Select(s => Scenery.Grown(s, Hole.NativeFrom))
                    .Concat(holes.Select(x => (Shape)new Ellipse(x.Tee, Hole.TeeBoxRadius + Hole.NativeFrom, Hole.TeeBoxRadius + Hole.NativeFrom)));
            foreach (var s in turf) Rasterize(s, area, w, h, data, 0);
            bool desert = hole.Native != NativeGround.Grass;
            for (int k = 0; k < data.Length; k += 4)
            {
                byte beyond = (byte)(255 - data[k]);
                data[k] = desert ? beyond : (byte)0;
                if (hole.Turf.Count > 0) data[k + 1] = Math.Min(data[k + 1], beyond);   // grass the map marks isn't the woods' floor
            }
        }
        return Texture(data, w, h);
    }

    /// <summary>
    /// Keeps the dark bed painted inside a pond's outline to the ground that is under its water: where the bank stands
    /// above it (the outline drawn a little up the bank, or the carving not reaching the edge between two grid
    /// points), the bed's color showed as a dark face along the shore. There the ground is grass down to the water.
    /// And where a creek runs out of the pond, the first of the bed under the lip is the creek's water instead, so the
    /// two join without a dark line.
    /// </summary>
    private static void BedUnderWaterOnly(IReadOnlyList<Shape> water, Terrain terrain, Bounds area, int w, int h, byte[] data, byte[] cut)
    {
        const double sharp = 2.5, mouth = 4, lip = 0.8;   // coverage per wu of depth; wu round a creek; wu of depth
        var flowing = water.Where(x => terrain.WaterLevel(x) == null).ToList();
        foreach (var pond in water)
        {
            if (terrain.WaterLevel(pond) is not { } level) continue;
            var b = pond.Box.Expand(1);
            var creeks = flowing.Where(f => f.Box.Expand(mouth) is var near && near.Min.X <= b.Max.X && near.Max.X >= b.Min.X && near.Min.Z <= b.Max.Z && near.Max.Z >= b.Min.Z).ToList();
            int r0 = Math.Max(0, (int)((b.Min.X - area.Min.X) / Texel)), r1 = Math.Min(h - 1, (int)((b.Max.X - area.Min.X) / Texel));
            int c0 = Math.Max(0, (int)((b.Min.Z - area.Min.Z) / Texel)), c1 = Math.Min(w - 1, (int)((b.Max.Z - area.Min.Z) / Texel));
            System.Threading.Tasks.Parallel.For(r0, r1 + 1, r =>
            {
                for (int c = c0; c <= c1; c++)
                {
                    int idx = (r * w + c) * 4;
                    if (cut[idx + 1] == 0) continue;
                    var p = new P2(area.Min.X + (r + 0.5) * Texel, area.Min.Z + (c + 0.5) * Texel);
                    double depth = level - terrain.HeightAt(p);
                    if (pond.DistanceTo(p) is var beyond && (beyond > 1 || (depth > lip + 0.5 / sharp && (creeks.Count == 0 || beyond < -lip * 3)))) continue;
                    byte Under(double by) => (byte)(255 * Math.Clamp(0.5 + by * sharp, 0, 1));
                    if (creeks.Any(f => f.IsNear(p, mouth))) cut[idx + 1] = beyond > -lip * 3 ? (byte)0 : Math.Min(cut[idx + 1], Under(depth - lip));
                    if (!creeks.Any(f => f.Contains(p))) data[idx + 3] = Math.Min(data[idx + 3], Under(depth));
                }
            });
        }
    }

    /// <summary>Adds a shape's coverage (0-255, anti-aliased) to one channel, keeping the larger value.</summary>
    private static void Rasterize(Shape shape, Bounds area, int w, int h, byte[] data, int channel)
    {
        var box = shape.Box;
        int r0 = Math.Max(0, (int)((box.Min.X - area.Min.X) / Texel) - 1), r1 = Math.Min(h - 1, (int)((box.Max.X - area.Min.X) / Texel) + 1);
        int c0 = Math.Max(0, (int)((box.Min.Z - area.Min.Z) / Texel) - 1), c1 = Math.Min(w - 1, (int)((box.Max.Z - area.Min.Z) / Texel) + 1);
        if (r0 > r1 || c0 > c1) return;
        int cols = c1 - c0 + 1;
        var cover = new float[(r1 - r0 + 1) * cols];

        if (shape is Polygon poly)
        {
            // Scanlines: 4 per texel row; spans add their exact overlap with each texel column.
            const int sub = 4;
            // (An island's outline is crossed like the pond's own, which leaves it out.)
            var rings = poly.Holes.Select(i => i.Points).Prepend(poly.Points).ToList();
            var xs = new List<double>();
            for (int r = r0; r <= r1; r++)
                for (int s = 0; s < sub; s++)
                {
                    double x = area.Min.X + (r + (s + 0.5) / sub) * Texel;
                    xs.Clear();
                    foreach (var pts in rings)
                        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                        {
                            P2 a = pts[i], b = pts[j];
                            if ((a.X > x) != (b.X > x)) xs.Add(a.Z + (x - a.X) / (b.X - a.X) * (b.Z - a.Z));
                        }
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                    {
                        double z0 = (xs[k] - area.Min.Z) / Texel, z1 = (xs[k + 1] - area.Min.Z) / Texel;
                        for (int c = Math.Max(c0, (int)z0); c <= Math.Min(c1, (int)z1); c++)
                        {
                            double overlap = Math.Min(z1, c + 1) - Math.Max(z0, c);
                            if (overlap > 0) cover[(r - r0) * cols + (c - c0)] += (float)(overlap / sub);
                        }
                    }
                }
        }
        else if (shape is Strip strip)
        {
            // A segment at a time, near it only: a long stream's box can be most of the course, and it has hundreds of segments.
            double reach = strip.Width / 2 + 2 * Texel;
            for (int i = 0; i + 1 < strip.Points.Count; i++)
            {
                P2 a = strip.Points[i], b = strip.Points[i + 1];
                var segment = new Strip(new[] { a, b }, strip.Width);
                int top = Math.Max(r0, (int)((Math.Min(a.X, b.X) - reach - area.Min.X) / Texel)), bottom = Math.Min(r1, (int)((Math.Max(a.X, b.X) + reach - area.Min.X) / Texel));
                int left = Math.Max(c0, (int)((Math.Min(a.Z, b.Z) - reach - area.Min.Z) / Texel)), right = Math.Min(c1, (int)((Math.Max(a.Z, b.Z) + reach - area.Min.Z) / Texel));
                for (int r = top; r <= bottom; r++)
                    for (int c = left; c <= right; c++)
                    {
                        var p = new P2(area.Min.X + (r + 0.5) * Texel, area.Min.Z + (c + 0.5) * Texel);
                        ref float value = ref cover[(r - r0) * cols + (c - c0)];
                        value = Math.Max(value, (float)Math.Clamp(0.5 - segment.DistanceTo(p) / Texel, 0, 1));
                    }
            }
        }
        else
        {
            // Other shapes: from distance to the edge (one texel of soft edge).
            for (int r = r0; r <= r1; r++)
                for (int c = c0; c <= c1; c++)
                {
                    var p = new P2(area.Min.X + (r + 0.5) * Texel, area.Min.Z + (c + 0.5) * Texel);
                    cover[(r - r0) * cols + (c - c0)] = (float)Math.Clamp(0.5 - shape.DistanceTo(p) / Texel, 0, 1);
                }
        }

        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
            {
                int idx = (r * w + c) * 4 + channel;
                byte v = (byte)Math.Clamp((int)(cover[(r - r0) * cols + (c - c0)] * 255 + 0.5), 0, 255);
                if (v > data[idx]) data[idx] = v;
            }
    }
}
