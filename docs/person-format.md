# People

Everybody in the game is three files in `content/people`:

| File | What it is | Made by |
|---|---|---|
| `NAME.look` | How somebody looks, as text | Hand or an AI |
| `NAME.body` | The mesh with bones, made from the look | `tools/people` in Blender |
| `NAME.person` | What somebody does and says, as text. The player has none | Hand or an AI |

To put somebody in a world, write `person NAME` in the `.world` file, and a `place` for each place in the daily plan.

## .person

    person Alma
    work baker
    mood tired 20-23
    mood glad

    at 5 knead table
    at 18 sit fire-south
    at 21:30 sleep bed-alma

    say hello 5-10: Good morning! The first loaves are nearly done.
    say hello: Hello, traveller.
    say work: I bake for the hamlet. One [oven], five mouths.
    say oven: My grandmother built it.

- `at HOUR ACT PLACE [with MODEL]`: from that hour on. The model is carried on the way there, for example `with market/load-wool`. Acts: stand, sit, sleep, knead, hoe, chop, warm, talk, mend, forge, grind, wipe, pray, write, drink, sell, whet, shop, preach, play, hop, patrol. People find their own way around walls.
- `mood KIND` or `mood KIND 20-23`: how somebody feels, which shows in the walk and the posture. The first line that fits the hour is used. Moods: calm, glad, proud, sad, tired, angry, afraid. What each one does to the body is a line of numbers in `Manner.cs`.
- `say TOPIC: TEXT`: the answer to a topic. `say TOPIC 5-10:` counts only between those hours. The first line that fits is used, so special hours come first.
- A word in `[brackets]` becomes something the player can ask about. It must have an answer in the same file.
- `height 1.10`: for children, the same number as in the `.look` file. Steps, speed and room follow from it.
- `preach TITLE: TEXT`: one line of a sermon. Lines of the same title are one sermon, and every day has another one. Needs `preach` in the plan; bells ring before.
- `hello` is said first, `asleep` when woken, `goodbye` at the end. `name` and `work` can always be asked.

Whoever has `chop` in the plan needs a chopping block (`chopblock`) in front of that place. The halves are gathered and
carried in turn to every place whose name starts with `wood-`: each stands in front of a `wood/rack` and faces it. New
logs come from the place `woodpile`. `knead` needs a `table`, whose trough holds the dough when nobody works.

| Act | Where the place is |
|---|---|
| `forge` | 0.58 m from the middle of a `smith/anvil`, and a second place `forge-NAME` 0.88 m in front of the `smith/forge`, where the iron is heated again |
| `grind` | 0.52 m in front of a `healer/table`, at its mortar |
| `wipe` | 0.60 m behind an `inn/bar` |
| `pray` | 0.36 m from a `church/rail`, whose cushion carries the knees |
| `write` | 0.68 m in front of a `trade/desk` |
| `drink` | On a bench 0.78 m from the middle of an `inn/table` |
| `sell` | 0.72 m behind the middle of a stall. Models named `market/goods-*` show only while somebody sells there |
| `whet` | 0.63 m from a `smith/grindstone`, with a sword |
| `shop` | 1.28 m in front of the middle of a stall |
| `preach` | In a `church/pulpit`. Those who sit in the room listen |
| `play` | `play-1`, `play-2` ...: whoever is at places of the same name plays catch around them, within about 7 m of free ground |
| `hop` | Anywhere. For small children |

A place `lamps-NAME` makes somebody the lamplighter: every `garden/lamp` within 62 m of it is lit before sunset and put out before
sunrise, lamp by lamp, whatever the plan says at that hour. Other lamps and candles go by the clock. None burns by day.

The places `patrol-NAME-1`, `patrol-NAME-2` and so on make somebody a guard, who walks from one to the next in that order while the plan
says `patrol`, and looks around at each. Guards see what is in front of them and not behind a wall, less far at night, and they hear
things fall, splash and creak. They go and look, and speak to a player who does something wrong: `say caught throw`, `caught hit`,
`caught house` and `caught chest` (in a home at night, or at a chest in one), `caught night` (running after half past ten) and
`caught again` (the third time). Every guard needs all six.

Tools are `content/models/tools`; `Crafts.cs` says where they are at each moment. People of different villages live in one
world: all places of one person must be in the same village. Far from the player they are simply where the hour wants them.

The tests check that every place exists, and that everybody gets through a whole day.

## .look

Text such as `man`, `age 66`, `height 1.77`, `hair short04 #9a958c`, `beard full` and `wears tunic #77776a sleeve=0.6`.
Clothes are made in the order they are listed: `trousers`, `boots`, `shoes`, `tunic`, `dress`, `vest`, `apron`, `belt`, `cape`.
`trim=1` on a tunic or dress adds golden embroidery along its edges. Gear goes on top: `strap`, `bracers`, `guard` (left shoulder), `helmet`, `sword` (on the back) and `pouch` (needs a belt).

No two people have the same face. Everybody has about thirty traits (`tools/people/genes.py`): nose, chin, ears, lips, how dark and how red the
skin is. They follow from the name, and `face SHAPE 0.4` adds what you want to be sure of. Who has parents in the village says so:

    child of mira joar       # or 'child of ebba ?' when one of them is not here. Brothers and sisters then share that unknown one
    eyes family
    hair ponytail01 family

Each trait then comes from one parent or from both mixed, one in eight changes a little, darker hair and brown eyes win more often, and
the race lies between. `python tools/people/genes.py` shows how close children are to their parents. Change a parent, and make the children again too.

Copy an existing one. After a change, make the body again:

    blender -b --python-exit-code 1 --python tools/people/make.py -- torvin

This needs Blender 5.3 with the MPFB 2.0.18 add-on and its "MakeHuman system assets" pack. One person takes about a minute and a half. Look at the result:

    axiom.exe render content/people/torvin.body --part body --move walk --time 0.3

`--part` is body, face, hands or legs. `--move` is stand, walk, brisk, run, jump, leap, up, over, wall, swim, tread, or an act. `--mood` sets a mood.

## .body

`BODY`, version 2, then compressed data: a header in JSON (bones, parts, and where their data is) and the numbers. See `Body.cs` and `tools/people/pack.py`.
Movements are not stored. They are formulas in `src/Axiom.Core/People`, so they fit everybody.

## Credits

The body shapes, skins, eyes, hair and shoes come from the [MakeHuman community](https://static.makehumancommunity.org/) through MPFB,
which gives them away as CC0. Thank you! The clothes, beards and movements are our own. MPFB itself is only a tool here, and is not part of the game.
