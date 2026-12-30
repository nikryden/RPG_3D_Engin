# Axiom

A math-based 3D engine in C#, and **Hearthlight**, an original living-world RPG being built with it.
Every shape and surface is a formula stored as text. No model or texture files are needed.

![A lantern made of math](docs/lantern.png)

**Status:** milestone 0 of 7. A lantern is meshed, lit and shown in a window. See [PLAN.md](PLAN.md).

Needs Windows, a Direct3D 12 graphics card and the .NET 11 SDK.

    dotnet run -c Release --project src/Hearthlight

Drag to turn, wheel to zoom, Esc to close. To make your own model, see [docs/sdf-format.md](docs/sdf-format.md).
