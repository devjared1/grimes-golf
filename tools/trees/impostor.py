"""
Impostors: a tree seen from 64 directions over the upper hemisphere, baked into an 8 x 8 atlas that the game draws on
one card beyond the range of the modeled tree.

The directions are laid out as a hemi-octahedron (frame (i, j) looks from decode((i + 0.5) / 8, (j + 0.5) / 8), see
below and ImpostorGlsl in TreeModels.cs, which must agree). All 64 are baked in one render: 64 copies of the unit mesh,
each turned so the one orthographic camera sees it from its frame's direction, standing in a grid.

  <variant>_imp_c.png   color (the leaf texture, the species' color and the baked shade) with alpha
  <variant>_imp_n.png   normals in the unit mesh's own axes (Y up), so the game can light the card like the tree
"""
import math

import bpy
import numpy as np
from mathutils import Matrix, Vector

import leaves

FRAMES = 8
SPAN = 1.36         # each frame shows this much of the unit mesh's space, centered on CENTER
CENTER = (0.0, 0.5, 0.0)


def decode(u, v):
    """The direction (game axes, Y up) a point of the hemi-octahedral square stands for."""
    ex, ey = 2 * u - 1, 2 * v - 1
    tx, tz = (ex + ey) / 2, (ex - ey) / 2
    d = np.array([tx, 1 - abs(tx) - abs(tz), tz])
    return d / np.linalg.norm(d)


def basis(d):
    """A frame's right and up, looking back along d."""
    r = np.cross([0.0, 1.0, 0.0], d)
    r /= np.linalg.norm(r)
    return r, np.cross(d, r)


def _blender(v):
    return Vector((v[0], -v[2], v[1]))


def own_colors(nt, tex_color, rel, own):
    """
    The leaf picture's color in a material: `rel` (the species' green, varied by the picture) where the leaf normal
    texture `own` (an image) has alpha 1, and the picture's own color (moss, dead fronds) where it has 0. As the game's
    leaf shader does (ModelTrees). Returns the socket to use.
    """
    if own is None:
        return rel
    n = nt.nodes.new("ShaderNodeTexImage")
    n.image = own
    diff = nt.nodes.new("ShaderNodeVectorMath"); diff.operation = 'SUBTRACT'
    nt.links.new(rel, diff.inputs[0]); nt.links.new(tex_color, diff.inputs[1])
    scale = nt.nodes.new("ShaderNodeVectorMath"); scale.operation = 'SCALE'
    nt.links.new(diff.outputs[0], scale.inputs[0]); nt.links.new(n.outputs["Alpha"], scale.inputs["Scale"])
    add = nt.nodes.new("ShaderNodeVectorMath"); add.operation = 'ADD'
    nt.links.new(tex_color, add.inputs[0]); nt.links.new(scale.outputs[0], add.inputs[1])
    return add.outputs[0]


def load_own(leaf_texture_path):
    """The leaf normal texture beside a leaf color texture, whose alpha says where the picture keeps its own colors."""
    img = bpy.data.images.load(leaf_texture_path.replace("_leaf_c.png", "_leaf_n.png"))
    img.colorspace_settings.name = 'Non-Color'
    img.alpha_mode = 'STRAIGHT'
    return img


def _emit(name, kind, texture=None, mean=None, color=None, own=None):
    """An unlit material: the tree's own color, or its normal, with the leaf texture's cut-out."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.surface_render_method = 'DITHERED'
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    if kind == "normal":
        geo = nt.nodes.new("ShaderNodeNewGeometry")
        tr = nt.nodes.new("ShaderNodeVectorTransform")
        tr.vector_type, tr.convert_from, tr.convert_to = 'NORMAL', 'WORLD', 'OBJECT'
        nt.links.new(geo.outputs["Normal"], tr.inputs[0])
        # Cards are lit the same from both sides, so a card seen from behind keeps its front's normal.
        sign = nt.nodes.new("ShaderNodeMath")
        sign.operation = 'MULTIPLY_ADD'
        sign.inputs[1].default_value, sign.inputs[2].default_value = -2.0, 1.0
        nt.links.new(geo.outputs["Backfacing"], sign.inputs[0])
        flip = nt.nodes.new("ShaderNodeVectorMath")
        flip.operation = 'SCALE'
        nt.links.new(tr.outputs[0], flip.inputs[0])
        nt.links.new(sign.outputs[0], flip.inputs["Scale"])
        pack = nt.nodes.new("ShaderNodeVectorMath")
        pack.operation = 'MULTIPLY_ADD'
        pack.inputs[1].default_value = (0.5, 0.5, 0.5)
        pack.inputs[2].default_value = (0.5, 0.5, 0.5)
        nt.links.new(flip.outputs[0], pack.inputs[0])
        nt.links.new(pack.outputs[0], em.inputs["Color"])
    else:
        shade = nt.nodes.new("ShaderNodeVertexColor")
        shade.layer_name = "Col"
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(shade.outputs["Color"], sep.inputs[0])
        mul = nt.nodes.new("ShaderNodeVectorMath")
        mul.operation = 'SCALE'
        nt.links.new(sep.outputs[0], mul.inputs["Scale"])
        if texture is None:
            mul.inputs[0].default_value = color
        else:
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = texture
            rel = nt.nodes.new("ShaderNodeVectorMath")
            rel.operation = 'MULTIPLY'
            rel.inputs[1].default_value = [color[k] / max(mean[k], 1e-3) for k in range(3)]
            nt.links.new(tex.outputs["Color"], rel.inputs[0])
            nt.links.new(own_colors(nt, tex.outputs["Color"], rel.outputs[0], own), mul.inputs[0])
        nt.links.new(mul.outputs[0], em.inputs["Color"])
    if texture is not None:
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = texture
        cut = nt.nodes.new("ShaderNodeMath")
        cut.operation = 'GREATER_THAN'
        cut.inputs[1].default_value = 0.5
        nt.links.new(tex.outputs["Alpha"], cut.inputs[0])
        clear = nt.nodes.new("ShaderNodeBsdfTransparent")
        mix = nt.nodes.new("ShaderNodeMixShader")
        nt.links.new(cut.outputs[0], mix.inputs[0])
        nt.links.new(clear.outputs[0], mix.inputs[1])
        nt.links.new(em.outputs[0], mix.inputs[2])
        nt.links.new(mix.outputs[0], out.inputs["Surface"])
    else:
        nt.links.new(em.outputs[0], out.inputs["Surface"])
    return m


def srgb_to_linear(c):
    c = np.asarray(c, dtype=float)
    return np.where(c <= 0.04045, c / 12.92, np.power((c + 0.055) / 1.055, 2.4))


def bake(mesh, sp, leaf_mean_srgb, leaf_texture_path, out_dir, variant_id, tmp, resolution=2048):
    """Bakes one variant's impostor atlases from its unit mesh (`mesh`: a Blender mesh with bark and leaves slots)."""
    scene = bpy.context.scene
    for o in list(scene.collection.objects):
        bpy.data.objects.remove(o)
    scene.render.resolution_x = scene.render.resolution_y = resolution
    scene.eevee.taa_render_samples = 16
    world = bpy.data.worlds.new("black")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[1].default_value = 0
    scene.world = world

    texture = bpy.data.images.load(leaf_texture_path)
    mean = srgb_to_linear(leaf_mean_srgb)
    c = _blender(CENTER)
    for j in range(FRAMES):
        for i in range(FRAMES):
            d = decode((i + 0.5) / FRAMES, (j + 0.5) / FRAMES)
            r, u = basis(d)
            source = Matrix((_blender(r), _blender(u), _blender(d))).transposed()      # columns: the frame's axes
            target = Matrix(((1, 0, 0), (0, 0, 1), (0, -1, 0))).transposed()           # columns: image right, image up, towards the camera
            q = target @ source.transposed()
            at = Vector(((i + 0.5) * SPAN, 0, (FRAMES - 1 - j + 0.5) * SPAN))
            o = bpy.data.objects.new(f"f{i}_{j}", mesh)
            o.matrix_world = Matrix.Translation(at) @ q.to_4x4() @ Matrix.Translation(-c)
            scene.collection.objects.link(o)
    cam = bpy.data.cameras.new("cam")
    cam.type = 'ORTHO'
    cam.ortho_scale = FRAMES * SPAN
    cam.clip_end = 100
    cam_obj = bpy.data.objects.new("cam", cam)
    cam_obj.location = (FRAMES * SPAN / 2, -20, FRAMES * SPAN / 2)
    cam_obj.rotation_euler = (math.pi / 2, 0, 0)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    # (Assigned into the slots: clearing them would put every face back on slot 0.)
    saved = list(mesh.materials)
    mesh.materials[0] = _emit("bark_c", "color", color=sp["bark"]["color"])
    mesh.materials[1] = _emit("leaf_c", "color", texture, mean, sp["foliage"]["color"], own=load_own(leaf_texture_path))
    color = leaves.render(scene, f"{tmp}/{variant_id}_imp_c.png", raw=False)
    mesh.materials[0] = _emit("bark_n", "normal")
    mesh.materials[1] = _emit("leaf_n", "normal", texture)
    normal = leaves.render(scene, f"{tmp}/{variant_id}_imp_n.png", raw=True)
    mesh.materials[0], mesh.materials[1] = saved

    leaves.save_png(f"{out_dir}/{variant_id}_imp_c.png", leaves.bleed(color))
    # Blender's axes to the game's (Y up), and straight up where there's no tree.
    n = normal[..., :3] * 2 - 1
    n = np.stack([n[..., 0], n[..., 2], -n[..., 1]], axis=2)
    n = np.where(normal[..., 3:4] > 0.05, n, np.array([0.0, 1.0, 0.0]))
    # (Half the size: shading needs less detail than the outline does.)
    n = n.reshape(resolution // 2, 2, resolution // 2, 2, 3).mean(axis=(1, 3))
    n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-6)
    leaves.save_png(f"{out_dir}/{variant_id}_imp_n.png", np.concatenate([n * 0.5 + 0.5, np.ones_like(n[..., :1])], axis=2))
    for o in [o for o in scene.collection.objects if o.name.startswith("f")] + [cam_obj]:
        bpy.data.objects.remove(o)
    return float((color[..., 3] > 0.5).mean())
