# The .world format

A world is the height formula plus everything done by hand. The file holds only the handmade part, as text.
The editor (F1 in the game) writes it. You can also edit it by hand or let an AI write it.

    world home
    hour 17.2
    start 0 0
    thing lantern at -2.6 0.12 0.9 turn 23 scale 1 loose
    cleared 12 -5
    ground 0 -1
      h 12 30 150 420 150
      p 12 30 ff ff0000

| Line | Meaning |
|---|---|
| `world NAME` | Name of the world |
| `hour H` | Hour of the day at the start, 0 to 24 |
| `season KIND PART` | spring, summer, autumn or winter at the start, and how much of it has passed, 0 to 1. Snow, ice, leaves and dry grass follow from the days before, so none of that is kept in the file |
| `season-days N` | How many days a season takes. 4 when left out |
| `weather KIND` | sunny, cloudy, rain, storm, snow, or changing: then fronts come and go by themselves and bring what fits the season. Sunny when left out |
| `start X Z` | Where the player starts, in meters |
| `thing MODEL at X ABOVE Z turn DEGREES scale S loose/fixed` | A model from `content/models`. `ABOVE` is the height of its origin over the ground, so it follows the ground. Loose things can be pushed and carried |
| `mud NUMBER` | How muddy lakes and rivers are, from 0 (a clear mountain lake) to 1. 0.85 when left out |
| `place NAME at X ABOVE Z turn DEGREES` | A spot where people do something, and which way they face there |
| `name KIND at X Z turn DEGREES TEXT` | A name on the map. The kind is town, farm, water, wood, hill or land, and says how it is written. The text may have spaces |
| `person NAME` | Somebody from `content/people` lives here. See [person-format.md](person-format.md) |
| `animal NAME COAT at X Z turn DEGREES` | A dog (browndog, blackdog) or cat (graytabby, redtabby, blackcat) and where it sleeps. In a barn or out of doors, never in the room of a house. Fish, frogs, water lilies and butterflies come by themselves where water and flowers suit them |
| `herd NAME COAT COUNT at X Z size WIDTH DEPTH turn DEGREES` | Cows (redcow, piedcow, browncow), sheep or pigs (pinkpig, saddlepig) and the ground they live on, which should have a fence. Every fourth cow is a calf. Sheep have lambs, and after each sow come six piglets. Grass is short there |
| `land ...` | A whole land in a few lines, see below. Without them the land is endless hills |
| `cleared X Z` | The tree or rock that grows by itself in this 8 m cell is removed. Stones along water and on cliffs have 2 m cells, with 16777216 added to X |
| `ground X Z` | Starts the changes to one 64 m chunk |
| `h ROW COLUMN values...` | Millimeters added to the height formula, one value per meter |
| `p ROW COLUMN values...` | Paint in hex, two digits each for field, cobble, mud, meadow, sand, rock, earth: `ff` is earth, `ff0000` is sand, `ff00000000` is mud, `ff0000000000` is cobble, and with two more zeros it is ploughed field, whose ridges run along X with a crest on every 0.75 m of Z |
| `w ROW COLUMN values...` | Height of a water surface in the world in millimeters. 0 is dry. It continues a few meters into the banks, below the ground |
| `f ROW COLUMN values...` | Flow of that water in hex, two digits for Z, then two for X, each a signed byte with 32 per m/s |
| `m ROW COLUMN values...` | How muddy that water is in hex: 0 is like all water in the world (`mud`), 1 is clear and `ff` as muddy as can be. The editor sets it for a whole lake or stream (tool Mud) |

Lakes and rivers are easiest to draw in the editor, which also shapes their beds and banks (`WaterShaper`).

Run another world with `Hearthlight.exe --world NAME`. A new name starts an empty one.

If the game closes with unsaved changes, they are kept in `NAME.world.unsaved`. Rename it to `NAME.world` to use it.

## A planned land

`land` lines say what a land looks like from above, and formulas make the ground out of them: hills that fit to the water,
ridges, ragged shores, trees and roads. Nothing made from the plan is saved, and whatever is changed by hand lies on top.
All places are pairs of X and Z in meters. Outlines are rounded off by themselves, and heights are those of the world.
`hearthland.world` is the example.

| Line | Meaning |
|---|---|
| `land sheet X Z X Z` | The corners of the map in the northwest and the southeast |
| `land old X Z RADIUS` | Here the endless hills stay as they were, for a village that was built on them |
| `land sea LEVEL DEPTH X Z X Z...` | A sea with its outline. `lake` is the same with narrower banks |
| `land island X Z RADIUS` | Dry land in a lake |
| `land river WIDTH DEPTH RISE X Z...` | From the source to the mouth. RISE is how far a source that is not in a lake lies above the mouth. The land gives way, so that it always runs down |
| `land peak X Z HEIGHT RADIUS` | A mountain. Those that stand close together become a range |
| `land wood THICK NEEDLES X Z...` | A forest: how thick it is and how many of its trees are pines, both 0 to 1 |
| `land field X Z...` | Ploughed land |
| `land yard KIND X Z...` | Worn or paved ground: earth, cobble, mud or meadow |
| `land road earth WIDTH X Z...` | A road, also `cobble`. Trees keep away. It stops at water, where a bridge must be placed |
| `land plot X Z WIDTH DEPTH TURN` | Ground leveled for one building, as high as the land there is on average |
| `land site X Z RADIUS LIFT` | Level ground without trees for a village. LIFT makes a hill for a castle |

## Maps

    axiom map content/worlds/valley.world --out map.png
    axiom map content/worlds/valley.world --out survey.png --style survey --x 0 --z -10 --meters 120

The first is the parchment of the game, the second the map of the editor: heights in meters, a grid, the way water runs and,
up close, the walls of houses and every `place`. North (-Z) is up. Everything except the names is drawn from the world itself.
