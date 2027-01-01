"""
Makes the people of the game with Blender and its MPFB extension:

    blender -b --python tools/people/make.py -- alma torvin

Reads content/people/NAME.look and writes NAME.body next to it, with the pictures it needs in content/people/pictures.
The game itself needs neither Blender nor MPFB. See docs/person-format.md.
"""
import os, shutil, sys, time

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import bpy
from mathutils import Vector
import numpy as np
import beard, body, gear, genes, tailor
from pack import Packer, smoothstep

FOLDER = os.path.join(here, "..", "..", "content", "people")
GROWN = 1.70  # the same as in Villager.cs
LEATHER = ("boots", "shoes", "belt", "strap", "bracers", "guard", "sword", "pouch", "coif")


def read(path):
    look = dict(woman=False, age=30, height=1.75, muscle=0.55, weight=0.5, bust=0.5, race=dict(asian=0.0, caucasian=1.0, african=0.0), face={}, skin="young_caucasian_male",
                eyes="brown", hair=None, haircolor="#4a2f1c", brows="eyebrow012", beard="none", wears=[], parents=None)
    for number, line in enumerate(open(path, encoding="utf-8"), 1):
        w = line.split()
        if not w or w[0].startswith("#"): continue
        try:
            if w[0] in ("woman", "man"): look["woman"] = w[0] == "woman"
            elif w[0] in ("age", "height", "muscle", "weight", "bust"): look[w[0]] = float(w[1])
            elif w[0] == "race": look["race"] = dict(asian=float(w[1]), caucasian=float(w[2]), african=float(w[3]))
            elif w[0] == "face": look["face"][w[1]] = float(w[2])
            elif w[0] == "hair": look["hair"], look["haircolor"] = (None if w[1] == "none" else w[1]), w[2]
            elif w[0] in ("skin", "eyes", "brows", "beard"): look[w[0]] = w[1]
            elif w[0] == "child" and w[1] == "of": look["parents"] = w[2:4]
            elif w[0] == "wears": look["wears"].append((w[1], w[2], {k: float(v) for k, v in (x.split("=") for x in w[3:])}))
            else: raise ValueError(f"unknown word '{w[0]}'")
        except (ValueError, IndexError) as e:
            raise SystemExit(f"{path} line {number}: {e}")
    look["shoes"] = "shoes03" if any(g[0] in ("boots", "shoes") for g in look["wears"]) else None
    return look


def resolve(name):
    """A look with everything that comes from the family: 'family' instead of a color means that of the parents."""
    seen = {}

    def look_of(n):
        if n not in seen:
            path = os.path.join(FOLDER, n + ".look")
            seen[n] = read(path) if os.path.exists(path) else None
        return seen[n]
    look = look_of(name)
    made = genes.genes(name, look_of)
    parents = [resolve(p) for p in look["parents"] or [] if p != "?"]
    a, b = (parents[0], parents[-1]) if parents else (None, None)
    if look["haircolor"] == "family": look["haircolor"] = genes.hair(name, hue(a), hue(b))
    if look["eyes"] == "family": look["eyes"] = genes.eyes(name, a["eyes"], b["eyes"])
    if parents and not any(l.startswith("race") for l in open(os.path.join(FOLDER, name + ".look"), encoding="utf-8")):
        look["race"] = {k: (a["race"][k] + b["race"][k]) / 2 for k in a["race"]}
    shapes = genes.face(made)
    for target, value in look["face"].items(): shapes[target] = max(shapes.get(target, 0), value)
    # Both the larger and the smaller of something would work against each other.
    for less, more, _ in genes.TRAITS.values():
        for s in "lr":
            x, y = less.replace("@", s), more.replace("@", s)
            if x in shapes and y in shapes: shapes.pop(y if x in look["face"] else x)
    look["face"], look["tint"] = shapes, genes.tint(made)
    return look


def hue(look): return look["haircolor"] if isinstance(look["haircolor"], list) else linear(look["haircolor"])


def linear(text):
    return [round((int(text[i:i + 2], 16) / 255) ** 2.2, 4) for i in (1, 3, 5)]


def keep(source, size=None, even=False):
    """Saves a picture of the asset pack for the game. Returns its name and how bright it is on average."""
    os.makedirs(os.path.join(FOLDER, "pictures"), exist_ok=True)
    image = bpy.data.images.load(source)
    if size and image.size[0] > size: image.scale(size, size)
    dots = np.array(image.pixels[:]).reshape(-1, 4)
    if even:
        # Hair of any color: gray, not too dark, and with the same contrast in every picture.
        gray = dots[:, :3].mean(axis=1)
        seen = gray[dots[:, 3] > 0.5]
        dots[:, :3] = np.clip(0.5 + (gray - seen.mean()) * min(0.12 / max(seen.std(), 1e-3), 4), 0.1, 1)[:, None]
        image.pixels = combed(dots, image.size[0]).ravel()
    solid = dots[dots[:, 3] > 0.5][:, :3] ** 2.2
    name = os.path.basename(source)
    image.filepath_raw, image.file_format = os.path.join(FOLDER, "pictures", name), "PNG"
    image.save()
    return "pictures/" + name, float((solid @ [0.3, 0.55, 0.15]).mean()) if len(solid) else 1


def blurred(a, much):
    """Three box filters are nearly a bell."""
    r = max(int(round(much)), 1)
    for axis in (0, 1, 0, 1, 0, 1):
        pad = [(0, 0), (0, 0)]
        pad[axis] = (r + 1, r)
        total = np.cumsum(np.pad(a, pad, mode="edge"), axis=axis)
        n = total.shape[axis]
        a = (np.take(total, range(2 * r + 1, n), axis) - np.take(total, range(0, n - 2 * r - 1), axis)) / (2 * r + 1)
    return a


def combed(dots, wide):
    """Red keeps the strands. Green and blue get the way they run, as the cosine and sine of twice the angle: what changes least is along a strand."""
    gray, solid = dots[:, 0].reshape(-1, wide)[::-1], dots[:, 3].reshape(-1, wide)[::-1] > 0.9
    down, across = np.gradient(blurred(gray, 1.0))
    seen = blurred(solid.astype(float), 3) > 0.97
    xx, yy, xy = (blurred(np.where(seen, g, 0), 7) for g in (across * across, down * down, across * down))
    # The steepest way is across the strands, so the strands are a quarter turn from it: twice the angle turns the sign.
    c, s = yy - xx, -2 * xy
    length = np.maximum(np.hypot(c, s), 1e-12)
    out = dots.copy()
    out[:, 1], out[:, 2] = (c / length * 0.5 + 0.5)[::-1].ravel(), (s / length * 0.5 + 0.5)[::-1].ravel()
    return out


def picture(kind, name, size=None, even=False):
    folder = os.path.dirname(body.asset(kind, name, ".png"))
    found = [f for f in os.listdir(folder) if f.endswith(".png") and not any(x in f for x in ("normal", "ao", "bump", "spec"))]
    return keep(os.path.join(folder, sorted(found, key=lambda f: "diffuse" not in f)[0]), size, even)


def dyed(color, bright):
    """The color that makes a picture of hair look like the color asked for."""
    return [round(c / (bright + 0.01), 4) for c in color]


def make(name):
    started = time.time()
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    look = resolve(name)
    human, rig, parts = body.make(look)
    fit = tailor.Fit(human, rig)
    tall = max(v.co.z for v in fit.body.data.vertices)
    # Children are made as tall as adults, because all movements are planned for adults. The game makes them small again.
    out = Packer(fit, (look["height"] if look["height"] >= 1.5 else GROWN) / tall)
    worn, sleeve, collar = [], None, fit.neck.z
    kinds = {g[0] for g in look["wears"]}
    booted = "boots" in kinds
    high = fit.knee.z - 0.07
    covered, upper = 9, None
    band = vest = apron = None
    trimmed = set()
    for kind, color, o in look["wears"]:
        c, shape, how = linear(color), None, "body"
        if kind == "trousers":
            shape = tailor.trousers(fit, high - 0.13 if booted else fit.ankle.z + 0.045, o.get("ease", 0.016))
            fit.layers.append(shape)
        elif kind in ("tunic", "dress"):
            dress = kind == "dress"
            sleeve = o.get("sleeve", 0.90)
            hem = o.get("hem", fit.ankle.z + 0.03 if dress else fit.knee.z + 0.13)
            shape = upper = tailor.shirt(fit, kind, hem, sleeve, o.get("ease", 0.013 if dress else 0.016), o.get("flare", 0.17 if dress else 0.10), 0.22, o.get("neck", 0.0), bool(kinds & {"belt", "apron"}) or dress)
            fit.layers.append(shape)
            how = "skirt"
            covered = hem + 0.13
        elif kind == "belt":
            how = "waist"
            band = shape = tailor.ring_band(vest or upper, fit, "belt", fit.waist - 0.019, fit.waist + 0.019, 0.005)
        elif kind == "vest":
            shape = vest = tailor.vest(fit, upper, o.get("hem", fit.hip.z + 0.02))
            how = "skirt"
        elif kind == "apron":
            shape = apron = tailor.apron(fit, upper, o.get("hem", 0.36))
            band = tailor.ring_band(upper, fit, "band", fit.waist - 0.012, fit.waist + 0.020, 0.007)
            worn.append(("band", "cloth", band, c, 0.92, "waist"))
            how = "skirt"
        elif kind == "cape":
            shape = tailor.cape(fit, o.get("length", 0.95))
            how = "cape"
        elif kind == "boots":
            shaft = tailor.boots(fit, parts["shoes"], high)
            worn.append(("shaft", "leather", shaft, c, 0.6, "body"))
            shape = parts["shoes"]
        elif kind == "shoes": shape = parts["shoes"]
        elif kind in ("strap", "bracers", "guard"): shape = getattr(gear, kind)(fit, vest or upper)
        elif kind == "sword":
            shape, hilt = gear.sword(fit, vest or upper)
            worn.append(("hilt", "metal", hilt, linear("#8f8a80"), 0.32, "back"))
            how = "back"
        elif kind == "helmet":
            shape = gear.helmet(fit)
            how = "head"
            if "hair" in parts: gear.flatten(parts["hair"], shape)
        elif kind == "pouch":
            buckle, shape = gear.belongings(fit, band)
            worn.append(("buckle", "metal", buckle, linear("#a8813f"), 0.35, "hips"))
            how = "hips"
        else: raise SystemExit(f"{name}: cannot make '{kind}'")
        worn.append((kind, "metal" if kind == "helmet" else "leather" if kind in LEATHER else "cloth", shape, c, 0.34 if kind == "helmet" else 0.6 if kind in LEATHER else 0.92, how))
        if o.get("trim", 0): trimmed.add(kind)
        print(f"  {kind} {time.time() - started:.0f} s", flush=True)

    # Embroidery follows the edges as they are now.
    trims = {part: gear.edges(shape) for part, _, shape, *_ in worn if part in trimmed}
    for below in (upper, vest, apron):
        if band and below: tailor.tuck(below, band)
    over = [w[2] for w in worn if w[0] in ("strap", "bracers", "guard")]
    if over: gear.under(upper, over)
    for part, _, shape, *_ in worn:
        if part in ("tunic", "dress", "vest", "apron", "cape", "trousers"): tailor.rim(shape, 0.0035)
    for over in (vest, apron, band):
        for below in (upper, vest, apron):
            if over and below and over is not below and not (over is vest and below is apron) and not (over is apron and below is vest): tailor.hide_below(below, over)

    # Legs that nobody sees cannot come through the cloth.
    for part, _, shape, *_ in worn:
        if part == "trousers": tailor.cut(shape, Vector((0, 0, covered)), Vector((0, 0, 1)))

    # Only the skin that shows is kept, and a little below the clothes.
    skin = tailor.only(human, ["body"], "skin")
    arm = fit.elbow.lerp(fit.wrist, (sleeve if sleeve is not None else 0) - 0.22)
    way = (fit.wrist - fit.elbow).normalized()

    def shows(p):
        q = Vector((abs(p.x), p.y, p.z))
        if p.z > fit.neck.z - 0.12 and q.x < fit.shoulder.x - 0.02: return True
        if q.x > fit.shoulder.x + 0.03 and p.z > fit.knee.z + 0.1 and (q - arm).dot(way) > 0: return True
        return not look["shoes"] and p.z < fit.ankle.z + 0.12
    if sleeve is not None:
        def hide(bm):
            import bmesh
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if not shows(v.co)], context="VERTS")
        tailor.edit(skin, hide)
    tailor.smooth(skin)

    out.shade([fit.body, *[w[2] for w in worn], *([parts["hair"]] if "hair" in parts else [])])
    chin, hair, dark = beard.Chin(fit, human), hue(look), {"none": 0, "stubble": 0.42}.get(look["beard"], 0.75)
    out.add("skin", "skin", skin, look["tint"], 0.5, picture("skins", look["skin"])[0], paint=lambda p: (0, dark * chin.grows(p)) if dark else (0, 0))
    out.add("eyes", "eye", tailor.smooth(parts["eyes"]), [1, 1, 1], 0.1, keep(eyes(look["eyes"]), 512)[0], levels=(1, 0.4, 0.15))
    out.add("teeth", "plain", tailor.smooth(parts["teeth"]), [0.62, 0.55, 0.45], 0.4, levels=(0.4, 0.1))
    drawn, bright = picture("eyebrows", look["brows"])
    out.add("brows", "hair", parts["brows"], dyed([c * 0.7 for c in hair], bright), 0.7, drawn)
    out.add("lashes", "hair", parts["lashes"], [0.02, 0.015, 0.01], 0.7, picture("eyelashes", "eyelashes01")[0], levels=(1,))
    if "hair" in parts:
        drawn, bright = picture("hair", look["hair"], 1024, even=True)
        # How loose hair hangs: 0 at the roots and 1 for the tips of long hair. The game lets it swing.
        out.add("hair", "hair", tailor.smooth(parts["hair"]), dyed(hair, bright), 0.9 if look["hair"].startswith("afro") else 0.6, drawn, levels=(1, 0.5, 0.25), paint=loose(fit, parts["hair"]))
    if look["beard"] not in ("none", "stubble"):
        beard.strands(os.path.join(FOLDER, "pictures", "strands.png"))
        out.add("beard", "hair", tailor.smooth(beard.grow(fit, chin, 1500, {"full": 0.055, "short": 0.018}[look["beard"]])), dyed(hair, 0.21), 0.7, "pictures/strands.png", weights="near", levels=(1,))
    for part, kind, shape, c, rough, how in worn:
        out.add(part, kind, tailor.smooth(shape), c, rough, weights=how if how in ("skirt", "cape", "waist", "chest", "back", "hips", "head") else None, paint=(lambda p, near=trims[part]: (near(p), 0)) if part in trims else None,
                levels=(0.55, 0.18, 0.05) if len(shape.data.polygons) > 9000 else (1, 0.4, 0.12))
    size = out.save(os.path.join(FOLDER, name + ".body"), name)
    print(f"ok {name}.body, {size / 1e6:.1f} MB, {[(p['name'], p['levels'][0]['indices'] // 3) for p in out.parts]}, {time.time() - started:.0f} s", flush=True)


def loose(fit, hair):
    """Measured below the ears along the way the hair hangs, as it lies on the head above them."""
    from mathutils.kdtree import KDTree
    head = [v.co for v in fit.body.data.vertices if v.co.z > fit.neck.z + 0.02]
    top = max(c.z for c in head)
    skull = KDTree(len(head))
    for i, c in enumerate(head): skull.insert(c, i)
    skull.balance()
    ears = top - 0.135

    def paint(p):
        away = max(skull.find(p)[2] - 0.022, 0)
        hangs = smoothstep(ears, ears - 0.30, p.z)
        return (min(smoothstep(0.0, 0.10, away) * 0.45 + hangs, 1), 0)
    return paint


def eyes(color):
    from bl_ext.user_default.mpfb.services.locationservice import LocationService
    source = os.path.join(LocationService.get_user_data(), "eyes", "materials", color + "_eye.png")
    if not os.path.exists(source): raise SystemExit(f"no eyes called '{color}'")
    return source


for who in sys.argv[sys.argv.index("--") + 1:]: make(who)
