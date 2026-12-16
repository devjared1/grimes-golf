"""
Builds every tree species of a pack into the pack's folder of the game's scenery. Run by build.ps1, inside Blender:

    blender -b -P tools/trees/build.py -- --out src/GrimesGolf.Godot/scenery/trees/trees-southeast
        [--species-dir tools/trees/species/trees-southeast] [--species white-oak,...] [--preview DIR] [--no-impostors]

For each species file in the pack's folder of species/ it renders the leaf atlas, then for each variant grows the tree, checks it against
the shape a ball meets (envelope.json), exports <variant>.glb (meshes "lod0" and "lod1", each with a "bark" and a
"leaves" surface) and bakes its impostor. trees.json lists what was built, for the game.
"""
import argparse
import glob
import json
import math
import os
import sys
import time

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import barkgen    # noqa: E402
import impostor   # noqa: E402
import leaves     # noqa: E402
import treegen    # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
#: How far a crown may poke out of the shape a ball meets, as a share of the tree's width (leaf tips, not whole limbs).
TOLERANCE = 0.05


def to_mesh(name, lod):
    """A Blender mesh from a lod's bark and leaves (unit space, the game's axes), in slots 0 and 1."""
    parts = [lod["bark"], lod["leaves"]]
    v = np.concatenate([p[0] for p in parts])
    n = np.concatenate([p[1] for p in parts])
    uv = np.concatenate([p[2] for p in parts])
    c = np.concatenate([p[3] for p in parts])
    offset = len(parts[0][0])
    tri = np.concatenate([parts[0][4], parts[1][4] + offset]) if len(parts[1][4]) else parts[0][4]
    me = bpy.data.meshes.new(name)
    me.from_pydata(np.stack([v[:, 0], -v[:, 2], v[:, 1]], axis=1).tolist(), [], tri.tolist())
    me.polygons.foreach_set("material_index", np.concatenate([np.zeros(len(parts[0][4]), np.int32), np.ones(len(parts[1][4]), np.int32)]))
    me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), dtype=bool))
    loops = np.empty(len(me.loops), dtype=np.int32)
    me.loops.foreach_get("vertex_index", loops)
    layer = me.uv_layers.new(name="UVMap")
    # (glTF counts v from the top, Blender from the bottom.)
    layer.data.foreach_set("uv", np.stack([uv[loops, 0], 1 - uv[loops, 1]], axis=1).ravel())
    col = me.color_attributes.new("Col", 'FLOAT_COLOR', 'POINT')
    col.data.foreach_set("color", np.concatenate([c, np.ones((len(c), 1), np.float32)], axis=1).ravel())
    me.color_attributes.active_color = col
    me.color_attributes.render_color_index = 0
    for slot in ("bark", "leaves"):
        me.materials.append(bpy.data.materials.get(slot) or bpy.data.materials.new(slot))
    me.update()
    me.normals_split_custom_set_from_vertices(np.stack([n[:, 0], -n[:, 2], n[:, 1]], axis=1).tolist())
    return me


def export(path, meshes):
    for o in list(bpy.context.scene.collection.objects):
        bpy.data.objects.remove(o)
    for name, me in meshes.items():
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=False,
                              export_normals=True, export_tangents=False, export_texcoords=True, export_materials='EXPORT',
                              export_vertex_color='ACTIVE', export_all_vertex_colors=False, export_active_vertex_color_when_no_material=True,
                              export_animations=False, export_cameras=False, export_lights=False, export_extras=False)


TEXTURE_IMPORT = """[remap]

importer="texture"
type="CompressedTexture2D"

[params]

compress/mode=2
compress/high_quality=false
compress/normal_map=2
mipmaps/generate=true
process/fix_alpha_border=false
detect_3d/compress_to=0
"""

MODEL_IMPORT = """[remap]

importer="scene"
type="PackedScene"

[params]

meshes/ensure_tangents=false
meshes/generate_lods=false
meshes/create_shadow_meshes=false
meshes/light_baking=0
animation/import=false
"""


def write_imports(folder):
    """Tells Godot how to bring each file in (compressed for the graphics card, with smaller copies for distance; the
    models as they are, without Godot's own simplified copies). Godot fills in the rest when it first sees them."""
    for root, _, files in os.walk(folder):
        if ".tmp" in root:
            continue
        for f in files:
            kind = TEXTURE_IMPORT if f.endswith((".png", ".jpg")) else MODEL_IMPORT if f.endswith(".glb") else None
            if kind and not os.path.exists(os.path.join(root, f + ".import")):
                open(os.path.join(root, f + ".import"), "w", newline=chr(10)).write(kind)
    # (Godot must not look for pictures among the working files.)
    open(os.path.join(folder, ".tmp", ".gdignore"), "w").close()


def made_bark(kind, out):
    """Makes a bark picture that isn't downloaded ("made:<kind>" in bark.json, see barkgen.py), if it isn't there yet."""
    source = json.load(open(os.path.join(HERE, "bark.json"))).get(kind, "")
    path = os.path.join(out, "bark", f"{kind}.jpg")
    if source.startswith("made:") and not os.path.exists(path):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        barkgen.make(source[len("made:"):], path)


def preview(path, mesh, frame, sp, leaf_path, mean):
    """A lit picture of the tree at its real proportions, to judge its look without starting the game."""
    scene = bpy.context.scene
    for o in list(scene.collection.objects):
        bpy.data.objects.remove(o)
    o = bpy.data.objects.new("tree", mesh)
    o.scale = (frame.width, frame.width, frame.height)
    scene.collection.objects.link(o)
    saved = list(mesh.materials)
    made = []
    lin_mean = impostor.srgb_to_linear(mean)
    for slot, color, textured in (("pv_bark", sp["bark"]["color"], False), ("pv_leaf", sp["foliage"]["color"], True)):
        m = bpy.data.materials.new(slot)
        m.use_nodes = True
        m.surface_render_method = 'DITHERED'
        m.use_backface_culling = False
        nt = m.node_tree
        bsdf = nt.nodes["Principled BSDF"]
        bsdf.inputs["Roughness"].default_value = 0.8
        shade = nt.nodes.new("ShaderNodeVertexColor"); shade.layer_name = "Col"
        sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(shade.outputs["Color"], sep.inputs[0])
        mul = nt.nodes.new("ShaderNodeVectorMath"); mul.operation = 'SCALE'
        nt.links.new(sep.outputs[0], mul.inputs["Scale"])
        if textured:
            tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = bpy.data.images.load(leaf_path)
            rel = nt.nodes.new("ShaderNodeVectorMath"); rel.operation = 'MULTIPLY'
            rel.inputs[1].default_value = [color[k] / max(lin_mean[k], 1e-3) for k in range(3)]
            nt.links.new(tex.outputs["Color"], rel.inputs[0])
            nt.links.new(impostor.own_colors(nt, tex.outputs["Color"], rel.outputs[0], impostor.load_own(leaf_path)), mul.inputs[0])
            cut = nt.nodes.new("ShaderNodeMath"); cut.operation = 'GREATER_THAN'; cut.inputs[1].default_value = 0.5
            nt.links.new(tex.outputs["Alpha"], cut.inputs[0]); nt.links.new(cut.outputs[0], bsdf.inputs["Alpha"])
        else:
            mul.inputs[0].default_value = color
        nt.links.new(mul.outputs[0], bsdf.inputs["Base Color"])
        made.append(m)
    mesh.materials[0], mesh.materials[1] = made
    world = bpy.data.worlds.new("sky")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.7, 0.95, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.45
    scene.world = world
    sun = bpy.data.lights.new("sun", 'SUN'); sun.energy = 4.0; sun.angle = math.radians(2)
    so = bpy.data.objects.new("sun", sun); so.rotation_euler = (math.radians(50), 0, math.radians(35)); scene.collection.objects.link(so)
    cam = bpy.data.cameras.new("cam"); cam.lens = 50; cam.clip_end = 500
    co = bpy.data.objects.new("cam", cam)
    dist = frame.height * 2.1
    co.location = (dist * 0.25, -dist, frame.height * 0.35)
    scene.collection.objects.link(co)
    aim = bpy.data.objects.new("aim", None); aim.location = (0, 0, frame.height * 0.52); scene.collection.objects.link(aim)
    track = co.constraints.new('TRACK_TO'); track.target = aim; track.track_axis = 'TRACK_NEGATIVE_Z'; track.up_axis = 'UP_Y'
    scene.camera = co
    scene.render.resolution_x, scene.render.resolution_y = 900, 1100
    scene.render.film_transparent = False
    scene.eevee.taa_render_samples = 24
    scene.view_settings.view_transform = 'Standard'
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    scene.render.film_transparent = True
    mesh.materials[0], mesh.materials[1] = saved
    for x in (o, so, co, aim):
        bpy.data.objects.remove(x)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    ap.add_argument("--species-dir", default=os.path.join(HERE, "species", "trees-southeast"))
    ap.add_argument("--species", default="")
    ap.add_argument("--preview", default="")
    ap.add_argument("--no-impostors", action="store_true")
    ap.add_argument("--tmp", default="")
    args = ap.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    out = os.path.abspath(args.out)
    tmp = os.path.abspath(args.tmp) if args.tmp else os.path.join(out, ".tmp")
    os.makedirs(out, exist_ok=True)
    os.makedirs(tmp, exist_ok=True)
    if args.preview:
        os.makedirs(args.preview, exist_ok=True)
    only = [s for s in args.species.split(",") if s]

    # Species built in an earlier run stay in the list unless they're built again now.
    manifest_path = os.path.join(out, "trees.json")
    manifest = {"format": 1, "impostor": {"frames": impostor.FRAMES, "span": impostor.SPAN, "center": list(impostor.CENTER)}, "species": []}
    if only and os.path.exists(manifest_path):
        manifest["species"] = [s for s in json.load(open(manifest_path))["species"] if s["id"] not in only]

    for path in sorted(glob.glob(os.path.join(os.path.abspath(args.species_dir), "*.json"))):
        sp = json.load(open(path))
        if only and sp["id"] not in only:
            continue
        t0 = time.time()
        mean, cover = leaves.build_atlas(sp, out, tmp)
        print(f"{sp['id']}: leaf atlas, {cover:.0%} covered, average color {mean}")
        entry = {"id": sp["id"], "name": sp["name"], "kind": sp["kind"], "stands": sp.get("stands", False), "share": sp.get("share", 1.0),
                 "leafColor": sp["foliage"]["color"], "leafMean": mean, "barkColor": sp["bark"]["color"], "bark": sp["bark"]["texture"],
                 "barkTile": sp["bark"]["tile"], "variants": []}
        # (How tall the species grows, and whether it's the one for wet ground: for which species stands where.)
        if sp.get("maxHeight") or sp.get("tallest"):
            entry["maxHeight"] = sp.get("maxHeight") or sp["tallest"]
        if sp.get("wet"):
            entry["wet"] = True
        if sp.get("ranges"):
            entry["ranges"] = sp["ranges"]
        made_bark(sp["bark"]["texture"], out)
        leaf_path = os.path.join(out, f"{sp['id']}_leaf_c.png")
        leaves.new_scene(2048, 16)
        for k, variant in enumerate(sp["variants"]):
            vid = f"{sp['id']}-{k + 1}"
            frame, lod0, lod1 = treegen.build_variant(sp, variant["aspect"], variant["seed"])
            try:
                worst, share, levels, profile = treegen.check_envelope(lod0["leaves"][0], lod0["bark"][0], sp["kind"], TOLERANCE)
                treegen.check_envelope(lod1["leaves"][0], lod1["bark"][0], sp["kind"], TOLERANCE * 1.6)
            except ValueError as ex:
                raise SystemExit(f"{vid}: {ex}")
            m0, m1 = to_mesh("lod0", lod0), to_mesh("lod1", lod1)
            tris = [len(lod["bark"][4]) + len(lod["leaves"][4]) for lod in (lod0, lod1)]
            export(os.path.join(out, f"{vid}.glb"), {"lod0": m0, "lod1": m1})
            if args.preview:
                preview(os.path.join(args.preview, f"{vid}.png"), m0, frame, sp, leaf_path, mean)
                preview(os.path.join(args.preview, f"{vid}-lod1.png"), m1, frame, sp, leaf_path, mean)
            if not args.no_impostors:
                impostor.bake(m0, sp, mean, leaf_path, out, vid, tmp)
            entry["variants"].append({"id": vid, "aspect": variant["aspect"], "triangles": tris, "pokesOut": round(worst, 4),
                                      "fills": round(share, 3), "levels": levels, "profile": profile})
            print(f"{vid}: {tris[0]} and {tris[1]} triangles; pokes out {worst:+.3f}, fills {share:.0%}")
        manifest["species"].append(entry)
        print(f"{sp['id']} done in {time.time() - t0:.0f} s")
    manifest["species"].sort(key=lambda s: s["id"])
    # A list with a palm (any form but conifer and broadleaf) is format 2, which versions of the game from before palms
    # don't read (they'd draw a palm as a broadleaf); one without is still 1, which every version reads (TreeCatalog).
    manifest["format"] = 2 if any(s["kind"] not in ("conifer", "broadleaf") for s in manifest["species"]) else 1
    json.dump(manifest, open(manifest_path, "w"), indent=1)
    write_imports(out)
    print(f"Wrote {manifest_path}")


main()
