"""Beards: where they grow, and small cards with strands of hair that stand on the skin."""
import math, os, random
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree


class Chin:
    def __init__(self, fit, human):
        from tailor import only
        o = only(human, ["lips"], "lips")
        lips = [v.co for v in o.data.vertices]
        bpy.data.objects.remove(o)
        self.lips = Vector((0, min(p.y for p in lips), (min(p.z for p in lips) + max(p.z for p in lips)) / 2))
        self.wide = max(p.x for p in lips)
        bones = fit.rig.data.bones
        self.ear = bones["jaw"].head_local.y + 0.022
        self.size = (bones["eye.L"].head_local.z - self.lips.z) / 0.0725

    def grows(self, p):
        """From 0 to 1: how much beard there is at a place on the skin."""
        x, back, up = abs(p.x) / self.size, (p.y - self.lips.y) / (self.ear - self.lips.y), (p.z - self.lips.z) / self.size
        if back > 1.05: return 0
        top = np.interp(back, [0, 0.15, 0.4, 0.75, 1], [0.017, 0.013, 0.001, 0.016, 0.055])
        low = np.interp(back, [0, 0.3, 0.6, 1], [-0.050, -0.045, -0.032, -0.004])
        inside = min((top - up) / 0.007, (up - low) / 0.010, (1.05 - back) / 0.08)
        mouth = math.hypot(p.x / (self.wide * 1.02), up / 0.0125) if back < 0.35 else 9
        return float(np.clip(min(inside, (mouth - 1) / 0.25), 0, 1))


def strands(path):
    """Draws the picture on the cards: a dozen hairs, thinner towards the tip."""
    if os.path.exists(path): return
    size, rng = 256, np.random.default_rng(4)
    rgba = np.zeros((size, size, 4), np.float32)
    t = np.linspace(0, 1, size)[:, None]
    x = np.linspace(0, 1, size)[None, :]
    for _ in range(15):
        start, lean, bend, end, wide, shade = rng.uniform(0.1, 0.9), rng.uniform(-0.12, 0.12), rng.uniform(-0.1, 0.1), rng.uniform(0.6, 1), rng.uniform(0.012, 0.026), rng.uniform(0.35, 0.65)
        middle = start + lean * t + bend * t * t
        cover = np.clip(1.4 - np.abs(x - middle) / (wide * np.sqrt(np.clip(1 - t / end, 0, 1)) + 1e-4), 0, 1) * (t < end)
        rgba[..., :3] = np.where((cover > rgba[..., 3])[..., None], shade, rgba[..., :3])
        rgba[..., 3] = np.maximum(rgba[..., 3], cover)
    rgba[..., :3] = np.where(rgba[..., 3:] > 0, rgba[..., :3], 0.5)
    image = bpy.data.images.new("strands", size, size, alpha=True)
    image.pixels = rgba.ravel()
    image.filepath_raw, image.file_format = path, "PNG"
    image.save()


def grow(fit, chin, count, length):
    mesh = fit.body.data
    mesh.calc_loop_triangles()
    rng = random.Random(7)
    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], [p.vertices for p in mesh.polygons])
    places = []
    for t in mesh.loop_triangles:
        corners = [mesh.vertices[i] for i in t.vertices]
        if max(chin.grows(v.co) for v in corners) > 0.1: places.append((t.area, corners))
    chosen = rng.choices(places, [a for a, _ in places], k=count * 2)
    verts, faces, uvs = [], [], []
    for _, corners in chosen:
        a, b = sorted((rng.random(), rng.random()))
        share = (a, b - a, 1 - b)
        p, n = Vector(), Vector()
        for v, s in zip(corners, share): p, n = p + v.co * s, n + v.normal * s
        n.normalize()
        dense = chin.grows(p)
        if rng.random() > dense or tree.ray_cast(p + n * 0.0015, n, 0.03)[0] is not None: continue
        above = p.z > chin.lips.z and abs(p.x) < chin.wide * 1.2
        away = Vector((math.copysign(0.9, p.x + rng.uniform(-0.003, 0.003)), 0, -0.55)) if above else Vector((-p.x * 1.5, 0, -1))
        way = (n * 0.55 + away * 0.8 + Vector([rng.uniform(-0.22, 0.22) for _ in range(3)])).normalized()
        low = min(max((chin.lips.z - p.z) / 0.035, 0), 1) * max(1 - abs(p.x) / 0.07, 0)
        long = length * (0.42 + 0.58 * low) * rng.uniform(0.75, 1.2) * (0.62 if above else 1)
        side = way.cross(n).normalized() * 0.0055
        q = p - n * 0.001
        first = len(verts)
        for k in range(4):
            wide = side * (1 - 0.18 * k)
            verts += [q - wide, q + wide]
            uvs += [(0, k / 3), (1, k / 3)]
            q = q + way * long / 3
            way = (way + Vector((-p.x * 1.2, 0.05, -0.38))).normalized()
            if k: faces.append((first + 2 * k - 2, first + 2 * k - 1, first + 2 * k + 1, first + 2 * k))
        if len(verts) >= count * 8: break
    made = bpy.data.meshes.new("beard")
    made.from_pydata(verts, [], faces)
    layer = made.uv_layers.new(name="uv")
    for loop in made.loops: layer.data[loop.index].uv = uvs[loop.vertex_index]
    o = bpy.data.objects.new("beard", made)
    bpy.context.collection.objects.link(o)
    return o
