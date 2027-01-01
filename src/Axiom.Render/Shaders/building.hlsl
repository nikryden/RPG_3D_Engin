// What houses are built from: old timber, field stones, straw, lime plaster and leaded glass.
// Surface comes from surface.hlsl; places are in the model, in meters.
/// How bright the day is, 0 at night. Windows are lit when it gets dark.
float DayLight() { return saturate(dot(Ambient(float3(0, 1, 0)), 0.5)); }

/// Meters along a wall and up it. Side is the flat normal in the model.
float2 OnWall(float3 local, float3 side) { return float2(abs(side.z) > abs(side.x) ? local.x : local.z, local.y); }

/// Wood with growth rings, fibers and cracks along the way it grew, gray where the weather got at it.
/// The model knows for every point which beam it is on: data holds the direction and a number of its own, gap is 1 between boards.
void Timber(inout Material m, inout float height, inout float thirst, float3 local, float3 n, float3 face, float4 data, float gap, float pixel)
{
    bool known = data.x + data.y > 0;
    float3 along = known ? normalize(data.xyz * 2 - 1) : float3(1, 0, 0);
    float own = known ? data.w : 0.5;
    float3 side = normalize(cross(along, abs(along.y) < 0.8 ? float3(0, 1, 0) : float3(1, 0, 0))), up = cross(along, side);
    float3 w = float3(dot(local, along), dot(local, side), dot(local, up)) + float3(own * 37, own * 11, own * 23);
    float end = smoothstep(0.75, 0.9, abs(dot(face, along))), fine = saturate(1 - pixel * 90), coarse = saturate(1 - pixel * 22);

    // The heart of the trunk lies outside most beams, so its rings show as long flames.
    float3 grown = float3(w.x * 0.10, w.yz) * Look.z;
    float rings = frac(length(grown.yz + (own - 0.5) * 5) * 1.7 + Fbm(grown * 1.4) * 2.2);
    float late = smoothstep(0, 0.7, rings) * (1 - smoothstep(0.86, 1, rings));
    float fibers = ValueNoise(float3(w.x * 5, w.yz * 95)), strands = ValueNoise(float3(w.x * 2.2, w.yz * 34));
    float check = abs(Fbm(float3(w.x * 0.9, w.yz * 9) + 7) - 0.5), where = smoothstep(0.42, 0.62, ValueNoise(float3(w.x * 1.1, w.yz * 5) + 40));
    float blur = fwidth(check), crack = (1 - smoothstep(0.004, 0.026 + blur, check)) * where * (1 - end) * saturate(0.03 / (blur + 1e-4));
    float weather = saturate(Fbm(local * 1.7 + own * 9) * 1.5 - 0.35 + 0.30 * saturate(n.y));

    float3 color = m.color * lerp(0.62, 1.12, late) * lerp(0.78, 1.30, own);
    color *= lerp(1, 0.72 + 0.5 * strands, coarse) * lerp(1, 0.70 + 0.55 * fibers, fine);
    float gray = dot(color, float3(0.35, 0.45, 0.20));
    color = lerp(color, gray * float3(1.20, 1.13, 1.02), 0.62 * weather);
    // Sawn or hewn ends show the rings round, and drink water: they are dark.
    float round = frac(length(w.yz - own * 0.1) * 55 + Fbm(w * 6) * 1.5);
    color = lerp(color, m.color * lerp(0.42, 0.80, smoothstep(0, 0.6, round)), end * 0.85);
    m.color = color * (1 - 0.72 * crack * coarse) * (1 - 0.80 * gap);
    m.open *= 1 - 0.5 * gap;
    m.roughness = lerp(saturate(m.roughness + (strands - 0.5) * 0.22 + 0.12 * weather), 1, gap); // nothing shines in a gap
    height = (strands * 0.0022 * coarse + fibers * 0.0008 * fine - crack * 0.006 * coarse) * (1 - end) + (ValueNoise(float3(w.x * 3.5, w.yz * 11)) - 0.5) * 0.007;
    height *= 1 - gap;
    thirst = 0.42;
}

/// Hewn stone, or a wall of single field stones with lime between them, when the model tells which stone this is.
void Masonry(inout Material m, inout float height, float3 local, float3 n, float4 data, float gap, float pixel)
{
    float3 q = local * Look.z;
    float grain = Fbm(q * 9), blotches = Fbm(q);
    if (data.x + data.y <= 0)
    {
        m.color *= lerp(0.55, 1.2, blotches) * lerp(0.75, 1.2, grain);
        height = grain * 0.006;
        m.roughness = saturate(m.roughness + (ValueNoise(q * 11) - 0.5) * 0.2);
        return;
    }
    // Every stone comes from another place: gray, brown, reddish or pale.
    float own = data.w, other = frac(own * 13.7);
    float3 tone = lerp(float3(0.62, 0.63, 0.66), float3(1.30, 1.24, 1.12), own);
    tone = lerp(tone, float3(1.18, 0.88, 0.66), 0.7 * step(0.72, other));
    float3 stone = m.color * tone * lerp(0.60, 1.25, Fbm(q + own * 30)) * lerp(0.72, 1.25, grain);
    float lichen = smoothstep(0.60, 0.68, Fbm(q * 2.3 + 50)) * step(0.35, other);
    stone = lerp(stone, float3(0.42, 0.43, 0.33) * (0.6 + 0.6 * grain), 0.65 * lichen);
    float joint = smoothstep(0.45, 0.85, gap + (grain - 0.5) * 0.35);
    float3 lime = float3(0.235, 0.205, 0.165) * (0.55 + 0.8 * Fbm(q * 5));
    m.color = lerp(stone, lime, joint) * (1 - 0.45 * smoothstep(0.3, 0.7, gap) * (1 - joint));
    // Moss likes the joints and what faces up, near the ground.
    float moss = smoothstep(0.52, 0.72, Fbm(local * 2.1 + 12) + 0.22 * gap + 0.25 * saturate(n.y) - 0.16 * local.y) * (Here == 0);
    m.color = lerp(m.color, float3(0.050, 0.075, 0.018) * (0.5 + grain), 0.8 * moss);
    m.open *= 1 - 0.45 * smoothstep(0.35, 0.9, gap);
    m.roughness = lerp(0.78, 0.96, max(joint, moss));
    height = grain * 0.007 + Fbm(q * 2.4) * 0.012 * (1 - joint);
}

/// The same roof from the room below: clean, dry stalks from the ridge to the eaves, tied to thin rods.
void Underside(inout Material m, inout float height, float across, float down, float near)
{
    across += (Fbm(float3(across * 1.6, down * 0.9, 4)) - 0.5) * 0.10;
    float bundles = ValueNoise(float3(across * 9, down * 0.35, 2)), stalks = ValueNoise(float3(across * 85, down * 1.6, 1));
    float row = down / 0.42 + (ValueNoise(float3(across * 0.8, 0, 7)) - 0.5) * 0.12, rod = abs(frac(row) - 0.5) * 0.42;
    float on = 1 - smoothstep(0.011, 0.015, rod), beside = 1 - smoothstep(0.012, 0.050, rod);
    float3 color = m.color * float3(1.10, 1.0, 0.80) * lerp(0.72, 1.15, bundles) * lerp(1, 0.45 + stalks, near);
    float3 wood = float3(0.115, 0.075, 0.045) * lerp(0.7, 1.3, ValueNoise(float3(across * 6, floor(row), 3)));
    m.color = lerp(color * (1 - 0.45 * beside), wood, on);
    height = (stalks * 0.004 + sqrt(saturate(1 - rod * rod * 5000)) * 0.013) * near;
}

/// The solid body of a thatched roof: the ends of thousands of stalks, laid in rows from the eaves to the ridge.
void Thatched(inout Material m, inout float height, inout float thirst, float3 local, float3 side, float distance)
{
    float away = exp(-distance / 16), turn = smoothstep(0.35, 0.65, abs(side.x) / (abs(side.x) + abs(side.z) + 1e-4));
    if (Here != 0) { Underside(m, height, lerp(local.x, local.z, turn), local.y * 1.35, exp(-distance / 2.5)); return; }
    float across = lerp(local.x + local.z * 0.12, local.z + local.x * 0.12, turn), down = local.y * 1.35;
    float bundles = Fbm(float3(across * 4.2, down * 1.1, 2)), lean = (bundles - 0.5) * 0.25;
    float stalks = lerp(ValueNoise(float3((across + down * lean) * 95, down * 3.0, 1)), ValueNoise(float3((across - down * lean) * 160, down * 5.0, 9)), 0.45);
    float rows = frac(down * 0.95 + bundles * 0.7 + ValueNoise(float3(across * 22, 0, 3)) * 0.10);
    m.color *= lerp(0.92, 0.42 + 1.05 * stalks, max(away, 0.3)) * lerp(0.70, 1.22, bundles) * lerp(1, 0.70, smoothstep(0.14, 0.0, rows));
    // Rain turns straw gray, and old roofs grow moss where it stays wet.
    float old = smoothstep(0.35, 0.70, Fbm(local * float3(0.55, 0.40, 0.55) + 21));
    m.color = lerp(m.color, dot(m.color, float3(0.4, 0.4, 0.2)) * float3(1.02, 0.97, 0.88), 0.55 * old);
    float moss = smoothstep(0.58, 0.76, Fbm(local * 1.1 + 5) + 0.10 * (stalks - 0.5));
    m.color = lerp(m.color, float3(0.085, 0.105, 0.030) * (0.45 + stalks), 0.60 * moss);
    height = (stalks * 0.014 + smoothstep(0, 0.22, rows) * 0.022) * away;
    m.soft = 0.2;
    thirst = 0.5;
}

/// Loose stalks on top of it. Each has its own yellow or gray.
void Straws(inout Material m, float3 local, float4 data, float4 more, float distance)
{
    float t = more.x, own = data.w;
    float3 stalk = Stalk(t, more.y * 2 - 1, own);
    float near = exp(-distance / 9), tone = lerp(own, stalk.x, 0.65);
    float old = smoothstep(0.35, 0.70, Fbm(local * float3(0.55, 0.40, 0.55) + 21));
    m.color *= lerp(0.55, 1.42, tone) * lerp(0.72, 1.12, t) * (1 - 0.35 * near * smoothstep(0.1, 0.4, stalk.y));
    m.color = lerp(m.color, dot(m.color, float3(0.4, 0.4, 0.2)) * float3(1.04, 0.98, 0.88), saturate(0.50 * old + 0.35 * step(0.75, frac(stalk.x * 5.3))));
    m.open = 1 - data.x;
    m.soft = 0.3;
    m.through = m.color * float3(0.9, 0.75, 0.45) * 0.35;
}

/// Lime on a wall of clay and stones: put on by hand, washed again and again, stained by rain. Here and there it has come off,
/// unless its scale is below 0.7: such a wall is well kept.
void Plastered(inout Material m, inout float height, inout float thirst, float3 local, float3 side, float distance, float pixel)
{
    float2 wall = OnWall(local, side);
    float near = exp(-distance / 25), stain = Fbm(local * float3(1.1, 0.4, 1.1) * Look.z), fine = Fbm(local * 7), trowel = Fbm2(wall * float2(1.6, 2.6) + 3);
    float low = smoothstep(0.95, 0.10, local.y + (stain - 0.5) * 0.9), runs = Fbm2(float2(wall.x * 7, wall.y * 0.7));
    float3 color = m.color * lerp(0.74, 1.14, stain) * lerp(0.92, 1.06, fine);
    // A paler coat shows where the last one is thin.
    color = lerp(color, float3(0.62, 0.57, 0.46), 0.55 * smoothstep(0.52, 0.66, Fbm(local * 1.9 + 70)));
    color *= lerp(1, 0.80, smoothstep(0.50, 0.75, runs) * smoothstep(0.35, 0.65, stain));
    color = lerp(color, color * float3(0.56, 0.52, 0.40), 0.75 * low);
    float split = abs(Fbm(local * 1.25 + 90) - 0.5), crack = (1 - smoothstep(0.0012, 0.0055 + pixel * 0.6, split)) * smoothstep(0.62, 0.78, ValueNoise(local * 0.9 + 15)) * saturate(1 - pixel * 60);
    height = ((trowel - 0.5) * 0.045 + fine * 0.007 - crack * 0.006) * near;
    color *= 1 - 0.40 * crack;

    // Where it has come off there are stones in clay. The edge of the plaster is thick, and broken.
    float worn = Fbm(local * float3(0.85, 1.05, 0.85) + 33) + 0.10 * low + 0.07 * (Fbm2(wall * 9) - 0.5) - 0.16 * step(Look.z, 0.69), off = smoothstep(0.618, 0.628 + pixel, worn);
    [branch] if (worn > 0.57)
    {
        Layer under = Cobbled(wall * 1.35 + 11, near, pixel * 1.35);
        float3 clay = lerp(float3(0.200, 0.140, 0.085), under.color * float3(1.35, 1.2, 1.0), 0.75);
        color = lerp(color * lerp(1, 0.82, smoothstep(0.57, 0.605, worn)), clay * (1 - 0.45 * smoothstep(0.66, 0.623, worn)), off);
        height = lerp(height, under.height * 0.45 * near - 0.020, off);
    }
    m.color = color;
    thirst = 0.3;
}

/// A floor of broad old planks, side by side along X, each in a few lengths that meet on a beam. Rubbed smooth where people walk.
void Floored(inout Material m, inout float height, inout float3 tilt, float3 local, float3 side, float pixel)
{
    const float wide = 0.215;
    // Seen flat, a pixel is much longer than it is wide, and thin gaps would turn into rows of dots.
    float flat = fwidth(local.z);
    pixel = max(pixel, flat * 0.6);
    float row = floor(local.z / wide), across = frac(local.z / wide) - 0.5, shift = Hash2(float2(row, 5.7)), length = 1.7 + 1.3 * Hash2(float2(row, 2.1));
    float part = floor(local.x / length + shift), ahead = (frac(local.x / length + shift) - 0.5) * length;
    float own = Hash2(float2(part, row) + 11.3), other = Hash2(float2(row, part) + 47.9);
    float seam = (0.5 - abs(across)) * wide, joint = length * 0.5 - abs(ahead), fine = saturate(1 - pixel * 90), coarse = saturate(1 - pixel * 20);
    // Edges are worn round, and splintered a little.
    float uneven = (ValueNoise(float3(local.x * 9, row * 3, 1)) - 0.5) * 0.004, close = min(seam + uneven, joint + uneven * 0.5);
    float gap = (1 - smoothstep(0.0022 - pixel * 0.4, 0.0040 + pixel * 0.9, close)) * saturate(0.011 / (0.004 + flat)), rounded = 1 - smoothstep(0.003, 0.016, close);

    float3 w = float3(local.x + own * 31, local.y, local.z + other * 17) * float3(1, 1, 1);
    // Flames of year rings along the plank, here and there bent around a knot.
    float2 knotCell = float2(floor(w.x * 0.9), row), knotAt = float2(Hash2(knotCell + 3) - 0.5, (Hash2(knotCell + 8) - 0.5) * 0.10);
    float2 toKnot = float2(frac(w.x * 0.9) - 0.5 - knotAt.x * 0.6, 0) / 0.9; toKnot.y = across * wide - knotAt.y;
    float knot = Hash2(knotCell + 21) > 0.62 ? exp(-dot(toKnot * float2(9, 30), toKnot * float2(9, 30))) : 0;
    float rings = frac((w.z * 11 + Fbm(float3(w.x * 0.55, w.z * 3.2, own * 9)) * 3.4 + own * 7) * 1.9 + knot * 2.4);
    float late = smoothstep(0, 0.75, rings) * (1 - smoothstep(0.88, 1, rings));
    float strands = ValueNoise(float3(w.x * 2.6, own * 40, w.z * 62)), fibers = ValueNoise(float3(w.x * 6, own * 60, w.z * 190));

    float3 color = m.color * lerp(0.66, 1.30, own) * lerp(1, float3(1.12, 0.96, 0.82), other);
    color *= lerp(1, lerp(0.66, 1.12, late), coarse) * lerp(1, 0.80 + 0.36 * strands, coarse) * lerp(1, 0.82 + 0.32 * fibers, fine);
    color = lerp(color, m.color * 0.28, smoothstep(0.45, 0.95, knot) * 0.85);
    // Two nails at the end of every length, with a dark stain around them.
    float2 nail = float2(joint - 0.035, abs(abs(across) * wide - 0.066));
    float iron = 1 - smoothstep(0.0045, 0.0060 + pixel, sqrt(dot(nail, nail)));
    color *= 1 - 0.35 * exp(-dot(nail, nail) * 3500);

    float walked = smoothstep(0.35, 0.68, Fbm(float3(local.x * 0.7, 3, local.z * 0.9))), stain = smoothstep(0.60, 0.74, Fbm(local * 1.6 + 60));
    color = lerp(color, dot(color, float3(0.35, 0.45, 0.2)) * float3(1.18, 1.10, 0.96), 0.30 * walked) * (1 - 0.30 * stain);
    m.color = lerp(lerp(color * (1 - 0.35 * rounded), 0.010, gap), 0.05, iron * 0.8);
    m.open *= 1 - 0.6 * gap;
    m.roughness = lerp(lerp(0.52, 0.33, walked) + (strands - 0.5) * 0.20 + 0.10 * own, 0.95, gap);
    m.roughness = lerp(m.roughness, 0.4, iron);
    // Every plank lies a hair higher or lower and is not quite level.
    tilt += (float3(0, 0, 1) * (other - 0.5) + float3(1, 0, 0) * (own - 0.5) * 0.4) * 0.030 * abs(side.y);
    height = (-0.006 * gap - 0.0035 * rounded) * saturate(1.3 - pixel * 170) + (strands * 0.0010 * coarse + fibers * 0.0005 * fine) + (own - 0.5) * 0.001;
}

/// Flat tiles of burnt clay with round ends. Each row lies over the one below it and is shifted by half a tile.
void Tiled(inout Material m, inout float height, float3 local, float3 side, float pixel)
{
    const float2 size = float2(0.19, 0.27);
    float flat_ = max(length(side.xz), 0.2);
    float2 at = float2(dot(local.xz, float2(-side.z, side.x) / flat_), local.y / flat_);
    at += (float2(ValueNoise(local * 3), ValueNoise(local * 3 + 9)) - 0.5) * 0.035;
    float2 p = at / size;
    float row = floor(p.y), x = frac(p.x + row * 0.5) * 2 - 1, up = p.y - row, round_ = 0.30 * x * x * x * x + 0.10 * x * x;
    // Beside the round end one sees the row below.
    float below = up - round_;
    if (below < 0) { row -= 1; x = frac(p.x + row * 0.5) * 2 - 1; up += 1; }
    float own = Hash2(float2(floor(p.x + row * 0.5), row) + 3.3), other = Hash2(float2(row, floor(p.x + row * 0.5)) + 17.9), grain = Fbm(local * 30), blur = pixel * 4;
    float gap = 1 - smoothstep(0.035, 0.075 + blur, 1 - abs(x)), shade = below < 0 ? smoothstep(-0.16 - blur, 0, below) : 0;
    float3 color = m.color * lerp(0.60, 1.30, own) * lerp(float3(0.92, 0.95, 1.05), float3(1.08, 1.0, 0.85), other) * lerp(0.75, 1.2, grain);
    color = lerp(color, float3(0.09, 0.065, 0.055), 0.55 * step(0.90, other));
    color = lerp(color, float3(0.16, 0.17, 0.09), 0.55 * smoothstep(0.56, 0.74, Fbm(local * 1.7 + 4) + 0.18 * (grain - 0.5)));
    float dark = saturate(max(gap * 0.7, shade * 0.75)) * saturate(1.3 - pixel * 12);
    m.color = color * (1 - 0.8 * dark);
    m.open *= 1 - 0.4 * dark;
    height = (0.016 * (1 - up) - 0.008 * gap) * saturate(1 - pixel * 25) + grain * 0.002;
}

/// Bricks burnt by hand, no two alike, in lime. Those near a fire are sooty (lower and in the middle).
void Bricked(inout Material m, inout float height, float3 local, float3 side, float pixel)
{
    // Floors of brick are laid flat, walls in rows where every other one is shifted by half a brick.
    float2 at = abs(side.y) > 0.7 ? local.xz : OnWall(local, side);
    at += (float2(ValueNoise(local * 7), ValueNoise(local * 7 + 9)) - 0.5) * 0.008;
    float row = floor(at.y / 0.078), x = at.x / 0.235 + frac(row * 0.5), brick = floor(x);
    float2 f = float2(0.5 - abs(frac(x) - 0.5), 0.5 - abs(frac(at.y / 0.078) - 0.5)) * float2(0.235, 0.078);
    float own = Hash2(float2(brick, row) + 5.1), other = Hash2(float2(row, brick) + 31.7), grain = Fbm(local * 45), blur = pixel * 0.8;
    float joint = 1 - smoothstep(0.0055 - blur, 0.0095 + blur, min(f.x, f.y) + (grain - 0.5) * 0.004);
    float3 color = m.color * lerp(0.55, 1.35, own) * lerp(float3(0.90, 0.80, 0.85), float3(1.10, 1.12, 1.0), other) * lerp(0.75, 1.2, grain);
    color = lerp(color, float3(0.10, 0.075, 0.07), 0.6 * step(0.88, other));
    m.color = lerp(color, float3(0.36, 0.31, 0.25) * lerp(0.6, 1.1, Fbm(local * 12)) * saturate(0.12 + 9 * dot(m.color, 0.33)), joint);
    m.open *= 1 - 0.3 * joint;
    height = -0.005 * joint * saturate(1 - pixel * 60) + grain * 0.003 + (own - 0.5) * 0.002;
}
