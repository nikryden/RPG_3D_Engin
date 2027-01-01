# Plan: a math-based 3D engine and an original living-world RPG

Working names (placeholders, check availability before publishing): engine **Axiom**, game **Hearthlight**.

## 1. What we are making

An **original** game with its own world, name, characters, story, maps, art and music. What we carry over
is the *design spirit* of the classic open-world RPGs:

- One seamless world. Houses and caves are part of it, with no loading screens.
- People have lives: they sleep, work, eat, open the shop and react to what you do.
- Everything is a real object. If you can see it, you can move, stack, open, use, burn or steal it.
- Systems combine: grain -> flour -> dough -> bread, using the same rules everywhere.
- Exploration and conversation matter as much as combat. No quest-marker hand-holding.

No names, maps, text, data files, sprites or music from Ultima go into this project. Owning a copy of the
game gives the right to play it, not to redistribute its content. An original world also means the game
can be released, or sold, later.

## 2. The core idea: author in math, draw triangles

Every shape is a **signed distance function** (SDF): a small tree of primitives (sphere, box, capsule...),
operators (smooth union, subtract, repeat, bend) and noise. That tree is the source of truth.

    SDF tree (text) -> mesher -> triangles + LODs -> renderer
                                                  -> physics collider
    glTF file (optional) -------------------------^

Why not ray-march the SDFs directly on screen? Cost then grows with scene complexity, and a village full of
objects gets slow. Baking to meshes keeps the GPU fast, gives physics its shapes, and lets imported models use
the same path. Baked results are cached by content hash, so each shape is meshed only once.

Surfaces are math as well: materials are shader functions (wood grain, stone, cloth) with parameters, not
image files. Sound effects and music can be synthesized. All of these also accept real files.

## 3. Technology

| Area | Choice | Why |
|---|---|---|
| Language | C# 15 / .NET 11 | Your preference, and already installed. Union types suit SDF trees. |
| Window, input, GPU, audio out | SDL3 through `ppy.SDL3-CS` (MIT) | One dependency covers four needs. Direct3D 12 on Windows; Vulkan and Metal later. |
| Shaders | HLSL compiled by DXC (`Vortice.Dxc`, MIT) | Standard language. Can also target Vulkan. |
| Physics | Jolt through `JoltPhysicsSharp` (MIT) | Rigid bodies, characters, ragdolls. Fast and multithreaded. |
| Scripts | C# compiled by Roslyn, hot reload | Same language as the engine, real compiler errors, well known to AI. |
| Editor UI | Dear ImGui (`ImGui.NET`) | Quick to build tools with. The game's own UI is separate. |
| Import | `SharpGLTF` (MIT), WAV/OGG | Optional assets. |
| AI access | Command line first, MCP server on top | Claude Code, or another agent, drives the engine directly. |

**Main trade-off:** SDL3's GPU API is far less code than raw Vulkan or Direct3D 12, but it has no ray tracing
or mesh shaders. We need neither to start, since procedural materials use few textures. All GPU calls stay
inside `Axiom.Render`, so replacing the backend later touches one project.

**Proven in M0:** SDL3, DXC and .NET 11 work together on Direct3D 12.

## 4. Structure

    src/Axiom.Core      math, SDF, meshing, noise, world data   (no GPU, fully testable)
    src/Axiom.Render    SDL3 GPU, shaders, materials, lighting, window and input
    src/Axiom.Sim       physics, entities, scripts, NPC schedules
    src/Axiom.Audio     synth, mixer, 3D sound, voice
    src/Axiom.Tool      command line and MCP: validate, bake, render to PNG, run tests
    src/Hearthlight     the game + in-game editor (F1)
    content/            models, materials, scripts, world: all text
    tests/

Rules that keep it fast and simple:

- Fixed 60 Hz simulation, rendering interpolated. Seeded randomness, so tests are repeatable.
- World split into 64 m chunks, positions relative to the chunk, so a large world keeps its precision.
- Meshing and loading run on worker threads. No per-frame allocations in hot paths.
- Everything in `content/` is readable text: easy to diff, edit by hand and generate with AI.

Target: 1440p at 120 fps on your RTX 5060 Ti, and 1080p at 60 fps on much older cards.

## 5. How each requirement is met

- **Edit the world by hand.** The editor runs inside the live game (F1). Sculpt, paint, place, move, undo, save.
  Terrain is a math function plus your saved edits, so regenerating never destroys manual work.
- **No assets needed, but possible.** Any model, material or sound can be a formula *or* a file, referenced by
  the same id. Replace one with the other at any time.
- **Voice, effects, music.** Dialogue lines have ids; a recording with that id plays, otherwise text only.
  Text-to-speech is a plug-in. Music is layered and follows place, time and danger.
- **Real physics.** Mass comes from volume x material density. Doors hinge, barrels roll, stacks topple.
  Distant objects sleep.
- **AI scripting.** An agent writes a C# script, the tool compiles it, runs its test in a headless world and
  returns the errors. Scripts are trusted code: mods from strangers will need a sandbox first.
- **AI modeling.** An agent writes an SDF model, the tool validates it and renders a PNG from several angles,
  the agent looks and improves. No 3D software involved.
- **NPC minds.** Schedules + needs + utility scoring: cheap, offline, debuggable. LLM conversation may be an
  optional extra later, never a requirement.

## 6. Milestones

Each one ends in something you can run. We do not start the next until the current one works.

| # | You can... | Contains |
|---|---|---|
| **M0 Spark** (done) | See a math-made lantern lit in a window, and orbit around it | Window, SDF -> mesh, shader, light, `render` to PNG, tests |
| **M1 Walk** (done) | Walk over hills at sunset and throw crates around | Terrain chunks, sky and day cycle, shadows, Jolt, character, first synth sounds |
| **M2 Shape** (done) | Build a small place yourself, save it, reload it | In-game editor, sculpt, paint, gizmos, undo, model hot reload |
| **M2b Nature** (done) | Walk through a real-looking forest in any weather | Grown trees, grass blades, layered ground, wind, rain, snow |
| **M2c Water** (done) | Swim in a lake and watch a crate drift down a river | Lakes, rivers, waterfalls, reflections, refraction, currents, floating, water sounds |
| **M2d Rock** (done) | Stand below a cliff with a high waterfall | Layered and broken rock, moss, cliffs, scree, river stones, free-falling water |
| **M2e Close up** (done) | Look closely at a shore, a fall and a swimmer | Every stone on the ground, gravel, clods of mud, thick falls, rapids, wakes |
| **M3a People** (done) | Follow a villager through the day and talk to everybody | Real bodies from Blender, walking and working from formulas, daily plans, finding the way, talking, houses |
| **M3a+ Lush** (done) | Walk down the village road and look around | Cobbles, flower beds, climbing roses, sagging thatch, smoke, soft light and haze, embroidered clothes and gear |
| **M3a++ Field** (done) | Walk between the rows south of the fire | Ploughed ground as a paint, and crops that stand in rows: barley, cabbage, turnips, beans, pumpkins |
| **M3a+++ Alive** (done) | Walk over sand, through barley and into a rose bush | Footprints that press and slide, plants that make way, oak and beech leaves, high meadows with flowers, a new walk and sprint, real flames |
| **M3a4 Moving** (done) | Sprint, jump a fence, climb a mountain and look sad | Walk and sprint in four clear moments, moods, breath, climbing over, up and along rock, a sword that swings, snapshots |
| **M3a5 Houses** (done) | Walk around three different houses at noon and after dark | Swooping roofs of loose straw, old beams with real grain, field stones, worn plaster, leaded windows that light up, doors that open, a market table, barrels |
| **M3a6 Indoors** (done) | Follow somebody home at night and climb up to the bedroom | Dirty leaded glass to look through, plank floors, stairs, a ladder, hearths and stoves, kitchens, people who sleep upstairs |
| **M3a7 Repairs** (done) | Walk up all stairs, open a chest, stand on a porch in the rain | Deeper houses with room for stairs, feet on every step and rung, beams that hold each other up, chests that open, roofs that keep rain off, splashes and rings |
| **M3a8 At work** (done) | Watch Torvin split wood and carry it to the houses, then wade into the lake | A lantern that hangs in the hand, logs with bark and rings that split in two, wood racks that fill up, dough that is folded and pushed, waves that run up the beach, muddy water, mud stirred up by feet |
| **M3a9 Animals** (done) | Stand still by the lake, follow a dog on its round, open the barn | Fish that swim in shoals, frogs, butterflies, water lilies, dogs and cats with fur and a will of their own, a red barn with stalls, coop and hay loft, ready for cows and chickens |
| **M3a10 The land** (done) | Walk from Grodr to the tree town of Tyrgs with the map in your hand | The player's own map as a world of 3.5 x 4 km: seas, lakes, rivers, mountains, forests and roads from a short plan, castles, a church, bridges, and a view to the horizon |
| **M3a11 Aflyn** (done) | Walk through a village for 200, sit by the fire of the inn, count lambs on a farm | 54 homes with a bed for everybody, a church to walk into with its graves, an inn with guest rooms, smith, alchemist, healer, workshops, the hall of the elders, six farms with cows, sheep and pigs |
| **M3a12 Neighbors** (done) | Sit in on the council of Aflyn at eleven, watch the smith, and ask everybody about the dream | Seven people with homes, days and talk: three elders, priest, smith, healer, innkeeper; new work at the anvil, mortar, bar, altar and desk; several villages that live side by side |
| **M3a13 Market** (done) | Watch farmers carry wool, ham, milk and vegetables to the square of Aflyn, and go home with empty baskets | Four farmers and a weapon maker, five stalls with goods, carrying on the way, selling and sharpening |
| **M3a14 The square** (done) | Hear the bells at seven, sit in on a sermon, walk over the full market, watch the children play catch, and follow the lamplighter at dusk | 21 more people, seven of them children from 3 to 14; sermons; lamps that burn only at night and a lamplighter; fires whose gas is simulated |
| **M3a15 One wind** (done) | Watch flags, smoke and hair follow the same gust, look down a well, throw something on the square and meet the guard | One wind field for everything, simulated cloth and flags, chimneys that follow the fires below them, firelight with the color of its heat, deep wells, food and wool that look edible and warm, three guards who see and hear, faces that run in families, hair with a real shine |
| **M3b Live** | Spend a full day in a hamlet of about 5 people | Scripts, containers, inventory, bread chain, save game |
| **M4 Create** | Ask an AI for "a crooked windmill" and place it | MCP server, model and script workshop, material library, glTF import |
| **M5 Sound** | Hear the place: voices, wind, layered music | Mixer, 3D sound, music system, voice lines, TTS plug-in |
| **M6 Adventure** | Play a one-hour original story | Combat, companions, quests, crime and reputation, magic |
| **M7 Scale** | Cross a large world without a loading screen | Streaming, LODs, GPU culling, better lighting, Windows installer |

**M3 is the real test.** If one hamlet is fun, a bigger world is mostly content. If not, we fix that before
building more. Quests and magic stay out until then. The large map came
earlier, because its ground is a formula; the other towns still need people.

### M0 in detail

1. Solution with `Core`, `Render`, `Tool`, `Hearthlight` and `tests`. Git with a sensible `.gitignore`.
2. Smoke test: SDL3 window + DXC shader + one triangle. Settles the package risk first.
3. SDF: 6 primitives, 5 operators, a text format, and a mesher with normals.
4. Renderer: depth, sun, ambient light, one procedural material, orbit camera.
5. `axiom render lantern.sdf --out lantern.png`: what lets an AI check its own work from day one.

Done when: the tests pass, the lantern shows at over 120 fps, and the PNG matches the window.

## 7. Token discipline

- Buy the hard parts (physics, windowing, compiler), write only what is unique (SDF, world, simulation).
- Files under about 300 lines, one job each, so an agent reads little to change something.
- A short `CLAUDE.md` with commands and conventions, so sessions do not rediscover the project.
- Tools print short results: "ok" or the first errors, never full logs.
- Low-resolution renders for checking shapes, full resolution only when it matters.
- One milestone per session, committed at the end, with the next starting fresh from this file.

## 8. Biggest risks

| Risk | Answer |
|---|---|
| Building an engine forever and never a game | Every milestone is playable; engine features only when the game needs them |
| Characters are hard with pure math | Start stylized: SDF body parts on a simple skeleton. glTF characters are the fallback |
| Sharp edges get rounded by meshing | Edge-preserving mesher (dual contouring) if the simple one is not good enough |
| Native C# bindings are young | Each sits behind one project and can be replaced |

## 9. Defaults, easy to change now

- **Camera:** free orbit, from high overview down to over-the-shoulder; it stays in the room when you go inside.
- **Look:** stylized and painterly with strong light, not photorealistic. It suits math-made shapes.
- **Mode:** single player.
