"""Clothes: cut from the shape of the body, sewn with room to spare, and draped by simulating the cloth."""
import math
import bpy, bmesh
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
from cloth import *

def shirt(fit, name, hem, sleeve, ease, flare, folds, neckline, belted, bottom=None):
    """A tunic or a dress: body and sleeves from one piece, and a skirt pulled from the hips."""
    o = only(fit.human, ["helper-tights"], name)
    top = fit.hip.z + 0.035
    cut(o, Vector((0, 0, top)), Vector((0, 0, -1)), lambda c: abs(c.x) < 0.30)
    # Hands and what is left of the arms beyond the cuff.
    for s in (1, -1):
        end = fit.elbow.lerp(fit.wrist, sleeve)
        way = (fit.wrist - fit.elbow).normalized()
        side = lambda v: Vector((v.x * s, v.y, v.z))
        cut(o, side(end), side(way), lambda c: c.x * s > 0.22)
    cut(o, Vector((0, fit.neck.y - 0.06, fit.neck.z + neckline)), Vector((0, -0.55, 1)).normalized(), lambda c: abs(c.x) < 0.16 and c.z > fit.shoulder.z - 0.03)
    largest(o)
    waist = fit.waist

    def room(c):
        arm = min(max((abs(c.x) - fit.shoulder.x) / 0.12, 0), 1)
        cuff = min(max((Vector((abs(c.x), c.y, c.z)) - fit.wrist).length / 0.07, 0), 1)
        close = max(1 - abs(c.z - waist) / 0.05, 0) if belted and abs(c.x) < 0.25 else 0
        high = min(max((c.z - fit.shoulder.z + 0.02) / 0.05, 0), 1) * (1 - arm)
        joint = 1 - 0.7 * math.exp(-((abs(c.x) - fit.shoulder.x - 0.02) / 0.06) ** 2) if c.z > fit.shoulder.z - 0.13 else 1
        return (ease + 0.008 * arm * cuff) * (1 - 0.75 * close) * (1 - 0.7 * high) * joint + 0.004
    skirt(o, top, hem, flare, max(3, int((top - hem) / 0.045)), folds)
    iron(o, 4, lambda c: abs(c.z - top) < 0.07 and abs(c.x) < 0.3)
    finer(o, 1)
    widen(o, room)
    finer(o, 1)

    def pin(c):
        if belted and abs(c.x) < 0.25 and abs(c.z - waist) < 0.018:
            return 1
        return 0.9 if c.z > fit.neck.z - 0.012 and abs(c.x) < 0.13 else 0
    drape(o, fit, pin)
    iron(o, 3)
    iron(o, 9, lambda c: c.z < top - 0.02 and abs(c.x) < 0.45)  # folds that are too deep would show what is behind them
    keep_out(o, fit, 0.004)
    return smooth(o)


def trousers(fit, low, ease):
    o = only(fit.human, ["helper-tights"], "trousers")
    cut(o, Vector((0, 0, fit.waist + 0.01)), Vector((0, 0, 1)), lambda c: True)
    cut(o, Vector((0, 0, low)), Vector((0, 0, -1)))
    # Arms hang lower than the waist.
    edit(o, lambda bm: bmesh.ops.delete(bm, geom=[v for v in bm.verts if abs(v.co.x) > 0.27], context="VERTS"))
    largest(o)
    finer(o, 1)
    top, bottom = fit.waist, low

    def room(c):
        end = min((c.z - bottom - 0.07) / 0.10, 1)
        return ease * min(max((top - c.z) / 0.15, 0), 1) * max(end, 0) + 0.0035
    widen(o, room)
    finer(o, 1)
    drape(o, fit, lambda c: 1 if c.z > top - 0.02 or c.z < bottom + 0.012 else 0, frames=35)
    keep_out(o, fit, 0.0035)
    return smooth(o)


def boots(fit, shoes, high):
    """Shoes with a leather shaft around the lower leg."""
    o = only(fit.human, ["helper-tights"], "shaft")
    cut(o, Vector((0, 0, high)), Vector((0, 0, 1)))
    cut(o, Vector((0, 0, fit.ankle.z - 0.005)), Vector((0, 0, -1)))
    edit(o, lambda bm: bmesh.ops.delete(bm, geom=[v for v in bm.verts if abs(v.co.x) > 0.30], context="VERTS"))
    finer(o, 2)

    def room(c):
        t = (c.z - fit.ankle.z) / (high - fit.ankle.z)
        crease = math.exp(-((t - 0.16) / 0.13) ** 2) * 0.0045 * math.sin(c.z * 190 + 3 * noise.noise(c * 14))
        return 0.0085 + 0.011 * max(t, 0) + crease + 0.004 * (t > 0.93)
    widen(o, room)
    return smooth(o)


def ring_band(source, fit, name, low, high, gap):
    """A belt: a strip of what is worn below it."""
    o = source.copy()
    o.data = source.data.copy()
    o.name = name
    bpy.context.collection.objects.link(o)
    cut(o, Vector((0, 0, high)), Vector((0, 0.05, 1)))
    cut(o, Vector((0, 0, low)), Vector((0, -0.05, -1)))
    edit(o, lambda bm: bmesh.ops.delete(bm, geom=[v for v in bm.verts if abs(v.co.x) > 0.26], context="VERTS"))
    largest(o)
    # Straight and tight: every point on a smooth oval around the waist.
    def change(bm):
        far = {}
        for v in bm.verts:
            a = round((math.atan2(v.co.y, v.co.x) + math.pi) / math.tau * 36) % 36
            far[a] = max(far.get(a, 0), math.hypot(v.co.x, v.co.y))
        for v in bm.verts:
            t = (math.atan2(v.co.y, v.co.x) + math.pi) / math.tau * 36
            i, f = int(t) % 36, t % 1
            near = [far.get((i + k) % 36, 0) for k in (-1, 0, 1, 2)]
            r = (near[1] * (1 - f) + near[2] * f) * 0.6 + sum(near) / 4 * 0.4 + gap
            k = r / max(math.hypot(v.co.x, v.co.y), 1e-6)
            v.co.x *= k
            v.co.y *= k
    edit(o, change)
    return smooth(o)


def apron(fit, source, hem):
    """Lies over the front of a dress."""
    o = source.copy()
    o.data = source.data.copy()
    o.name = "apron"
    bpy.context.collection.objects.link(o)
    cut(o, Vector((0, 0, fit.waist + 0.012)), Vector((0, 0, 1)))
    cut(o, Vector((0, 0, hem)), Vector((0, 0, -1)))
    for s in (1, -1):
        cut(o, Vector((0.125 * s, 0, fit.waist)), Vector((s, 0, 0.13)).normalized())
    cut(o, Vector((0, fit.hip.y - 0.02, 0)), Vector((0, 1, 0)))
    largest(o)
    widen(o, lambda c: 0.0065)
    return smooth(o)


def vest(fit, source, hem):
    o = source.copy()
    o.data = source.data.copy()
    o.name = "vest"
    bpy.context.collection.objects.link(o)
    cut(o, Vector((0, 0, hem)), Vector((0, 0, -1)))
    for s in (1, -1):
        cut(o, Vector(((fit.shoulder.x - 0.012) * s, 0, fit.shoulder.z)), Vector((s, 0, 0.16)).normalized())
        # Open in front, wider towards the neck.
        cut(o, Vector((0.012 * s, 0, fit.waist)), Vector((-s, 0, 0.20)).normalized(), lambda c: c.x * s > 0 and c.y < fit.shoulder.y)
    cut(o, Vector((0, fit.neck.y - 0.05, fit.neck.z - 0.012)), Vector((0, -0.6, 1)).normalized())
    widen(o, lambda c: 0.0075)
    return smooth(o)


def cape(fit, length):
    """Half a circle of cloth, held at the neck."""
    across, along = 64, 40
    neck = Vector((0, fit.neck.y + 0.004, fit.neck.z + 0.012))
    verts, faces = [], []
    for j in range(along + 1):
        for i in range(across + 1):
            # Out over the shoulders first, then down, with folds that grow towards the hem.
            a = (i / across - 0.5) * math.radians(160)
            s = length * j / along
            out = min(s, 0.15)
            fall = max(s - 0.15, 0)
            r = 0.080 + out * 0.94 + fall * 0.26 + 0.022 * min(fall / 0.4, 1) * math.sin(a * 13 + 0.6)
            verts.append(neck + Vector((math.sin(a) * r, math.cos(a) * r, -out * 0.34 - fall * 0.96)))
    for j in range(along):
        for i in range(across):
            k = j * (across + 1) + i
            faces.append((k, k + 1, k + across + 2, k + across + 1))
    mesh = bpy.data.meshes.new("cape")
    mesh.from_pydata(verts, [], faces)
    o = bpy.data.objects.new("cape", mesh)
    bpy.context.collection.objects.link(o)
    drape(o, fit, lambda c: 1 if (c - neck).xy.length < 0.100 else 0, frames=60, stiff=0.8)
    # Folds that fell into each other would show as dark slits.
    iron(o, 40, lambda c: c.z > neck.z - 0.45)
    iron(o, 7)
    keep_out(o, fit, 0.010)
    edit(o, lambda bm: bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]))
    finer(o, 1)
    return smooth(o)
