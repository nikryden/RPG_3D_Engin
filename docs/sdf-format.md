# The .sdf model format

Text, in meters, Y is up. `#` starts a comment. Children are indented with spaces.

    model stool
    material oak kind=wood color=#8a5a30 rough=0.6 scale=22
    part seat oak cell=0.01
      cylinder 0.18 0.04 at 0 0.45 0
      ring 3
        capsule 0.02 0.46 at 0.13 0.23 0 rot 0 0 8

**Top level**

| Line | Meaning |
|---|---|
| `model NAME` | Name of the model |
| `material NAME kind= color= rough= scale= glow= density=` | Surface. Kinds: plain, metal, wood, stone, glass, leaf, cloth, rock (natural, with cracks, lichen and moss), and bark and foliage for plants. `scale` is pattern detail per meter. `density` is kg per cubic meter; each kind has a sensible default |
| `light X Y Z color= power=` | One lamp in the model |
| `part NAME MATERIAL cell= solid=yes/no` | A shape with one material. `cell` is mesh detail in meters. Things pass through parts that are not solid |

**Shapes** (centered on the origin, axis along Y)

`sphere R` · `box W H D` · `cylinder R H` · `capsule R H` (full length) · `torus RING TUBE` ·
`cone BOTTOM_R TOP_R H` · `prism SIDES R H` (R to the flat side, first side faces +X) ·
`pebble W H D` (a stretched ball) · `rubble W H D SEED` (a broken block; another seed from 1 to 256 gives another block)

**Operators** (work on the shapes indented below)

`union` · `smooth BLEND` (melt together) · `subtract` (first minus the rest) · `intersect` ·
`ring COUNT` (copies around Y) · `shell THICKNESS` · `rough AMOUNT FREQUENCY` (noise) ·
`chips AMOUNT SIZE` (flat broken faces) · `layers AMOUNT THICKNESS` (layers as in slate, across Y). The last two cut into the shape.
For natural rock: `layers`, in it `chips`, in it a few `rubble`. See rock.sdf and cliff.sdf

**Placement** (after any shape or operator)

`at X Y Z` · `rot X Y Z` (degrees, X then Y then Z) · `scale S` · `round R` (grows by R, rounds corners)

**Plants**

A model is either built from parts or it is one plant. A plant is a recipe that grows: a trunk, generations of
branches, and leaves. It sways in the wind, and only its trunk is solid.

    plant BARK LEAF seed=11
      trunk height=7.6 radius=0.10 wander=3.5
      branches count=26 from=0.26 length=2.1 shape=dome angle=44 bend=-12
      branches count=11 length=0.95 angle=46 bend=-38
      leaves count=11 length=0.062 width=0.05

| Line | Settings |
|---|---|
| `plant BARK LEAF` | Two materials, `kind=bark` and `kind=foliage`. Another `seed` grows another tree of the same sort |
| `trunk` | `height` `radius` `wander` (how crooked, in degrees) `count` (several trunks make a shrub) |
| `branches` | One line for each generation. `count` on each parent, `length`, `from`/`to` (place along the parent, 0 to 1), `angle` from the parent, `bend` towards the sky (negative hangs), `wander`, `thick` (radius per meter of length), `shape` even/cone/dome, `flat=yes` (left and right only) |
| `leaves` or `needles` | `count` on each last branch, `length`, `width` |

**Tips**

- Nothing thinner than one `cell` is reliable. `round` should be 0 or at least 2 cells.
- Sharp edges are kept sharp. Avoid surfaces that almost touch: overlap by a cell or more.
- Triangles grow with 1/cell squared. Give small detailed parts their own small cell.
- Weight comes from volume times density, so make crates hollow. The player can lift 45 kg.
- Loose things collide as the hull around their solid parts: hollows are filled in.
- Plants: 20,000 to 100,000 leaves look full up close. Details further away are thinned out by themselves.
- Loop: `axiom check`, then `axiom render --views 4`, look, improve.
