# Axiom

A math-based 3D engine in C#, and **Hearthlight**, an original living-world RPG being built with it.
Every shape and surface is a formula stored as text. No model or texture files are needed.

![A forest made of math](docs/forest.png)
![The same land in the rain](docs/rain.png)

**Status:** milestone 2 of 7. Walk over endless hills, carry a lantern through the night, throw crates around,
and shape the world yourself from inside the game. Trees, grass, stones, sand and mud are grown from formulas,
and react to sun, rain, storm and snow. See [PLAN.md](PLAN.md).

Needs Windows, a Direct3D 12 graphics card and the .NET 11 SDK.

    dotnet run -c Release --project src/Hearthlight

Click to look around, WASD to walk, Shift to run, Space to jump, E to pick up or put down, left click to throw,
wheel to zoom, hold T to pass time. Esc lets go of the mouse, Esc again quits.

**World editor:** press F1. Raise, smooth and paint the ground, and place, move, turn and scale things. Ctrl+Z undoes,
Ctrl+S saves, F1 plays from where you are. Models in `content/models` reload as soon as you save them.

![The world editor](docs/editor.png)

To make your own model, see [docs/sdf-format.md](docs/sdf-format.md).
