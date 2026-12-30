# Axiom engine and Hearthlight game

Math-based 3D engine (C# 15, .NET 11, SDL3 GPU) and an original living-world RPG. Roadmap: PLAN.md.
The game is original: no names, characters, maps, text, art or music from other games.

## Commands
- Build: `dotnet build -c Release`   Test: `dotnet test -c Release`
- Tool: `src/Axiom.Tool/bin/Release/net11.0/axiom.exe check|render <file.sdf> [--out f.png --size 512 --views 4 --yaw --pitch]`
- Game: `src/Hearthlight/bin/Release/net11.0/Hearthlight.exe [--bench seconds] [--shot file.png]`

## Map
- `src/Axiom.Core` shapes (`Sdf/`), mesher (`Meshing/`), PNG, camera. No GPU code here.
- `src/Axiom.Render` everything SDL3 and HLSL. SDL types must not leak out of it.
- `src/Axiom.Tool` command line. `src/Hearthlight` the game.
- `content/models/*.sdf` models; format in docs/sdf-format.md.

## Conventions
- Meters, Y up, right-handed. Triangles counter-clockwise from outside. Colors linear inside, sRGB in files.
- `SurfaceUniforms` in Renderer.cs must match the `Surface` block in surface.hlsl.
- Files under about 300 lines. Warnings are errors. Tool output stays short.
- Look at a render before calling a visual change done. Pictures go in `out/` (ignored by git).
