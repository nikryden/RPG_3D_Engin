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
| `material NAME kind= color= rough= scale= glow= density=` | Surface. Kinds: plain, metal, wood, stone, glass, leaf, cloth, rock (natural, with cracks, lichen and moss), straw (thatch), plaster (worn off here and there, unless `scale` is below 0.7), pane (leaded window: dirty glass that one can see through, lit after dark; `scale` panes per meter; with `rough` above 0.25 it is painted glass in its own color), planks (a floor: planks along X with nails, knots and wear; use it on a flat box of at least the size of a cell), brick (on a slope: flat roof tiles with round ends), log (bark outside, rings and cracks on the ends; only for the shape `log`), ember (charred wood and coals, cracks glow with `glow`), shingle (wooden roof tiles, drawn on a smooth slope), bread, meat (`scale=1` fresh, `2` cured), fruit (`1` apples, `2` roots, `3` eggs), cheese (`2` has a rind), wool (`1` fleece, `2` yarn, `3` blankets), flag (`1` and `2` are emblems, `3` the scalloped hem of an awning, `4` plain washing), well (the dark water at the bottom of one), and bark, foliage and petal for plants. Foliage has `leaf=` beech (oval with teeth), oak (lobes), lance (narrow) or ivy, and `autumn=` the color these turn to before they fall (`autumn=green`: they stay all year; needles always do). Petals open with the other flowers, unless `season=blossom` (spring, before the fruit) or `season=fruit` (late summer and autumn). `scale` is pattern detail per meter. `density` is kg per cubic meter; each kind has a sensible default |
| `light X Y Z color= power=` | One lamp in the model |
| `fire X Y Z SIZE` | Flames and sparks of a fire about SIZE meters wide. From 0.05 on the gas is simulated, thinner ones are candles. The `light` of the model then flickers |
| `smoke X Y Z` | Smoke rises here, as from a chimney. There can be several |
| `form NAME` | Shapes below it, to be used again anywhere further down with `like NAME` (which can be placed like a shape) |
| `use NAME at X Y Z rot X Y Z scale S` | Puts another model into this one: `use house/window at 0 1.6 2.9`. Looks in this folder and those above. Same named parts become one |
| `room X Z EAVES RIDGE` | For models named `*-roof`: length and width of the house below, and how high the inside is at its long walls and at the ridge. In there it does not rain, daylight is dim, and lamps light only that house |
| `stairs X Y Z X Y Z WIDTH` | A slope to walk on, from the middle of the foot to the middle of the top. At most 45 degrees. Draw the steps with `solid=no`. Whoever climbs needs 2 m above them, so the hole in the floor must be long enough |
| `ladder X Y Z X Y Z` | The middle of the foot and of the place where it leans on the floor above. Draw it with `solid=no`. Villagers find their way over stairs and ladders by themselves |
| `cloth MATERIAL hangs X Y Z LENGTH HEIGHT` | Cloth that is simulated: threads with weight that swing in the wind. X Y Z is its upper corner, and it reaches along X. `hangs` is held along its upper edge, like a banner or washing; `flies` along the side at the pole, like a flag. See castle/banner.sdf and garden/laundry.sdf |
| `pit RADIUS DEPTH` | Opens the ground below the model, such as for the shaft of a well, with water so many meters down. The walls of the shaft are a part of the model and may go as deep as they like. Light fades on the way down, and what is thrown in falls to the bottom. Up to four near the player are open at a time. See well.sdf |
| `grip X Y Z` | The middle of a handle that runs along X. Whoever carries the thing holds it there with a closed hand, and it hangs from it. See lantern.sdf |
| `lid MODEL X Y Z` | Makes a chest: another model is its lid, and X Y Z is the hinge. Make the lid in the place where it lies when shut. Its front is at +Z. See home/chest.sdf |
| `part NAME MATERIAL cell= solid=yes/no` | A shape with one material. `cell` is mesh detail in meters. Things pass through parts that are not solid |

**Shapes** (centered on the origin, axis along Y)

`sphere R` · `box W H D` · `cylinder R H` · `capsule R H` (full length) · `torus RING TUBE` ·
`cone BOTTOM_R TOP_R H` · `prism SIDES R H` (R to the flat side, first side faces +X) ·
`pebble W H D` (a stretched ball) · `rubble W H D SEED` (a broken block; another seed from 1 to 256 gives another block) ·
`log RADIUS LENGTH SEED` (a piece of a trunk along Y, never quite round; with `kind=log` it has bark, and where it is cut one sees its grain) ·
`thatch LENGTH HEIGHT WIDTH THICKNESS FLARE` (a thick roof along X with its ridge at HEIGHT; the lower edge curves outward when FLARE is more than 1) · `boards LENGTH HEIGHT THICKNESS WIDE` (boards along X, side by side in Y, each a little different) · `cask RADIUS HEIGHT BULGE STAVES` (barrel; 0 staves is smooth, for hoops)

**Operators** (work on the shapes indented below)

`union` · `smooth BLEND` (melt together) · `subtract` (first minus the rest) · `intersect` ·
`ring COUNT` (copies around Y) · `shell THICKNESS` · `rough AMOUNT FREQUENCY` (noise) ·
`chips AMOUNT SIZE` (flat broken faces) · `layers AMOUNT THICKNESS` (layers as in slate, across Y). The last two cut into the shape.
`sag AMOUNT LENGTH` (hangs down in the middle, for something LENGTH long along X) · `crooked AMOUNT SIZE` (bends everything a little, as if built by hand).
`swoop AMOUNT LENGTH LOW HIGH` (lifts both ends of a roof, nothing at height LOW and fully at HIGH) · `row N STEP` (N copies along X) · `fieldstone SIZE DEPTH` (builds the shape from round stones with lime between them).
Wood knows which way each box, board or stave grew: along its longest side. So make every beam a shape of its own.
For natural rock: `layers`, in it `chips`, in it a few `rubble`. See rock.sdf and cliff.sdf

**Placement** (after any shape or operator)

`at X Y Z` · `rot X Y Z` (degrees, X then Y then Z) · `scale S` · `round R` (grows by R, rounds corners)

**Plants**

A model is either built from parts or it is one plant. (Things can also be overgrown, see below.) A plant is a recipe that grows: a trunk, generations of
branches, and leaves. It sways in the wind, and only its trunk is solid.

    plant BARK LEAF seed=11
      trunk height=7.6 radius=0.10 wander=3.5
      branches count=26 from=0.26 length=2.1 shape=dome angle=44 bend=-12
      branches count=11 length=0.95 angle=46 bend=-38
      leaves count=11 length=0.062 width=0.05

| Line | Settings |
|---|---|
| `plant BARK LEAF` | Two materials, `kind=bark` and `kind=foliage`. Another `seed` grows another tree of the same sort |
| `trunk` | `height` `radius` `wander` (how crooked, in degrees) `count` (several trunks make a shrub, and up to 300 a tuft of flowers) `spread` (meters between them) `lean` (how far the outer ones lean out), `row` (they stand in a row this long along X, as crops do, and `spread` is half its width) |
| `branches` | One line for each generation. `count` on each parent, `length`, `from`/`to` (place along the parent, 0 to 1), `angle` from the parent, `bend` towards the sky (negative hangs), `wander`, `thick` (radius per meter of length), `shape` even/cone/dome, `flat=yes` (left and right only) |
| `leaves` or `needles` | `count` on each last branch, `length`, `width` |
| `blossoms PETAL along/tips/twigs` | Flowers or fruit, `kind=petal`: up each stem, as a globe on top of it, or on the last branches. `shape` star/rose/bell/ball/ear (grain), `count` for each stem or twig, `size` from side to side, `spread` (meters from the stem), `from`, `petals`, `share` (how many stems carry any, 0 to 1) |

**Overgrown things**

Leaves and blossoms can cover any shape: ivy and roses on a house, a hedge, a cushion of flowers. The first shape is
what they grow on. It is not drawn, so repeat the shape of the part they should cover. More shapes limit where they grow.

    grow ivy green density=1500 length=0.075 width=0.06 depth=0.2 cover=0.9 patch=0.6 seed=4
      box 5.8 5.4 4.8
      pebble 1.9 5.2 1.2 at 2.75 1.3 2.4
    bloom roses pink density=60 size=0.09 shape=rose depth=0.24 cover=0.7 seed=5
      box 5.8 5.4 4.8
      pebble 1.8 5.0 1.2 at 2.75 1.3 2.4

`density` is per square meter, `depth` how thick the layer is, `cover` the share that is covered, and `patch` the size
of its lumps and holes. Such leaves are never solid. See cottage.sdf and the models in garden/ and field/

**Tips**

- Nothing thinner than one `cell` is reliable. `round` should be 0 or at least 2 cells.
- Sharp edges are kept sharp. Avoid surfaces that almost touch: overlap by a cell or more.
- Triangles grow with 1/cell squared. Give small detailed parts their own small cell.
- Weight comes from volume times density, so make crates hollow. The player can lift 45 kg.
- Loose things collide as the hull around their solid parts: hollows are filled in.
- Plants: 20,000 to 100,000 leaves look full up close. Details further away are thinned out by themselves.
- Loop: `axiom check`, then `axiom render --views 4`, look, improve.

## Animals

Models in `content/models/beasts` have bones, and movements that are formulas in `Axiom.Core/Beasts`. They face +Z and
are modeled standing. Look at one with `axiom render content/models/beasts/dog.sdf --act trot --frames 6 --yaw 80`.

| Line | Meaning |
|---|---|
| `coat NAME` | Colors and pattern: browndog, blackdog, graytabby, redtabby, blackcat, redcow, piedcow, browncow, sheep, lamb, pinkpig, saddlepig, pinkpiglet, saddlepiglet, perch, roach, pike, frog, brimstone, peacock, tortoiseshell or white. See beast.hlsl |
| `bone NAME PARENT X Y Z X Y Z fur= thick=` | From where to where a bone goes, `-` is no parent. `fur` is how long the fur is there compared with that of the material, `thick` how thick the body is around it: skin follows the nearest bone in relation to that |
| `mirror` | At the end: repeats all bones and parts whose names end in L on the other side, ending in R |
| `part ... bone=NAME` | A part that follows one bone only, such as an eye |
| `limb X Y Z R X Y Z R` | A round cone between two places, with the radius at each |
| `both` | What is below it, on both sides (X mirrored) |
| `plate THICK X Y X Y ...` | A flat piece with an outline of corners, for fins and wings. `rot 0 -90 0` shows it from the side |

Kinds of material for them: `fur` (with `fur=` its length in meters), `scales`, `fin`, `slick` (wet skin) and `wing`.
