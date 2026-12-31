"""Leather and metal worn over the clothes: straps, bracers, a shoulder guard, a sword on the back, a pouch."""
import math
import bpy, bmesh
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
from cloth import *


def copy(source, name):
    o = source.copy()
    o.data = source.data.copy()
    o.name = name
    bpy.context.collection.objects.link(o)
    return o


def slab(source, name, middle, normal, width, where):
    """The part of a garment between two parallel planes."""
    o = copy(source, name)
    edit(o, lambda bm: bmesh.ops.delete(bm, geom=[v for v in bm.verts if not where(v.co)], context="VERTS"))
    cut(o, middle + normal * width / 2, normal)
    cut(o, middle - normal * width / 2, -normal)
    return o


def strap(fit, source):
    """From the right shoulder across the chest to the left hip, and up again over the back."""
    top, low = Vector((-0.085, 0, fit.shoulder.z + 0.05)), Vector((0.165, 0, fit.waist + 0.035))
    way = (low - top).normalized()
    normal = Vector((-way.z, 0, way.x))
    o = slab(source, "strap", top, normal, 0.044, lambda c: abs(c.x) < fit.shoulder.x + 0.015 and c.z > fit.waist - 0.08)
    largest(o)
    iron(o, 14)
    widen(o, lambda c: 0.0065)
    return rim(smooth(o), 0.0045)


def bracers(fit, source):
    """Stiff leather around the lower arms, laced on the inside."""
    made = []
    for s in (1, -1):
        a, b = (Vector((v.x * s, v.y, v.z)) for v in (fit.elbow, fit.wrist))
        way = (b - a).normalized()
        long = (b - a).length
        o = copy(source, "bracer")
        edit(o, lambda bm: bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.x * s < 0.24], context="VERTS"))
        cut(o, a + way * long * 0.90, way)
        cut(o, a + way * long * 0.36, -way)
        largest(o)
        # Tight around the arm itself, whatever the sleeve does.
        arm = [(v.co - a) for v in fit.body.data.vertices if v.co.x * s > 0.24]
        reach = [0.0] * 12
        for p in arm:
            t = p.dot(way) / long
            if 0.3 < t < 1.0: reach[int(t * 12)] = max(reach[int(t * 12)], (p - way * p.dot(way)).length)
        full = [max(r, 0.030) for r in reach]

        def change(bm):
            for v in bm.verts:
                t = min(max((v.co - a).dot(way) / long, 0), 1)
                foot = a + way * t * long
                k = min(max(t * 12 - 0.5, 4), 9.99)
                i = int(k)
                r = full[i] * (1 - k + i) + full[i + 1] * (k - i) + 0.0075
                edge = min(abs(t - 0.36), abs(t - 0.90)) * long
                r += 0.0035 * max(1 - edge / 0.010, 0)
                v.co = foot + (v.co - foot).normalized() * r
        edit(o, change)
        made.append(rim(smooth(o), 0.004))
    return joined(made, "bracers")


def guard(fit, source):
    """Three plates of leather that overlap on the left shoulder."""
    made = []
    a, b = fit.shoulder, fit.elbow
    way = (b - a).normalized()
    up = (Vector((0, 0, 1)) - way * way.z).normalized()
    for k, (start, end) in enumerate(((-0.055, 0.030), (0.012, 0.075), (0.055, 0.118))):
        o = slab(source, "plate", a + way * (start + end) / 2, way, end - start, lambda c: c.x > 0.08 and (c - a).dot(up) > -0.035)
        cut(o, a + up * (-0.005 - 0.010 * k), -up)
        largest(o)
        iron(o, 10)
        widen(o, lambda c: 0.011 + 0.009 * min(max(((c - a).dot(way) - start) / (end - start), 0), 1) - 0.002 * k)
        made.append(rim(smooth(o), 0.005))
    return joined(made, "guard")


def joined(things, name):
    """One object from several, with everybody's weights."""
    bpy.ops.object.select_all(action="DESELECT")
    for o in things: o.select_set(True)
    bpy.context.view_layer.objects.active = things[0]
    bpy.ops.object.join()
    things[0].name = name
    return things[0]


def solid(name, build):
    bm = bmesh.new()
    build(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    o = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(o)
    return smooth(o)


def loft(bm, frame, rings, sides=14, power=2.0):
    """A closed shape through ovals: (along, half width, half thickness). The frame's Z is the way along."""
    before = None
    for along, wide, thick in rings:
        ring = []
        for i in range(sides):
            c, s = math.cos(math.tau * i / sides), math.sin(math.tau * i / sides)
            bend = (abs(c) ** power + abs(s) ** power) ** (-1 / power)
            ring.append(bm.verts.new(frame @ Vector((c * bend * wide, s * bend * thick, along))))
        if before:
            for i in range(sides): bm.faces.new((before[i], before[(i + 1) % sides], ring[(i + 1) % sides], ring[i]))
        else: bm.faces.new(ring)
        before = ring
    bm.faces.new(before)


def sword(fit, source):
    """In its scabbard on the back, with the handle over the right shoulder. Steep enough that elbows pass the tip."""
    top, low = Vector((-0.108, 0, fit.shoulder.z + 0.045)), Vector((0.030, 0, fit.waist + 0.01))
    bm = bmesh.new()
    bm.from_mesh(source.data)
    tree = BVHTree.FromBMesh(bm)
    bm.free()

    def back(p):
        hits = [tree.ray_cast(Vector((p.x + dx, 1, p.z)), Vector((0, -1, 0)))[0] for dx in (-0.02, 0, 0.02)]
        return max((h.y for h in hits if h), default=0)
    way = low - top
    behind = max(back(top + way * t) for t in (0.15, 0.3, 0.45, 0.6, 0.75, 0.9)) + 0.026
    top.y, low.y = behind - 0.004, behind + 0.004
    down = (low - top).normalized()
    side = Vector((0, 1, 0)).cross(down).normalized()
    flat = down.cross(side).normalized()
    frame = Matrix((( *(side[0], flat[0], down[0]), top.x), (*(side[1], flat[1], down[1]), top.y), (*(side[2], flat[2], down[2]), top.z), (0, 0, 0, 1)))

    def leather(bm):
        loft(bm, frame, [(0.0, 0.029, 0.0125), (0.35, 0.027, 0.0118), (0.60, 0.022, 0.0105), (0.70, 0.012, 0.007)], power=1.7)
        # The grip, wound with a cord.
        loft(bm, frame, [(-0.030 - 0.0033 * i, 0.0135 + 0.0014 * (i % 2) + 0.002 * math.sin(math.pi * i / 40), 0.0110 + 0.0014 * (i % 2)) for i in range(41)])

    def metal(bm):
        for low, high, wide in ((-0.004, 0.045, 0.031), (0.235, 0.255, 0.030), (0.615, 0.715, 0.0235)):
            shrink = 0.62 if low > 0.6 else 1
            loft(bm, frame, [(low, wide, 0.0145), (low + 0.004, wide + 0.0015, 0.0155), (high - 0.004, (wide + 0.0015) * shrink, 0.0155 * shrink), (high, wide * shrink * 0.6, 0.0145 * shrink * 0.6)], power=1.8)
        across = frame @ Matrix.Translation((0, 0, -0.018)) @ Matrix.Rotation(math.pi / 2, 4, "Y")
        loft(bm, across, [(-0.082, 0.006, 0.006), (-0.074, 0.0125, 0.0105), (-0.064, 0.009, 0.0085), (-0.03, 0.0095, 0.009), (0, 0.0135, 0.0135), (0.03, 0.0095, 0.009), (0.064, 0.009, 0.0085), (0.074, 0.0125, 0.0105), (0.082, 0.006, 0.006)], 10)
        loft(bm, frame, [(-0.160 - 0.021 + 0.021 * math.cos(a), max(0.021 * math.sin(a), 0.002), max(0.016 * math.sin(a), 0.002)) for a in (math.pi * i / 8 for i in range(9))], 12)
    return solid("scabbard", leather), solid("hilt", metal)


def belongings(fit, belt):
    """A buckle in front and a pouch at the right hip."""
    bm = bmesh.new()
    bm.from_mesh(belt.data)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    front = tree.ray_cast(Vector((0, -1, fit.waist)), Vector((0, 1, 0)))[0]
    way = Vector((-0.80, -0.60, 0)).normalized()
    hip = tree.ray_cast(way + Vector((0, 0, fit.waist)), -way)[0]

    def buckle(bm):
        # A ring with rounded corners, and the pin.
        n, m = 20, 6
        rows = []
        for i in range(n):
            a = math.tau * i / n
            c, s = math.cos(a), math.sin(a)
            r = (abs(c) ** 4 + abs(s) ** 4) ** -0.25
            middle, out = Vector((c * r * 0.026, 0, s * r * 0.023)), Vector((c, 0, s))
            rows.append([bm.verts.new(front + Vector((0, -0.003, 0)) + middle + (out * math.cos(b) + Vector((0, -1, 0)) * math.sin(b)) * 0.0042) for b in (math.tau * k / m for k in range(m))])
        for i in range(n):
            for k in range(m): bm.faces.new((rows[i][k], rows[(i + 1) % n][k], rows[(i + 1) % n][(k + 1) % m], rows[i][(k + 1) % m]))
        pin = Matrix.Translation(front + Vector((0, -0.007, 0))) @ Matrix.Rotation(math.pi / 2, 4, "Y")
        loft(bm, pin, [(-0.024, 0.003, 0.003), (0.027, 0.002, 0.002)], 6)

    side = Vector((0, 0, 1)).cross(way)
    hang = Matrix(((side.x, way.x, 0, hip.x), (side.y, way.y, 0, hip.y), (0, 0, 1, hip.z), (0, 0, 0, 1)))

    def pouch(bm):
        loft(bm, hang @ Matrix.Translation((0, 0.023, 0)), [(-0.118, 0.030, 0.010), (-0.112, 0.046, 0.021), (-0.080, 0.052, 0.026), (-0.030, 0.049, 0.023), (0.004, 0.044, 0.016), (0.014, 0.036, 0.008)], 20, 3.2)
        # The flap over it.
        loft(bm, hang @ Matrix.Translation((0, 0.027, 0)), [(-0.066, 0.016, 0.0245), (-0.056, 0.044, 0.0255), (-0.028, 0.0535, 0.0255), (0.006, 0.048, 0.019), (0.019, 0.038, 0.008)], 20, 3.2)
    return solid("buckle", buckle), solid("pouch", pouch)


def under(o, tops):
    """Pulls cloth in where something lies over it."""
    for top in tops:
        bm = bmesh.new()
        bm.from_mesh(top.data)
        tree = BVHTree.FromBMesh(bm)
        bm.free()
        for v in o.data.vertices:
            near, normal, _, far = tree.find_nearest(v.co, 0.022)
            if near is not None and v.normal.dot(normal) > 0.35 and (v.co - near).dot(normal) > -0.006: v.co = near - normal * 0.006
    o.data.update()


def edges(o):
    """How close a place is to a hem, a cuff or the neckline: 1 at the edge, 0 from 7 cm on."""
    ends = border(o)
    tree = KDTree(len(ends))
    for i, c in enumerate(ends): tree.insert(c, i)
    tree.balance()
    return lambda p: max(1 - tree.find(p)[2] / 0.07, 0)


def border(o):
    bm = bmesh.new()
    bm.from_mesh(o.data)
    found = [e.verts[0].co.lerp(e.verts[1].co, t) for e in bm.edges if e.is_boundary for t in (0, 0.5)]
    bm.free()
    return found
