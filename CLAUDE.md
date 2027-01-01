# Axiom engine and Hearthlight game

Math-based 3D engine (C# 15, .NET 11, SDL3 GPU) and an original living-world RPG. Roadmap: PLAN.md.
The game is original: no names, characters, maps, text, art or music from other games.

## Commands
- Build: `dotnet build -c Release`   Test: `dotnet test -c Release`
- Tool: `src/Axiom.Tool/bin/Release/net11.0/axiom.exe check|render <file.sdf> [--out f.png --size 512 --views 4 --yaw --pitch]`
- Game: `src/Hearthlight/bin/Release/net11.0/Hearthlight.exe`; options are listed at the top of its Program.cs
- See a change without a window: `Hearthlight.exe --shot out/a.png --time 18 --yaw 75 --play walk|run|prints|carry|throw|edit|ground|water|swim|talk|jump|lantern|climb-fence|climb-rock|upstairs|downstairs|chest --weather rain --seconds 3 --turn 150` (`--turn` looks back afterwards, `--watch torvin` looks at a villager)
- See a movement: add `--frames 12 --from 1 --turn 80 --world nowhere` for pictures side by side, drawn as in play. `--mood sad` works too

## Map
- `src/Axiom.Core` shapes and plant recipes (`Sdf/`), mesher and plant growing (`Meshing/`), PNG, camera, terrain, water, daylight, weather, world files and undo (`World/`). No GPU code here.
- `src/Axiom.Core/People` bones, bodies and all movements as formulas (`Gait`, `Acts`, `Swimming`, `Leaping`, `Climbing`, mixed by `Mover`). `Manner` is what a mood changes. `PersonCard` reads .person files.
- `src/Axiom.Core/Beasts` bones and movements of animals: `BeastGait`, `BeastActs`, `FishSwim`, `FrogStance`, `Flutter`. `src/Axiom.Sim/Wild` what they do: `Wildlife` owns `Waterlife`, `Shorelife` and the `Pet`s; `Herd` in the game draws them.
- `src/Axiom.Render` everything SDL3 and HLSL. SDL types must not leak out of it.
- `src/Axiom.Sim` Jolt physics, walking, swimming, floating, carrying, villagers (`Village`, `Villager`, `Paths`), `GameWorld`. No graphics or sound; Jolt types stay inside.
- `src/Axiom.Audio` sounds from formulas (`Synth`), `Mixer`, `Speaker`.
- `src/Axiom.Tool` command line (`check --parts` counts triangles). `src/Hearthlight` the game and its editor (`Editor` tools, `EditorPanel` ImGui).
- `content/models/*.sdf` models; format in docs/sdf-format.md. `content/worlds/*.world`; format in docs/world-format.md.
- `content/people/*` looks, bodies and cards (98 MB); docs/person-format.md. Bodies are made by `tools/people` in Blender with MPFB, never by hand.

## Conventions
- Meters, Y up, right-handed. Triangles counter-clockwise from outside. Colors linear inside, sRGB in files.
- Structs and HLSL blocks must match: `FrameUniforms` common.hlsl, `ViewUniforms` vertex.hlsl (its `Above` is in both), `SurfaceUniforms` building.hlsl, `TileUniforms` grass.hlsl, `PushUniforms` vertex.hlsl, `WaterUniforms` waves.hlsl, `MistUniforms` mist.hlsl, `LensUniforms` haze.hlsl, shrink.hlsl and lens.hlsl. `Swell` is written twice: Water.cs and waves.hlsl. So is the number of ripples: `Wake.Most` and `Ripples`.
- Walls and boulders (`Rocks`) and loose stones (`StoneField`, one mesh per 16 m) come from the shape of land and water, waterfalls from river levels (`Waterfalls`, drawn by `FallingWater`). Neither is stored in world files.
- Movements plan where hips, hands and feet are (`Stance`) and only then bend the limbs (`Pose.Reach`). Mix stances, not poses, or feet slide.
- A step has four moments, an eighth of a stride apart: contact, down (lowest), passing, up (highest). Keep them when changing `Gait`.
- Whoever moves `Stride` or prints feet passes the same `Manner` as the pose, or feet slide.
- `Feeler` finds with rays what can be climbed, `Climber` moves the body, `Climbing` poses it. The way of the feet is `Climbing.Way`. Physics rests meanwhile.
- The sword hangs on the joint `Cape` (`Hanging`). ClimbTests measures that it stays clear of the arms.
- `Vertex.Data` on people means 3 bones with weights, blood, beard and openness; pictures have their own vertex stream. See person.hlsl.
- A static model named `*-roof` has the `room` below it. `Room.Holds` and `RoomAt` in common.hlsl must match. Shaders set `Here`: indoors there is no weather, little sky, and only lamps of the same house. One named `*-door` opens by itself (`Doors` in Axiom.Sim).
- Houses are made of pieces in `content/models/house` (`use`), and have three models: walls, `-roof` and the door. The `form` of the roof is in both files and must match.
- Every beam ends in a wall, a post or another beam. In the houses the parts `inside` (posts, wall beams, joists) and, in the roof, `posts` and `spars` (rafters that follow the thatch to the ridge) do that; `like under` cuts them off at the roof.
- Floors above are reached by a `Rise`: `stairs` (a slope in `BakedModel.Solid`) or `ladder` (`Ladder`, taken by `Climber`). `Paths` has one `Floor` for the ground and one for each rise. Every upper floor needs one; UpstairsTests walks them all.
- Stairs have one step for every 0.234 m (`Rise.Steps`, as many as treads in house/stairs.sdf). Bodies glide over a slope, but feet stand on the steps: `Stairs.Height`, `GameWorld.FootingAt` and `Stepping`. `Stairs.Lead` brings people to the middle. A ladder has a rung every `Climbing.Rung`. FootingTests measures soles.
- Under a roof, keep 0.35 m free between railing and thatch, or nobody gets past the stairs. A place on an upper floor has its height in `above`.
- Furniture is in `content/models/home`, one thing each, and stands 0.10 above the ground in houses. A model has at most one `light`.
- A model with a `lid` line is a chest (`Chests` in Axiom.Sim): the lid is a model of its own, turned around its hinge. Leave 0.3 m behind it.
- A model with a `grip` line hangs from the closed hand (`Pose.Palm`, `Folk.Hang`), everything else is carried in front.
- Animals: `axiom render content/models/beasts/dog.sdf --act trot --frames 6`. Paws on the ground move back as fast as the body goes ahead (BeastTests). Fur is drawn in layers by beast.hlsl; colors belong to the `Coat`.
- Wild animals follow from the place alone (`Chance.At`, never `HashCode`), live only near the player and are not saved. Dogs and cats are `animal` lines and walk by the same `Paths` as people.
- A door model may reach along -X: the other leaf of a double door. `Doors.Between` keeps the camera on the side of the player.
- The barn (`barn`, `barn-roof`, pieces in `content/models/barn`) has four stalls, a coop and a loft, ready for cows and chickens. BarnTests walks into each.
- `Chopping` and `Kneading` (Core/People) say where axe, logs, hands and dough are at each moment; `Woodcutter` (Sim) turns that into wood that splits, is gathered and delivered. The dough bends in vertex.hlsl (`Knead`) by the numbers of `Dough`.
- `Breakers` in waves.hlsl moves the edge of the water; the sheet lies 1.5 cm above the sand up to `Shoreline.Reach`. `Silt` are clouds of mud, `mud` in a world file is how muddy all water is.
- Seasons: `Year` holds all curves over the year (0 is the first day of spring), `Climate` makes temperature, snow, frost, ice and dry grass out of them, and `Nature` is what shaders get (`Plants`, `Cold`, `Strewn`, `Ripe` in common.hlsl and vertex.hlsl). None of it is saved: `Climate.Settle` lives through the months before. Set the weather on the map, not on the world, or `Restart` changes it back.
- Pictures of seasons: `--season winter --part 0.5 --weather sunny|changing`. In the game Shift+T lets days fly by.
- Leaves fall when `Material.Sheds`; `autumn=` in .sdf is the color they turn to, `autumn=green` stays. Petals have `season=blossom|fruit`. `Sheds` in vertex.hlsl drops single leaves, also in the shadows. Fallen leaves are litter.hlsl; where trees stand is in `GroundGrid`.
- Ice: `Ice.Thickness` (Climate.cs) and `IceThickness` (ice.hlsl) must match. `IceSheet` makes it solid around the player, and only `GameWorld.IceAt` tells where (ask nothing else, or somebody hangs in the air at the edge); `Floor` opens ways over it, `Floating.Open` is the water that is not covered. Only still water freezes.
- Breath, vapor over streams, smoke and mist are all mist.hlsl, told apart by `Ways.z`. Breath shows only outdoors (`Scene.BreathsOutdoors`). Each kind is a draw call of its own.
- Animals follow `Climate.Mildness` (without day and night) for sleep and `Temperature` for the moment: `PetNeeds`, `Frog.Winter`, `Butterfly.Away`.
- Windows (`Pane`) are drawn after water by `GlassLayer`, pane by pane from far to near, with flames in between. They cast no shadow, so the sun shines in. Look is in glass.hlsl.
- Only a lamp outdoors or in the player's own house casts shadows. Furniture casts them only there.
- `FromAbove` draws roofs, ground and water from straight above into layer 3 of the sun maps while it is wet or snowy. `Open` in light.hlsl asks it whether rain reaches a place, and splashes (rain.hlsl) take their height from it. Rings in puddles and lakes are `Rings` in ground.hlsl.
- A wagging dog moves only its tail (`BeastStance.Wag`); the rump gives way by one degree, and the back takes that out again. BeastTests compares it to a dog that stands still.
- Water lilies are formulas (`LilyShapes`, lily.hlsl), grow by `Lilies` and drift by `Lily.At`, which frogs use too. A model added with a number of its own finds it in the first byte of its data (`Scene.Add(..., own, true)`).
- Currents: `FlowRipples` turns its pattern into the stream in steps, never smoothly, or it becomes spirals. White water comes from shallow fast places (`riffle`) and behind what stands in the stream (`Trail` in behind.hlsl), not from the speed alone.
- A `WaterBody` is one lake, or one stream between two lakes. Each can have its own mud (`GroundTile.Mud`, `m` lines, editor tool Mud, `--mud 0.9` for pictures); `WorldMap.MudAt` tells it. In water meshes the length of the normal says how much muddier it is.
- `SdfNode.GrainAt` tells which beam, board or stone a place is on. `BakedModel.Grained` stores it per triangle, building.hlsl draws it. New shapes with pieces override it.
- Thatch is a solid body plus loose straw: `grow` with `leaf=straw`. Straw casts no shadow.
- Finished models and shaders are kept in `model-cache` and `shader-cache` next to the program. They notice changes by themselves.
- `MaterialKind` numbers are used in surface.hlsl. `Vertex.Data` means paint and nearby water on ground, flow, depth, wildness, fall and rapids on water (see `Waters.Build`; in calm water fall holds the distance to the shore, `Shoreline`), and shade and sway on plants.
- Shaders return light through `Finish`, which squeezes it below 1. `Lens` turns it into the picture: dark corners, sunbeams, glow, colors.
- Leaves and blossoms that cover a shape are a `Growth` (`grow` and `bloom` in .sdf files), those on a plant are `Blossoms`.
- Paint has seven kinds, one byte each. Cobble and field, the last two, move to bytes 6 and 7 in ground vertices because byte 5 is water nearby. That is full.
- Ridges of a field run along X with a crest on every 0.75 m of Z (`Ploughed` in ground.hlsl). Crops in `content/models/field` are 2 m of one row.
- Footprints (`Traces`) are a height field of 32 x 32 m around the player that wraps around; `Soil.At` says how a ground behaves. `Print` in ground.hlsl draws it. They are not saved.
- Plants make way for people through `Trail`, `Pushes` and `Yield` in vertex.hlsl. How far is `GpuModel.Give`.
- Leaves nearby are rough frames (`LeafBlade`); leaf.hlsl cuts out the shape. Every outline there must fit inside the frame.
- Grass height comes from `GroundGrid` (far from paths is wild) and `Wildness`; its flowers are in flowers.hlsl. Flames are in flames.hlsl.
- `Gait.StrideLength` and `Gait.Landing` are used by feet, step sounds and footprints alike.
- Every change to a `WorldMap` goes through `WorldEditor`, or undo breaks. A `GroundTile` in use is never modified.
- The simulation runs in fixed 1/60 s steps and must stay repeatable. Game rules go in Axiom.Sim, with a test.
- Create nothing from Jolt before `Foundation.Init` (see `Physics`). Hold on to settings and shapes until Jolt has read them (`using`, `GC.KeepAlive`), or it crashes now and then.
- Maps are drawn by `Chart` (Core/Charts) from the world itself: `Land` asks for heights, water and paint, `Symbols` draws trees, hills and houses, `Letters` is our own handwriting. `MapView` shows them (key M), `axiom map x.world --style survey --meters 120` saves one: the quickest way to see what a world looks like. Names are `name` lines.
- `hearthland.world` is the world of the game (3.5 x 4 km, Grodr at the origin); `valley.world` is the village alone, used by tests. `Core/World/Lands`: `LandPlan` reads `land` lines, `LandShape` is the ground as a formula (coarse 16 m grid plus noise), `LandTiles` makes ground tiles when asked. They are never saved; a tile changed by hand hides the planned one, so roads must be painted there too.
- Far away `Horizon` draws 256 m blocks of `FarLand` instead of chunks, and forests as one sheet (`MaterialKind.Canopy`). Only things nearby are drawn and get rooms (`Game.FindNear`).
- Aflyn is a village for 200 people who do not live there yet: 48 houses, six farms, church, inn, smithy, hall of the elders, workshops with signs. Houses with other walls (`red-house`, `turf-house`, `brick-house`) have the rooms of the cottage or farmhouse. AflynTests counts beds and walks to each.
- Build on a `land plot` line: it levels the ground for one building. Walkers climb 0.35 m and ways only 0.25 m, so a floor higher above the ground than that closes the house.
- Every village and farm has ways of its own (`Quarters`), made in the background when the player comes near. `Village.Ways` are those of the first, Grodr. People belong to the village of their places; while the player is far away they `Doze`: no ways, only the right place for the hour.
- `Crafts` (Core/People) is the work at anvil, mortar, bar, altar and desk, and where each tool is (`Acts.Shaft.Place`); `Smith` (Sim) brings the iron back to the coals. `axiom render ragna.body --move forge --time 0.5` shows it with tools. `Paths` has squares that do not turn with houses: StairAngleTests tries all directions.
- The market of Aflyn: `at 6 sell stall-liv with market/load-milk` in a card lets somebody carry a model on the way (`Villager.Load`), `Market.Sell` is the movement, and `market/goods-*` are drawn only while `Village.Sells`. Everybody of a village must live within `Quarters.Largest`.
- Aflyn's daily life: `Service` (bells, sermon), `Tag` (children playing catch), `Lamplighter` and `Lamps` in Axiom.Sim. A model with a `light` but no embers or large fire is a lamp, and `GpuModel.Dark` draws it unlit. Ask `Lamps.Burns`, never the hour. SquareTests covers all of it.
- Children: bodies are 1.70 m tall in the file (`PersonCard.Grown`) and drawn at `Size`. Plan movements at full size and use `Motion.For(size)`.
- Fires from 5 cm wide are gas worked out by `Blaze` (Core/World, 32 x 32 x 52 cells), beside the game in `FireLayer`, and looked through in flames.hlsl. Look at one with `axiom render content/models/campfire.sdf --views 1`. Candles are still noise.
- Tests with whole villages take their models from `Repo.Baked`, which keeps them beside the tests.
- Roads run straight over their bridges, and `LandShape.IsInTheWay` keeps boulders off them (MarketTests).
- Layers of a wall (logs and plaster) need 4 cm between them, or they show through each other. Cloth thinner than its `cell` gets holes.
- `Regions` knows which squares of `Paths` hang together: a goal in a closed corner behind a bed moves to the nearest square with room, and nobody searches for a way that does not exist.
- Herds (`herd` lines, `Grazer` and `Pasture` in Sim/Wild) graze, rest and keep apart inside their rectangle, without `Paths`. The young stay near their mother. Pigs root (`BeastActs`, `CattleActs`) and wallow when it is warm.
- Castles and towns are pieces in `content/models/castle` and `content/models/town`, each below 25 m: physics loads a thing with the chunk of its middle. The height of a bridge follows the banks, not the river bed. LandTests walks over every bridge and through every gate.
- On a map of kilometers `Landmarks` draws castles, roads and forests from the plan instead of single trees.
- Files under about 300 lines. Warnings are errors. Tool output stays short.
- Look at a render before calling a visual change done. Water too: from below a slope, and after `--seconds 300`. Pictures go in `out/` (ignored by git).
