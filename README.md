# Axiom

A math-based 3D engine in C#, and **Hearthlight**, an original living-world RPG being built with it.
The land, the plants, the houses and all movements are formulas stored as text. Only the people have meshes and pictures, made in Blender.

![The village road](docs/village.png)
![Evening in the hamlet](docs/hamlet.png)
![A talk with the baker](docs/talk.png)
![A forest made of math](docs/forest.png)
![A pond in the evening sun](docs/lake.png)
![A waterfall in the hills](docs/waterfall.png)
![A stream falls into a clear lake](docs/river.png)
![The same land in the rain](docs/rain.png)

**Status:** milestone 3 of 7, the first half. Walk over endless hills, carry a lantern through the night, throw crates around,
and shape the world yourself from inside the game. Trees, grass, stones, sand and mud are grown from formulas,
and react to sun, rain, storm and snow. Lakes and rivers mirror the world, things float in them, and where the land is steep rivers become waterfalls.
The world is 3.5 x 4 km, with seas, mountains, forests, castles and a town in a tree, and a map to find your way (M). North of it lies Aflyn, a village with a church, an inn, workshops and six farms with cows, sheep and pigs. Farmers carry wool, ham, milk and vegetables to its market every morning. Five people live in Grodr, where it begins, with cobbled roads, flower beds and roses that climb over crooked cottages. They bake, hoe, chop wood, mend nets, eat by the fire and sleep, and you can talk to them. In Aflyn 36 people live so far, among them seven children who look like their parents. They go to church in the morning, fill the market until the afternoon and sit by the fire in the evening, while a lamplighter walks from lamp to lamp. Three guards keep the peace: they see and hear what you do. Fires are small simulations of hot gas, and one wind moves smoke, flags, washing, hair, grass and flames. See [PLAN.md](PLAN.md).

Needs Windows, a Direct3D 12 graphics card and the .NET 11 SDK.

    dotnet run -c Release --project src/Hearthlight
    dotnet run -c Release --project src/Hearthlight -- --world home     (another world, without water or people)

Click to look around, WASD to walk, Shift to run, Space to jump, walk into deep water to swim, E to talk, pick up or put down, number keys to ask about something, left click to throw,
wheel to zoom, hold T to pass time. Esc lets go of the mouse, Esc again quits.

**World editor:** press F1. Raise, smooth and paint the ground, draw lakes and rivers, and place, move, turn and scale things. Ctrl+Z undoes,
Ctrl+S saves, F1 plays from where you are. Models in `content/models` reload as soon as you save them.

![The world editor](docs/editor.png)

To make your own model, see [docs/sdf-format.md](docs/sdf-format.md). To make your own people, see [docs/person-format.md](docs/person-format.md),
which also says whom to thank for the bodies.
