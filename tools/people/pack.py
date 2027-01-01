"""Writes a person to a .body file. The game reads it with BodyFile.cs. The format is described in docs/person-format.md."""
import json, math, re, struct, zlib
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

FINGERS = {"1": "Thumb", "2": "Index", "3": "Middle", "4": "Ring", "5": "Little"}
JAW = re.compile(r"^(jaw|special04|tongue|oris01|oris02|oris06\.|oris07)")


def joint_of(bone):
    """The joint of the game that a bone of the MPFB rig belongs to."""
    side = "Left" if bone.endswith(".L") else "Right" if bone.endswith(".R") else ""
    name = bone.split(".")[0]
    if name in ("root", "pelvis", "spine05"): return "Hips"
    if name in ("spine04", "spine03"): return "Spine"
    if name in ("spine02", "spine01", "breast"): return "Chest"
    if name.startswith("neck"): return "Neck"
    if name in ("clavicle", "shoulder01"): return side + "Collar"
    if name.startswith("upperarm"): return side + "Arm"
    if name.startswith("lowerarm"): return side + "Elbow"
    if name == "wrist" or name.startswith("metacarpal"): return side + "Hand"
    if name.startswith("finger"): return side + FINGERS[name[6]] + ("1" if name.endswith("-1") else "2")
    if name.startswith("upperleg"): return side + "Leg"
    if name.startswith("lowerleg"): return side + "Knee"
    if name == "foot": return side + "Foot"
    if name.startswith("toe"): return side + "Toes"
    if name == "eye": return side + "Eye"
    if name == "orbicularis03": return "Lids"
    if JAW.match(bone): return "Jaw"
    return "Head"


HEADS = {"Hips": "spine05", "Spine": "spine04", "Chest": "spine02", "Neck": "neck01", "Head": "head", "Jaw": "jaw", "Lids": "eye.L"}
for s, e in (("Left", ".L"), ("Right", ".R")):
    HEADS |= {s + "Collar": "clavicle" + e, s + "Arm": "upperarm01" + e, s + "Elbow": "lowerarm01" + e, s + "Hand": "wrist" + e, s + "Eye": "eye" + e,
              s + "Leg": "upperleg01" + e, s + "Knee": "lowerleg01" + e, s + "Foot": "foot" + e, s + "Toes": "toe2-1" + e}
    for n, finger in FINGERS.items():
        HEADS |= {s + finger + "1": f"finger{n}-1{e}", s + finger + "2": f"finger{n}-2{e}"}


def turned(p):
    """From Blender, where up is Z and people look along -Y, to the game, where up is Y and they look along Z."""
    return (p[0], p[2], -p[1])


def smoothstep(a, b, v):
    t = min(max((v - a) / (b - a), 0), 1)
    return t * t * (3 - 2 * t)


class Packer:
    def __init__(self, fit, scale):
        self.fit, self.scale, self.parts, self.blob = fit, scale, [], bytearray()
        self.joints = {j: Vector(fit.rig.data.bones[b].head_local) for j, b in HEADS.items()}
        self.joints["Lids"].x = 0
        back = fit.neck + Vector((0, 0.09, -0.06))
        self.joints |= {"Cape": back, "CapeMiddle": back + Vector((0, 0.05, -0.30)), "CapeHem": back + Vector((0, 0.08, -0.60))}
        self.names = list(self.joints)
        self.index = {n: i for i, n in enumerate(self.names)}
        self.around = None
        self.near = KDTree(len(fit.body.data.vertices))
        for v in fit.body.data.vertices: self.near.insert(v.co, v.index)
        self.near.balance()

    def shade(self, things):
        """Everything that keeps light from the sky away from everything else."""
        verts, faces = [], []
        for o in things:
            first = len(verts)
            verts += [v.co.copy() for v in o.data.vertices]
            faces += [[first + i for i in p.vertices] for p in o.data.polygons]
        self.around = BVHTree.FromPolygons(verts, faces)
        ways = []
        for i in range(28):
            y = 1 - 2 * (i + 0.5) / 28
            r, a = math.sqrt(1 - y * y), i * 2.39996
            ways.append(Vector((r * math.cos(a), r * math.sin(a), y)))
        self.ways = ways

    def open(self, p, n):
        free = total = 0
        start = p + n * 0.003
        for way in self.ways:
            d = way.dot(n)
            if d < 0.1: continue
            total += d
            hit = self.around.ray_cast(start, way, 0.35)[3]
            free += d if hit is None else d * min(hit / 0.35, 1) ** 0.7
        return free / total if total else 1

    def weights(self, o, kind):
        """Up to three joints for every point."""
        names = {g.index: joint_of(g.name) for g in (self.fit.body if kind == "near" else o).vertex_groups if g.name in self.fit.rig.data.bones}
        hip, knee, f = self.fit.hip.z, self.fit.knee.z, self.fit
        result = []
        for v in o.data.vertices:
            w, p = {}, v.co
            if kind == "near":
                close = self.fit.body.data.vertices[self.near.find(p)[1]]
                for g in close.groups:
                    if g.group in names: w[names[g.group]] = w.get(names[g.group], 0) + g.weight
            elif kind in ("chest", "hips", "head"): w = {kind.capitalize(): 1}
            elif kind == "back": w = {"Cape": 1}  # hangs there and swings
            elif kind == "cape":
                top, middle, hem = (self.joints[n].z for n in ("Cape", "CapeMiddle", "CapeHem"))
                if p.z > top:
                    side = ("Left" if p.x > 0 else "Right") + "Collar"
                    share = smoothstep(0.04, 0.12, abs(p.x)) * 0.6
                    w = {"Chest": 1 - share, side: share}
                else:
                    a, b, c = smoothstep(top, top - 0.10, p.z), smoothstep(middle + 0.05, middle - 0.12, p.z), smoothstep(hem + 0.05, hem - 0.15, p.z)
                    w = {"Chest": 1 - a, "Cape": a * (1 - b), "CapeMiddle": b * (1 - c), "CapeHem": c}
            elif kind == "skirt" and p.z < hip + 0.03 and not any(names.get(g.group, "").endswith(("Hand", "Elbow")) and g.weight > 0.2 for g in v.groups):
                legs, left = smoothstep(hip + 0.03, hip - 0.16, p.z) * 0.94, smoothstep(-0.075, 0.075, p.x)
                low = "Knee" if p.z < knee else "Leg"
                w = {"Hips": 1 - legs, "Left" + low: legs * left, "Right" + low: legs * (1 - left)}
            else:
                for g in v.groups:
                    if g.group in names:
                        w[names[g.group]] = w.get(names[g.group], 0) + g.weight
                if kind == "waist": w = {n: x for n, x in w.items() if n in ("Hips", "Spine", "Chest")}
            best = sorted(((x, n) for n, x in w.items() if x > 0.001), reverse=True)[:3] or [(1, "Hips")]
            total = sum(x for x, _ in best)
            best = [(x / total, self.index[n]) for x, n in best] + [(0, 0)] * 3
            result.append((best[0][1], best[1][1], best[2][1], best[1][0], best[2][0]))
        return result

    def add(self, name, kind, o, color, rough=0.9, picture=None, weights=None, levels=(1, 0.35, 0.1), paint=None):
        """Paint gives two numbers from 0 to 1 for a place on the skin: how red and how dark."""
        smallest = 60
        made = []
        for share in levels:
            c = o.copy()
            c.data = o.data.copy()
            bpy.context.collection.objects.link(c)
            if share < 1 and len(c.data.polygons) * share > smallest:
                m = c.modifiers.new("less", "DECIMATE")
                m.ratio = share
                done = bpy.data.meshes.new_from_object(c.evaluated_get(bpy.context.evaluated_depsgraph_get()))
                c.modifiers.clear()
                c.data = done
            made.append(self.level(c, weights, paint, picture is not None))
            bpy.data.objects.remove(c)
        self.parts.append(dict(name=name, kind=kind, color=color, rough=rough, picture=picture, levels=made))

    def level(self, o, kind, paint, pictured):
        mesh = o.data
        mesh.calc_loop_triangles()
        w = self.weights(o, kind)
        uv = mesh.uv_layers.active.data if pictured and mesh.uv_layers.active else None
        opened = [self.open(v.co, v.normal) for v in mesh.vertices]
        painted = [paint(v.co) if paint else (0, 0) for v in mesh.vertices]
        known, corners, indices = {}, [], []
        for t in mesh.loop_triangles:
            for loop in t.loops:
                i = mesh.loops[loop].vertex_index
                place = (round(uv[loop].uv[0], 5), round(1 - uv[loop].uv[1], 5)) if uv else (0, 0)
                key = (i, place)
                if key not in known:
                    known[key] = len(corners)
                    corners.append(key)
                indices.append(known[key])
        byte = lambda x: int(round(min(max(x, 0), 1) * 255))
        out = bytearray()
        for i, place in corners:
            v = mesh.vertices[i]
            p, n = turned(v.co * self.scale), turned(v.normal)
            a, b, c, wb, wc = w[i]
            out += struct.pack("<6f8B2f", *p, *n, a, b, c, byte(wb), byte(wc), byte(painted[i][0]), byte(painted[i][1]), byte(opened[i]), *place)
        at = len(self.blob)
        self.blob += out + struct.pack(f"<{len(indices)}I", *indices)
        return dict(at=at, vertices=len(corners), indices=len(indices))

    def save(self, path, name):
        head = json.dumps(dict(name=name, joints=[dict(name=n, at=[round(x * self.scale, 5) for x in turned(self.joints[n])]) for n in self.names], parts=self.parts),
                          separators=(",", ":")).encode()
        packed = zlib.compress(struct.pack("<I", len(head)) + head + self.blob, 9)
        with open(path, "wb") as f:
            f.write(b"BODY" + struct.pack("<I", 2) + packed)
        return len(packed) + 8
