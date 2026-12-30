# Axiom

A math-based 3D engine in C#, and **Hearthlight**, an original living-world RPG being built with it.
Every shape and surface is a formula stored as text. No model or texture files are needed.

![Sunset over hills made of math](docs/sunset.png)

**Status:** milestone 1 of 7. Walk over endless hills, carry a lantern through the night and throw crates around. See [PLAN.md](PLAN.md).

Needs Windows, a Direct3D 12 graphics card and the .NET 11 SDK.

    dotnet run -c Release --project src/Hearthlight

Click to look around, WASD to walk, Shift to run, Space to jump, E to pick up or put down, left click to throw,
wheel to zoom, hold T to pass time. Esc lets go of the mouse, Esc again quits.

To make your own model, see [docs/sdf-format.md](docs/sdf-format.md).
