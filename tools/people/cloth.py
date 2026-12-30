"""Working with cloth: measuring somebody, cutting, draping, ironing, and keeping cloth outside the body."""
import math
import bpy, bmesh
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree


class Fit:
    """Measurements of somebody who stands with arms half raised."""
    def __init__(self, human, rig):
        self.human, self.rig = human, rig
        b = {n: Vector(rig.data.bones[n].head_local) for n in rig.data.bones.keys()}
        self.neck, self.hip, self.knee, self.ankle = b["neck01"], b["upperleg01.L"], b["lowerleg01.L"], b["foot.L"]
        self.shoulder, self.elbow, self.wrist = b["upperarm01.L"], b["lowerarm01.L"], b["wrist.L"]
        self.waist = b["spine03"].z * 0.65 + b["spine02"].z * 0.35
        self.head = b["head"]
        self.body = only(human, ["body"], "bodyonly")
        self.layers = [self.body]  # what the next garment lies on

    def surface(self):
        """The outside of everything worn so far."""
        bm = bmesh.new()
        for o in self.layers:
            bm.from_mesh(o.data)
        tree = BVHTree.FromBMesh(bm)
        bm.free()
        return tree


def only(source, groups, name):
    """A copy with just the faces that belong to some vertex groups. Weights come along."""
    o = source.copy()
    o.data = source.data.copy()
    o.name = name
    o.modifiers.clear()
    bpy.context.collection.objects.link(o)
    wanted = {o.vertex_groups[g].index for g in groups}
    keep = {v.index for v in o.data.vertices if any(g.group in wanted for g in v.groups)}
    edit(o, lambda bm: bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index not in keep], context="VERTS"))
    if name != "bodyonly" and name != "skin":  # sews the seams of the pattern
        edit(o, lambda bm: bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.0004))
    return o


def edit(o, change):
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.verts.ensure_lookup_table()
    change(bm)
    bm.normal_update()
    bm.to_mesh(o.data)
    bm.free()
    o.data.update()
    return o


def cut(o, point, normal, where=lambda c: True):
    """Cuts away everything on the side the normal points to."""
    def change(bm):
        geom = [g for g in [*bm.verts, *bm.edges, *bm.faces] if where(g.co if isinstance(g, bmesh.types.BMVert) else center(g))]
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=point, plane_no=normal, clear_outer=True, dist=1e-5)
    return edit(o, change)


def center(g):
    return sum((v.co for v in g.verts), Vector()) / len(g.verts)


def largest(o):
    """Keeps the largest connected piece."""
    def change(bm):
        left, best = set(bm.verts), []
        while left:
            stack, piece = [left.pop()], []
            while stack:
                v = stack.pop()
                piece.append(v)
                for e in v.link_edges:
                    w = e.other_vert(v)
                    if w in left:
                        left.remove(w)
                        stack.append(w)
            best = max(best, piece, key=len)
        keep = set(best)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v not in keep], context="VERTS")
    return edit(o, change)


def ring(bm, test):
    return [e for e in bm.edges if e.is_boundary and test((e.verts[0].co + e.verts[1].co) / 2)]


def skirt(o, top, hem, flare, steps, folds):
    """Pulls the lower edge down to the hem, wider and wider, from a smooth oval around the hips."""
    def change(bm):
        edges = ring(bm, lambda c: abs(c.z - top) < 0.02 and abs(c.x) < 0.3)
        verts = list({v for e in edges for v in e.verts})
        middle = sum((v.co for v in verts), Vector()) / len(verts)
        turn = lambda v: math.atan2(v.co.y - middle.y, v.co.x - middle.x)
        far = [0.0] * 48
        for v in verts:
            k = int((turn(v) / math.tau + 0.5) * 48) % 48
            far[k] = max(far[k], (v.co - middle).xy.length)
        for _ in range(48):
            far = [r or max(far[k - 1], far[(k + 1) % 48]) for k, r in enumerate(far)]
        # Fills hollows, as cloth does, and rounds off the rest.
        far = [max(far[k], (far[k - d] + far[(k + d) % 48]) / 2 / math.cos(d * math.tau / 48)) if d else far[k] for k in range(48) for d in (max(range(6), key=lambda d: (far[k - d] + far[(k + d) % 48]) / 2),)]
        for _ in range(4): far = [(far[k - 1] + 2 * far[k] + far[(k + 1) % 48]) / 4 for k in range(48)]

        def reach(a):
            t = (a / math.tau + 0.5) * 48 - 0.5
            k = math.floor(t)
            return far[k % 48] * (1 - t + k) + far[(k + 1) % 48] * (t - k)
        for v in verts:
            a = turn(v)
            r = max(reach(a), (v.co - middle).xy.length)
            v.co = Vector((middle.x + math.cos(a) * r, middle.y + math.sin(a) * r, top))
        base = {v: turn(v) for v in verts}
        for i in range(1, steps + 1):
            made = bmesh.ops.extrude_edge_only(bm, edges=edges)["geom"]
            new = [g for g in made if isinstance(g, bmesh.types.BMVert)]
            edges = [g for g in made if isinstance(g, bmesh.types.BMEdge) and all(v in new for v in g.verts)]
            t = i / steps
            for v in new:
                a = turn(v)
                r = reach(a) + flare * t * (1 + folds * math.sin(a * 9 + math.sin(a * 2)))
                v.co = Vector((middle.x + math.cos(a) * r, middle.y + math.sin(a) * r, top + (hem - top) * t))
    return edit(o, change)


def widen(o, amount):
    """Moves cloth outwards. Amount is a function of the place."""
    def change(bm):
        bm.normal_update()
        moves = [(v, v.normal * amount(v.co)) for v in bm.verts]
        for v, m in moves:
            v.co += m
    return edit(o, change)


def finer(o, times=1, smooth=1.0):
    for _ in range(times):
        edit(o, lambda bm: bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, smooth=smooth * 0.5, use_grid_fill=True))
    return o


def drape(o, fit, pin, frames=45, stiff=1.0, pull=None):
    """Lets gravity do its work. Pin says how strongly a place is held, 0 to 1."""
    scene = bpy.context.scene
    group = o.vertex_groups.new(name="pin")
    for v in o.data.vertices:
        w = pin(v.co)
        if w > 0:
            group.add([v.index], w, "REPLACE")
    colliders = []
    for layer in fit.layers:
        m = layer.modifiers.new("hit", "COLLISION")
        layer.collision.thickness_outer = 0.0035
        layer.collision.cloth_friction = 12
        layer.collision.damping = 0.6
        colliders.append((layer, m))
    m = o.modifiers.new("cloth", "CLOTH")
    s = m.settings
    s.quality = 7
    s.mass = 0.25
    s.tension_stiffness = s.compression_stiffness = 18 * stiff
    s.shear_stiffness = 6 * stiff
    s.bending_stiffness = 0.35 * stiff
    s.tension_damping = s.compression_damping = 12
    s.air_damping = 2.5
    s.vertex_group_mass = "pin"
    c = m.collision_settings
    c.collision_quality = 3
    c.distance_min = 0.0035
    c.use_self_collision = False
    m.point_cache.frame_start, m.point_cache.frame_end = 1, frames
    scene.frame_start, scene.frame_end = 1, frames
    for f in range(1, frames + 1):
        scene.frame_set(f)
    done = o.evaluated_get(bpy.context.evaluated_depsgraph_get())
    for v, w in zip(o.data.vertices, done.data.vertices):
        v.co = w.co
    o.modifiers.clear()
    for layer, m in colliders:
        layer.modifiers.remove(m)
    scene.frame_set(1)
    o.data.update()
    return o


def keep_out(o, fit, gap):
    """Pushes cloth out where it ended up inside what lies below."""
    tree = fit.surface()
    for v in o.data.vertices:
        near, normal, _, _ = tree.find_nearest(v.co)
        if near is not None:
            deep = (v.co - near).dot(normal)
            if deep < gap and (v.co - near).length < 0.05:
                v.co += normal * (gap - deep)
    o.data.update()
    return o


def rim(o, thick):
    """Real thickness at the edges, so cloth does not look like paper."""
    m = o.modifiers.new("rim", "SOLIDIFY")
    m.thickness, m.offset, m.use_rim_only = thick, -1, True
    done = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    o.modifiers.clear()
    o.data = done
    return o


def iron(o, times, where=lambda c: True):
    """Takes out small creases."""
    def change(bm):
        verts = [v for v in bm.verts if not v.is_boundary and where(v.co)]
        hem = [v for v in bm.verts if v.is_boundary and where(v.co)]
        for _ in range(times):
            bmesh.ops.smooth_vert(bm, verts=verts, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
            middle = {v: sum((e.other_vert(v).co for e in v.link_edges if e.is_boundary), Vector()) / 2 for v in hem if sum(e.is_boundary for e in v.link_edges) == 2}
            for v, m in middle.items(): v.co = v.co.lerp(m, 0.5)
    return edit(o, change)


def tuck(o, belt):
    """Pulls cloth in where a belt lies over it."""
    bm = bmesh.new()
    bm.from_mesh(belt.data)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    low, high = min(v.co.z for v in belt.data.vertices), max(v.co.z for v in belt.data.vertices)
    for v in o.data.vertices:
        if low - 0.006 < v.co.z < high + 0.006 and abs(v.co.x) < 0.27:
            way = Vector((v.co.x, v.co.y, 0))
            hit = tree.ray_cast(Vector((0, 0, min(max(v.co.z, low + 0.003), high - 0.003))), way.normalized())[0]
            if hit is not None and hit.xy.length - 0.004 < way.length < hit.xy.length + 0.03:  # further out is a sleeve
                v.co.xy = way.normalized().xy * (hit.xy.length - 0.004)
    o.data.update()


def hide_below(o, top, edge=0.026):
    """Removes what cannot be seen because something else is worn over it."""
    bm = bmesh.new()
    bm.from_mesh(top.data)
    tree = BVHTree.FromBMesh(bm)
    border = KDTree(max(1, sum(v.is_boundary for v in bm.verts)))
    for i, v in enumerate(v for v in bm.verts if v.is_boundary): border.insert(v.co, i)
    border.balance()
    hidden = set()
    for v in o.data.vertices:
        near, normal, _, far = tree.find_nearest(v.co, 0.03)
        if near is not None and (v.co - near).dot(normal) < 0.001 and v.normal.dot(normal) > 0.2 and (border.find(near)[2] or 1) > edge: hidden.add(v.index)
    bm.free()
    return edit(o, lambda bm: bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(v.index in hidden for v in f.verts)], context="FACES"))


def smooth(o):
    for p in o.data.polygons:
        p.use_smooth = True
    return o
