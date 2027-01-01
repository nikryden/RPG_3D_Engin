"""
What people have from their parents. Everybody has a number from -1 to 1 for each trait of the face, and for skin, hair and build.
Whoever has no parents in the village gets small ones of their own from the name, so no two faces are the same. A child takes each
trait from one parent or from both mixed, and now and then a little of its own. Explicit lines in the .look file are added on top.

    python tools/people/genes.py            checks that children look more like their parents than like others
"""
import math, os, random, zlib

# Name of the trait: what makes it smaller and larger, and how much it may do. @ stands for both sides of the face.
TRAITS = {
    "cheekbones": ("@-cheek-bones-decr", "@-cheek-bones-incr", 0.7), "cheeks": ("@-cheek-volume-decr", "@-cheek-volume-incr", 0.6),
    "chin width": ("chin-width-decr", "chin-width-incr", 0.6), "chin height": ("chin-height-decr", "chin-height-incr", 0.5), "chin": ("chin-prominent-decr", "chin-prominent-incr", 0.5),
    "jaw": ("chin-bones-decr", "chin-bones-incr", 0.6), "cleft": ("chin-cleft-decr", "chin-cleft-incr", 0.6),
    "ears": ("@-ear-scale-decr", "@-ear-scale-incr", 0.6), "ear wings": ("@-ear-wing-decr", "@-ear-wing-incr", 0.7), "ear lobes": ("@-ear-lobe-decr", "@-ear-lobe-incr", 0.7),
    "eye size": ("@-eye-scale-decr", "@-eye-scale-incr", 0.45), "eye slant": ("@-eye-corner2-down", "@-eye-corner2-up", 0.6), "eyes apart": ("@-eye-trans-in", "@-eye-trans-out", 0.4),
    "eye folds": ("@-eye-eyefold-down", "@-eye-eyefold-up", 0.5), "forehead": ("forehead-scale-vert-decr", "forehead-scale-vert-incr", 0.5), "temples": ("forehead-temple-decr", "forehead-temple-incr", 0.6),
    "face width": ("head-scale-horiz-decr", "head-scale-horiz-incr", 0.45), "face height": ("head-scale-vert-decr", "head-scale-vert-incr", 0.35), "brows": ("eyebrows-angle-down", "eyebrows-angle-up", 0.5),
    "mouth width": ("mouth-scale-horiz-decr", "mouth-scale-horiz-incr", 0.55), "upper lip": ("mouth-upperlip-volume-decr", "mouth-upperlip-volume-incr", 0.6), "lower lip": ("mouth-lowerlip-volume-decr", "mouth-lowerlip-volume-incr", 0.6),
    "cupid": ("mouth-cupidsbow-decr", "mouth-cupidsbow-incr", 0.7), "mouth corners": ("mouth-angles-down", "mouth-angles-up", 0.3),
    "nose length": ("nose-scale-vert-decr", "nose-scale-vert-incr", 0.6), "nose width": ("nose-scale-horiz-decr", "nose-scale-horiz-incr", 0.6), "nose depth": ("nose-scale-depth-decr", "nose-scale-depth-incr", 0.5),
    "nose hump": ("nose-hump-decr", "nose-hump-incr", 0.6), "nose tip": ("nose-point-down", "nose-point-up", 0.6), "nose curve": ("nose-curve-concave", "nose-curve-convex", 0.5), "nostrils": ("nose-nostrils-width-decr", "nose-nostrils-width-incr", 0.6),
}
# Not shapes: how dark and how red the skin is beside the picture, and where build tends to.
OTHERS = ("melanin", "blood", "muscle", "weight")
HAIRS = ("black", "brown", "red")


def seeded(text): return random.Random(zlib.crc32(text.encode()))


def own(name, much=0.42):
    """The genes of somebody whose parents nobody knows."""
    chance = seeded("genes of " + name)
    return {t: max(-1, min(1, chance.gauss(0, much))) for t in (*TRAITS, *OTHERS)}


def child(name, a, b):
    """Each trait comes from one parent, or is mixed. One in eight has changed."""
    chance, result = seeded("child " + name), {}
    for t in a:
        kind = chance.random()
        x = a[t] if kind < 0.34 else b[t] if kind < 0.68 else a[t] + (b[t] - a[t]) * chance.uniform(0.3, 0.7)
        if chance.random() < 0.125: x += chance.gauss(0, 0.3)
        result[t] = max(-1, min(1, x + chance.gauss(0, 0.04)))
    return result


def genes(name, look_of):
    """look_of(name) gives the look of a person, with 'parents' in it. Names that have no look are people who are not here: '?' is one of those, the same for all brothers and sisters."""
    look = look_of(name)
    if not look or not look.get("parents"): return shown(own(name), look)
    a, b = (p if p != "?" else "the other parent of the children of " + "".join(q for q in look["parents"] if q != "?") for p in look["parents"])
    return child(name, genes(a, look_of), genes(b, look_of))


def shown(made, look):
    """What is written in the look of a parent is inherited as well."""
    if not look: return made
    for t, (less, more, much) in TRAITS.items():
        for target, way in ((less, -1), (more, 1)):
            if (value := look["face"].get(target.replace("@", "l"))) is not None: made[t] = max(-1, min(1, made[t] + way * value / much * 0.8))
    for t in ("muscle", "weight"): made[t] = max(-1, min(1, (look[t] - 0.52) * 2))
    return made


def face(made):
    """The shapes of MPFB that belong to genes, with how much of each."""
    shapes = {}
    for t, (less, more, much) in TRAITS.items():
        value = made[t] * much
        if abs(value) < 0.03: continue
        name = more if value > 0 else less
        for side in ("l", "r") if "@" in name else ("",): shapes[name.replace("@", side)] = round(abs(value), 3)
    return shapes


def tint(made):
    """What the picture of the skin is multiplied with. Melanin takes most of the blue light, blood leaves the red."""
    m, h = made["melanin"] * 0.20 + 0.03, made["blood"] * 0.09
    return [round(min(math.exp(-m * a + h * b), 1.25), 4) for a, b in ((0.55, 0.35), (1.0, -0.55), (1.45, -0.35))]


def hair(name, a, b):
    """Two parents, two colors: the darker one wins more often. Children are a little fairer than they will be."""
    chance = seeded("hair " + name)
    dark, fair = sorted((a, b), key=sum)
    k = chance.choice((0.0, 0.15, 0.35, 0.6, 1.0))
    return [round(x + (y - x) * k, 4) for x, y in zip(dark, fair)]


def eyes(name, a, b):
    """Brown wins against the others three times out of four."""
    chance = seeded("eyes " + name)
    if "brown" in (a, b) and a != b: return "brown" if chance.random() < 0.75 else (b if a == "brown" else a)
    return chance.choice((a, b))


if __name__ == "__main__":
    folder = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "content", "people")
    looks = {}
    for file in os.listdir(folder):
        if not file.endswith(".look"): continue
        words = [l.split() for l in open(os.path.join(folder, file), encoding="utf-8") if l.strip() and l[0] != "#"]
        looks[file[:-5]] = dict(face={w[1]: float(w[2]) for w in words if w[0] == "face"}, parents=next((w[2:4] for w in words if w[0] == "child"), None),
                                **{k: next((float(w[1]) for w in words if w[0] == k), 0.5) for k in ("muscle", "weight")})
    all_of = {n: genes(n, looks.get) for n in looks}
    def far(a, b): return math.sqrt(sum((all_of[a][t] - all_of[b][t]) ** 2 for t in TRAITS) / len(TRAITS))
    bad = 0
    for n, look in looks.items():
        if not look["parents"]: continue
        near = sum(far(n, p) for p in look["parents"] if p != "?") / sum(p != "?" for p in look["parents"])
        others = [far(n, o) for o in looks if o != n and o not in look["parents"] and looks[o]["parents"] != look["parents"]]
        mean = sum(others) / len(others)
        ok = near < mean * 0.9
        bad += not ok
        print(f"{'ok ' if ok else 'BAD'} {n}: {near:.2f} from the parents, {mean:.2f} from others")
    closest = min((far(a, b), a, b) for a in looks for b in looks if a < b)
    print(f"the two most alike: {closest[1]} and {closest[2]}, {closest[0]:.2f} apart")
    raise SystemExit(bad > 0 or closest[0] < 0.1)
