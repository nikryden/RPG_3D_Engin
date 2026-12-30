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
| `material NAME kind= color= rough= scale= glow= density=` | Surface. Kinds: plain, metal, wood, stone, glass, leaf, cloth. `scale` is pattern detail per meter. `density` is kg per cubic meter; each kind has a sensible default |
| `light X Y Z color= power=` | One lamp in the model |
| `part NAME MATERIAL cell= solid=yes/no` | A shape with one material. `cell` is mesh detail in meters. Things pass through parts that are not solid |

**Shapes** (centered on the origin, axis along Y)

`sphere R` · `box W H D` · `cylinder R H` · `capsule R H` (full length) · `torus RING TUBE` ·
`cone BOTTOM_R TOP_R H` · `prism SIDES R H` (R to the flat side, first side faces +X)

**Operators** (work on the shapes indented below)

`union` · `smooth BLEND` (melt together) · `subtract` (first minus the rest) · `intersect` ·
`ring COUNT` (copies around Y) · `shell THICKNESS` · `rough AMOUNT FREQUENCY` (noise)

**Placement** (after any shape or operator)

`at X Y Z` · `rot X Y Z` (degrees, X then Y then Z) · `scale S` · `round R` (grows by R, rounds corners)

**Tips**

- Nothing thinner than one `cell` is reliable. `round` should be 0 or at least 2 cells.
- Sharp edges are kept sharp. Avoid surfaces that almost touch: overlap by a cell or more.
- Triangles grow with 1/cell squared. Give small detailed parts their own small cell.
- Weight comes from volume times density, so make crates hollow. The player can lift 45 kg.
- Loose things collide as the hull around their solid parts: hollows are filled in.
- Loop: `axiom check`, then `axiom render --views 4`, look, improve.
