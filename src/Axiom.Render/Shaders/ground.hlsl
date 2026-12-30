// The ground: grass floor, earth, rock, sand and mud. Each layer has a color and a height in meters.
// Where layers meet, the higher one shows, so sand fills the gaps between stones.
struct Layer { float3 color; float height; float roughness; };

/// Round pebbles on a grid. Returns their height and a random number for each.
float2 Pebbles(float2 p, float amount)
{
    float2 cell = floor(p), best = 0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            float2 c = cell + float2(x, y);
            float pick = Hash2(c + 3.7);
            if (pick > amount) continue;
            float2 middle = c + 0.25 + 0.5 * float2(Hash2(c), Hash2(c + 11.3)), d = p - middle;
            float turn = pick * 60, size = 0.16 + 0.32 * frac(pick * 91.7);
            d = float2(d.x * cos(turn) - d.y * sin(turn), (d.x * sin(turn) + d.y * cos(turn)) * 1.45);
            float dome = 1 - dot(d, d) / (size * size);
            if (dome > 0 && sqrt(dome) * size > best.x) best = float2(sqrt(dome) * size, frac(pick * 37.1));
        }
    return best;
}

Layer Earthy(float2 xz, float detail)
{
    float rough = Fbm2(xz * 2.1), fine = lerp(0.5, Fbm2(xz * 17), detail);
    float2 stones = 0, grit = 0;
    [branch] if (detail > 0.02) { stones = Pebbles(xz * 6.5, 0.30) * detail; grit = Pebbles(xz * 21, 0.50) * detail; }
    Layer l;
    l.color = float3(0.128, 0.086, 0.042) * (0.55 + 0.55 * rough + 0.35 * fine);
    l.color = lerp(l.color, lerp(float3(0.20, 0.17, 0.14), float3(0.30, 0.28, 0.25), grit.y), smoothstep(0, 0.12, grit.x) * 0.6);
    l.color = lerp(l.color, lerp(float3(0.19, 0.16, 0.13), float3(0.34, 0.32, 0.29), stones.y) * (0.8 + 0.4 * fine), smoothstep(0, 0.06, stones.x));
    l.height = 0.03 * rough + 0.010 * fine + max(stones.x * 0.11, grit.x * 0.03);
    l.roughness = 0.92;
    return l;
}

Layer Sandy(float2 xz, float detail)
{
    float bend = Noise2(xz * 0.55) * 7 + Noise2(xz * 2.3) * 1.6;
    float wave = frac((xz.x * 0.8 + xz.y * 0.6) * 5.2 + bend);
    float ripple = wave < 0.68 ? smoothstep(0, 0.68, wave) : smoothstep(1, 0.68, wave); // gentle front, steep back
    float strength = lerp(0.45, 1, Noise2(xz * 0.21 + 8)) * detail;
    float grain = lerp(0.5, Hash2(floor(xz * 420)), detail * detail), soft = Fbm2(xz * 1.3);
    Layer l;
    l.color = float3(0.375, 0.272, 0.148) * (0.72 + 0.42 * soft) * lerp(1, 0.70 + 0.40 * ripple, strength);
    l.color *= 0.80 + 0.40 * grain;
    l.height = 0.030 * ripple * strength + 0.04 * soft + 0.0015 * grain;
    l.roughness = 0.9;
    return l;
}

Layer Muddy(float2 xz)
{
    float lumps = Fbm2(xz * 1.6), fine = Fbm2(xz * 9);
    float prints = smoothstep(0.52, 0.30, Noise2(xz * 2.7 + 4)); // trodden hollows
    Layer l;
    l.color = float3(0.074, 0.047, 0.024) * (0.55 + 0.6 * lumps + 0.4 * fine);
    l.height = 0.055 * lumps + 0.014 * fine - 0.03 * prints;
    l.roughness = lerp(0.75, 0.45, smoothstep(0.55, 0.40, lumps));
    return l;
}

/// Water stands in the low parts of flat ground. Returns how much water there is, 0 to 1.
float Puddle(float2 xz, float flatness, float wet, float mud)
{
    float low = Fbm2(xz * 0.42 + 90) * 0.7 + Noise2(xz * 1.6) * 0.3;
    float level = max(lerp(0.16, 0.47, wet) * step(0.01, wet), mud > 0 ? lerp(0.45, 0.58, wet) * smoothstep(0.3, 0.8, mud) : 0);
    return smoothstep(level, level - 0.07, low) * smoothstep(0.965, 0.99, flatness);
}

/// Small rings where drops hit the water.
float Rings(float2 xz, float time)
{
    float sum = 0;
    for (int i = 0; i < 2; i++)
    {
        float2 q = xz * (5 + i * 2.3) + i * 7.7, c = floor(q);
        float own = Hash2(c), t = frac(time * (0.9 + own * 0.5) + own * 9);
        float r = length(frac(q) - 0.3 - 0.4 * float2(own, Hash2(c + 5)));
        sum += sin((r - t * 0.45) * 70) * smoothstep(0.07, 0, abs(r - t * 0.45)) * (1 - t);
    }
    return sum;
}
