"""
Bark pictures made here rather than downloaded, for the barks no CC0 photo covers: in bark.json their value is
"made:<kind>" in place of an ambientCG id. Like the photos, only their light and dark count in the game (the bark shader
divides a picture by its own average), and the species gives the color.

    papery   paper birch: chalk white, with short dark lenticels across the trunk and a few black scars

The picture tiles both ways: its u runs round the trunk, its v up it.
"""
import bpy
import numpy as np


def _noise(rng, size, scale_u, scale_v):
    """Smooth noise that tiles: white noise filtered to features about scale_u x scale_v of the picture."""
    f = np.fft.rfft2(rng.normal(size=(size, size)))
    ky = np.fft.fftfreq(size)[:, None]
    kx = np.fft.rfftfreq(size)[None, :]
    f *= np.exp(-((kx * size * scale_u) ** 2 + (ky * size * scale_v) ** 2) / 2)
    n = np.fft.irfft2(f, s=(size, size))
    return (n - n.mean()) / max(n.std(), 1e-9)


def papery(rng, size=1024):
    """Rows are v (up the trunk), columns u (round it). Returns sRGB, (size, size, 3)."""
    light = 0.86 + 0.04 * _noise(rng, size, 0.02, 0.01) + 0.025 * _noise(rng, size, 0.004, 0.003)
    rgb = np.stack([light * 1.0, light * 0.985, light * 0.95], axis=2)
    # Where the outer layer has peeled: a warmer, pinker cream in wide bands round the trunk.
    peel = np.clip(_noise(rng, size, 0.05, 0.012) - 1.1, 0, 1)
    rgb = rgb * (1 - peel[..., None] * 0.25) + peel[..., None] * np.array([0.78, 0.62, 0.52]) * 0.25
    dark = np.zeros((size, size))
    vv, uu = np.mgrid[0:size, 0:size]
    # Lenticels: short dark dashes running round the trunk, thicker in the middle.
    for _ in range(int(size * 0.3)):
        cv, cu = rng.uniform(0, size, 2)
        half_len = rng.uniform(0.01, 0.05) * size
        half_h = rng.uniform(0.002, 0.005) * size
        depth = rng.uniform(0.35, 0.8)
        r0, r1 = int(cv - half_h * 2) - 1, int(cv + half_h * 2) + 2
        c0, c1 = int(cu - half_len) - 1, int(cu + half_len) + 2
        rows = np.arange(r0, r1) % size
        cols = np.arange(c0, c1) % size
        dv = (np.arange(r0, r1)[:, None] - cv) / half_h
        du = (np.arange(c0, c1)[None, :] - cu) / half_len
        mark = np.clip(1 - du * du - dv * dv * (1 - 0.6 * du * du), 0, 1) ** 0.5 * depth
        dark[np.ix_(rows, cols)] = np.maximum(dark[np.ix_(rows, cols)], mark)
    # Scars: a few rough black patches where branches were (wider than tall, ragged at the edge).
    scars = np.clip((_noise(rng, size, 0.12, 0.035) - 1.9) * 2.5, 0, 1)
    dark = np.maximum(dark, scars)
    ink = np.array([0.16, 0.14, 0.13])
    rgb = rgb * (1 - dark[..., None]) + ink * dark[..., None]
    return np.clip(rgb, 0, 1)


MAKERS = {"papery": papery}


def make(kind, path, seed=7):
    """Writes the picture for a made bark as a JPEG."""
    rgb = MAKERS[kind](np.random.default_rng(seed))
    h, w, _ = rgb.shape
    img = bpy.data.images.new("bark", w, h, alpha=False)
    img.colorspace_settings.name = 'sRGB'
    # (Blender's pixels are bottom row first; the picture tiles, so which way up doesn't matter.)
    img.pixels.foreach_set(np.concatenate([rgb, np.ones((h, w, 1))], axis=2).astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = 'JPEG'
    bpy.context.scene.render.image_settings.quality = 92
    img.save()
    bpy.data.images.remove(img)
