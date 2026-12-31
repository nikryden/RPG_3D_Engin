// The ground: grass floor, earth, rock, sand, mud, cobble and ploughed field. Each layer has a color and a height in meters.
// Where layers meet, the higher one shows, so sand fills the gaps between stones.
struct Layer { float3 color; float height; float roughness; float3 tilt; }; // tilt: a slope that is known exactly

Texture2D Footprints : register(t2, space2); // meters over the ground, see Traces.cs. It repeats every 32 m
SamplerState FootprintSampler : register(s2, space2);

float Relief(float2 xz) { return Footprints.SampleLevel(FootprintSampler, xz / 32, 0).r * Prints.w; }

/// What feet left here: the height, its slope along x and z, and how much of the sun a rim takes away.
float4 Print(float2 xz, float distance)
{
    float2 from = abs(xz - Prints.xy);
    float far = max(from.x, from.y);
    if (far >= Prints.z) return 0;
    const float e = 0.0156;
    float here = Relief(xz), l = Relief(xz - float2(e, 0)), r = Relief(xz + float2(e, 0)), b = Relief(xz - float2(0, e)), t = Relief(xz + float2(0, e));
    if (here == 0 && l == 0 && r == 0 && b == 0 && t == 0) return 0;
    float shade = 0, side = length(LightDirection.xz);
    [branch] if (distance < 16 && side > 0.05)
    {
        float2 way = LightDirection.xz / side;
        float rise = max(LightDirection.y, 0.12) / side;
        for (int i = 1; i <= 7; i++) shade = max(shade, Relief(xz + way * (i * 0.013)) - here - i * 0.013 * rise);
        shade = smoothstep(0, 0.022, shade);
    }
    return float4(here, (r - l) / (2 * e), (t - b) / (2 * e), shade) * smoothstep(Prints.z, Prints.z - 2, far);
}

/// Colors of stones that a river mixes: greys, and now and then a brown, reddish or almost white one.
float3 PebbleColor(float own)
{
    float pick = frac(own * 7.31), light = 0.55 + 0.75 * frac(own * 23.7);
    float3 c = pick < 0.50 ? float3(0.215, 0.215, 0.210) : pick < 0.70 ? float3(0.235, 0.215, 0.180) : pick < 0.82 ? float3(0.150, 0.160, 0.165)
        : pick < 0.90 ? float3(0.250, 0.180, 0.125) : pick < 0.95 ? float3(0.170, 0.185, 0.150) : float3(0.40, 0.39, 0.365);
    return c * light;
}

/// One size of pebbles laid over what is there. Size is the distance between them in meters. They are round on top, shade the
/// ground beside them, and hide what lies below.
void Pebbles(inout Layer l, float2 xz, float size, float amount, float pixel)
{
    float show = 1 - smoothstep(0.22, 0.60, pixel / size);
    // Too small to see one by one: only the uneven tone that many of them give together.
    float3 mean = float3(0.215, 0.198, 0.165) * (0.35 + 1.0 * Noise2(xz / (size * 1.7) + 5) * (0.5 + Noise2(xz * 2.3)));
    l.color = lerp(l.color, mean, amount * 0.7 * (1 - show));
    [branch] if (show <= 0) return;
    float2 p = xz / size, cell = floor(p), slope = 0;
    float best = 0, own = 0, near = 9, speck = 0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            float2 c = cell + float2(x, y);
            float pick = Hash2(c + size * 91);
            if (pick > amount) continue;
            float a = Hash2(c + 3.1), b = Hash2(c + 11.3), turn = b * 6.28, sine, cosine;
            sincos(turn, sine, cosine);
            float2 d = p - c - 0.5 - (float2(a, b) - 0.5) * 0.62;
            float2 radius = (0.30 + 0.27 * frac(pick * 91.7)) * float2(1, 0.62 + 0.30 * a);
            float2 q = float2(d.x * cosine + d.y * sine, -d.x * sine + d.y * cosine) / radius;
            // A little uneven, so none is a perfect egg.
            float r2 = dot(q, q) * (1 + 0.16 * sin(atan2(q.y, q.x) * 3 + a * 20)), high = 0.55 + 0.35 * b;
            near = min(near, (sqrt(r2) - 1) * radius.y);
            if (r2 >= 1) continue;
            float dome = pow(1 - r2, 0.42), height = dome * radius.y * high;
            if (height <= best) continue;
            best = height;
            own = frac(pick * 37.1 + a);
            float2 g = q / radius * (-0.84 * radius.y * high * dome / max(1 - r2, 0.10));
            slope = float2(g.x * cosine - g.y * sine, g.x * sine + g.y * cosine);
        }
    if (best > 0)
    {
        float grain = Noise2(xz * 260 + own * 40) * 0.5 + Noise2(xz * 95 + own * 70) * 0.5;
        float3 stone = PebbleColor(own) * (0.72 + 0.56 * grain) * lerp(0.55, 1.08, smoothstep(0, 0.22, best));
        float edge = smoothstep(0, 0.05, best) * show;
        l.color = lerp(l.color, stone, edge);
        l.height = lerp(l.height, best * size, edge);
        l.tilt = lerp(l.tilt, float3(slope.x, 0, slope.y), edge);
        l.roughness = lerp(l.roughness, 0.72, edge);
    }
    else l.color *= lerp(1, lerp(0.42, 1, smoothstep(0, 0.22, near)), show);
}

/// Dirt with gravel in it, from a few stones to nothing but stones.
Layer Earthy(float2 xz, float detail, float gravel, float pixel)
{
    float rough = Fbm2(xz * 2.1), fine = lerp(0.5, Fbm2(xz * 17), detail), crumbs = lerp(0.5, Noise2(xz * 61), detail);
    Layer l;
    l.color = lerp(float3(0.128, 0.088, 0.050), float3(0.150, 0.132, 0.105), gravel) * (0.42 + 0.50 * rough + 0.40 * fine + 0.30 * crumbs);
    l.height = 0.03 * rough + 0.014 * fine + 0.004 * crumbs;
    l.roughness = 0.92;
    l.tilt = 0;
    Pebbles(l, xz, 0.021, 0.30 + 0.65 * gravel, pixel);
    Pebbles(l, xz + 3.7, 0.048, 0.10 + 0.70 * gravel, pixel);
    Pebbles(l, xz + 9.1, 0.115, 0.03 + 0.50 * gravel * smoothstep(0.35, 0.6, rough), pixel);
    return l;
}

/// Dry sand: a soft relief of old, half filled tracks, wind ripples in some places only, and single grains nearby.
Layer Sandy(float2 xz, float detail, float shore, float pixel)
{
    float broad = Fbm2(xz * 0.45), soft = Fbm2(xz * 2.6), fine = lerp(0.5, Fbm2(xz * 14), detail);
    float damp = smoothstep(0.10, 0.42, shore + (broad - 0.5) * 0.25), low = 0, show = 1 - smoothstep(0.03, 0.12, pixel);
    float2 slope = 0;
    // Hollows that feet and rain left long ago. No two lie the same way.
    [loop] for (int size = 0; size < 2; size++)
    {
        float2 p = xz * (size == 0 ? 2.1 : 4.7) + size * 7.3, cell = floor(p);
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                float2 c = cell + float2(x, y);
                float own = Hash2(c + 2.7), turn = Hash2(c + 8.9) * 6.28, sine, cosine;
                if (own > 0.62) continue;
                sincos(turn, sine, cosine);
                float2 d = p - c - 0.5 - (float2(Hash2(c + 31.1), Hash2(c + 5.3)) - 0.5) * 0.8;
                float2 q = float2(d.x * cosine + d.y * sine, -d.x * sine + d.y * cosine) * float2(2.0 + own * 2, 1.5 + own);
                float r = dot(q, q), deep = (0.35 + own) * exp(-r * 1.9);
                float2 g = q * float2(2.0 + own * 2, 1.5 + own) * deep;
                low += deep * (1 - r * 0.9); // with a low rim around it
                slope += float2(g.x * cosine - g.y * sine, g.x * sine + g.y * cosine) * (size == 0 ? 0.16 : 0.12) * (2 - r * 0.9);
            }
    }
    // Ripples: short, uneven, and only where the wind sweeps.
    float swept = smoothstep(0.50, 0.68, Fbm2(xz * 0.22 + 8)) * (1 - damp) * (1 - 0.7 * saturate(low));
    float turn = (xz.x * 0.86 + xz.y * 0.51) / 0.092 + Noise2(xz * 1.1) * 3.2 + Noise2(xz * 3.3) * 1.5 + Noise2(xz * 8) * 0.35;
    float wave = frac(turn), ripple = (wave < 0.66 ? smoothstep(0, 0.66, wave) : smoothstep(1, 0.66, wave)) * (0.35 + 0.65 * Noise2(xz * 5.5 + 3));
    ripple = lerp(0.35, ripple, swept * exp(-pixel * 26));

    float2 grain = floor(xz * 640), speck = floor(xz * 330);
    float near = exp(-pixel * 330), each = lerp(0.5, Hash2(grain), near), odd = Hash2(speck + 77);
    Layer l;
    l.color = lerp(float3(0.270, 0.200, 0.122), float3(0.340, 0.262, 0.168), soft) * (0.80 + 0.36 * broad) * (0.93 + 0.14 * fine);
    l.color *= lerp(1, 0.76 + 0.48 * each, 0.85);
    // Now and then a dark or a glassy grain.
    l.color *= lerp(1, odd < 0.035 ? 0.42 : odd > 0.975 ? 1.45 : 1, near);
    l.color *= 1 - 0.16 * saturate(low) * show + 0.07 * (ripple - 0.35);
    l.color *= lerp(1, float3(0.50, 0.47, 0.44), damp);
    l.height = 0.0045 * ripple + 0.007 * soft + 0.0022 * fine + 0.00035 * each;
    l.roughness = lerp(0.93, 0.66, damp);
    l.tilt = float3(slope.x, 0, slope.y) * show;
    // Bits of shell and small stones.
    float3 bare = l.color;
    Pebbles(l, xz + 21, 0.026, (0.004 + 0.03 * damp) * smoothstep(0.35, 0.6, broad + damp), pixel);
    l.color = lerp(l.color, bare, 0.35);
    return l;
}

/// Paving stones: flat, worn round at the edges, no two alike, with earth and moss between them.
Layer Cobbled(float2 xz, float detail, float pixel)
{
    // Every stone is the area that is closest to its middle. Slightly longer across than along.
    float2 p = xz * float2(3.3, 4.3) + (float2(Noise2(xz * 1.4), Noise2(xz * 1.4 + 9)) - 0.5) * 0.7, cell = floor(p), f = p - cell, home = 0, first = 0;
    float best = 9;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            float2 c = float2(x, y), r = c + 0.5 + (float2(Hash2(cell + c), Hash2(cell + c + 17.7)) - 0.5) * 0.72 - f;
            if (dot(r, r) < best) { best = dot(r, r); first = r; home = c; }
        }
    float edge = 9, second = 9;
    float2 away = 0;
    for (int j = -2; j <= 2; j++)
        for (int i = -2; i <= 2; i++)
        {
            float2 c = home + float2(i, j), r = c + 0.5 + (float2(Hash2(cell + c), Hash2(cell + c + 17.7)) - 0.5) * 0.72 - f, d = r - first;
            if (dot(d, d) < 1e-4) continue;
            float e = dot((first + r) * 0.5, normalize(d));
            if (e < edge) { second = edge; edge = e; away = normalize(d); } else second = min(second, e);
        }
    // Where two gaps meet the corner is worn off as well.
    float near = edge - 0.055 * exp(-max(second - edge, 0) * 9);
    float own = Hash2(cell + home + 5.5), other = Hash2(cell + home + 51.5), gap = 0.022 + 0.022 * other + 0.030 * (Noise2(xz * 23) - 0.5);
    float t = saturate((near - gap) / 0.26), dome = sqrt(1 - (1 - t) * (1 - t)), stone = smoothstep(0, 0.05, near - gap), show = 1 - smoothstep(0.10, 0.34, pixel * 3);
    float rough = Fbm2(xz * 9 + own * 50), grain = lerp(0.5, Noise2(xz * 160), detail);

    Layer l;
    float3 tone = lerp(float3(0.150, 0.138, 0.125), float3(0.265, 0.245, 0.215), own);
    tone = lerp(tone, float3(0.235, 0.180, 0.135), 0.55 * step(0.78, other));
    tone *= (0.45 + 0.85 * rough + 0.25 * grain) * lerp(0.35, 1.10, dome);
    float3 dirt = float3(0.060, 0.044, 0.028) * (0.4 + 0.9 * Fbm2(xz * 19));
    float green = smoothstep(0.42, 0.62, Fbm2(xz * 0.8 + 12) + 0.10 * Noise2(xz * 14));
    dirt = lerp(dirt, float3(0.034, 0.052, 0.014) * (0.5 + Noise2(xz * 70)), green);
    tone = lerp(tone, float3(0.085, 0.105, 0.040), 0.45 * green * (1 - dome * 0.8));
    l.color = lerp(lerp(dirt, tone, stone), lerp(dirt, tone, 0.80), 1 - show);
    l.height = 0.055 * dome * stone + 0.006 * rough + 0.004 * Fbm2(xz * 19);
    l.roughness = lerp(0.95, 0.68 + 0.18 * rough, stone);
    // The slope of the worn edge, and every stone lies a little askew.
    float steep = t > 0 && t < 1 ? min((1 - t) / max(dome, 0.12), 2.4) * 0.48 : 0;
    float2 lean = away * steep * float2(2.7, 3.3) / 3 + (float2(own, other) - 0.5) * 0.34 * stone;
    lean += (float2(Noise2(xz * 24 + own * 9), Noise2(xz * 24 + 40)) - 0.5) * 0.55 * stone * detail;
    l.tilt = float3(-lean.x, 0, -lean.y) * show;
    return l;
}

/// A ploughed field: dark soil thrown up in ridges, with clods, drier on top. The ridges run along X, and a crest lies on
/// every 0.75 m of Z, where crops stand. High is 1 on a crest and 0 in a furrow.
Layer Ploughed(float2 xz, float3 v, float detail, float pixel, out float high)
{
    // The crests are level with the ground and the furrows lie below. Looked at from the side, the near ridge hides part of them.
    const float deep = 0.13, turns = 6.2832 / 0.75;
    float bend = ((Noise2(xz * 0.7) - 0.5) * 0.16 + (Noise2(xz * 3.7) - 0.5) * 0.10) * 6.2832, show = 1 - smoothstep(0.10, 0.30, pixel);
    float2 aside = v.xz / max(v.y, 0.30) * deep * show;
    high = 1;
    for (int i = 0; i < 4; i++) high = lerp(high, 0.5 + 0.5 * cos((xz.y - aside.y * (1 - high)) * turns + bend), 0.75);
    xz -= aside * (1 - high);
    float sine, cosine;
    sincos(xz.y * turns + bend, sine, cosine);
    high = 0.5 + 0.5 * cosine;

    float2 bent = xz + (float2(Noise2(xz * 5), Noise2(xz * 5 + 20)) - 0.5) * 0.14;
    float lumps = 1 - abs(Noise2(bent * 7) * 2 - 1), small = 1 - abs(Noise2(bent * 19 + 7) * 2 - 1);
    float fine = lerp(0.5, Fbm2(xz * 31), detail), broad = Fbm2(xz * 0.8);
    float clods = lumps * 0.60 + small * 0.40 * detail;
    Layer l;
    float dry = saturate(high * 0.55 + clods * 0.45 + (broad - 0.5) * 0.7);
    l.color = lerp(float3(0.046, 0.029, 0.017), float3(0.150, 0.099, 0.060), dry) * (0.55 + 0.80 * fine);
    l.color *= lerp(1, lerp(0.42, 1.05, smoothstep(0, 0.75, high)), show) * lerp(0.62, 1.1, smoothstep(0.15, 0.6, clods));
    l.height = 0.030 * clods + 0.008 * fine;
    l.roughness = 0.94;
    l.tilt = float3(0, 0, -0.5 * sine * turns * deep * 0.8) * show;
    Pebbles(l, xz, 0.075, 0.025, pixel);
    return l;
}

/// The surface of trodden mud, 0 to 1: clods of earth, and hollows that fill with water.
float Clods(float2 xz, float detail)
{
    float2 bent = xz + (float2(Noise2(xz * 3.1), Noise2(xz * 3.1 + 20)) - 0.5) * 0.35;
    float wide = Fbm2(xz * 0.9), lumps = 1 - abs(Noise2(bent * 3.4) * 2 - 1), small = 1 - abs(Noise2(bent * 8.5 + 7) * 2 - 1);
    return wide * 0.50 + lumps * 0.26 + small * 0.14 * detail + lerp(0.5, Noise2(xz * 23), detail) * 0.10;
}

Layer Muddy(float2 xz, float detail)
{
    float high = Clods(xz, detail), fine = lerp(0.5, Fbm2(xz * 19), detail);
    Layer l;
    // Wet and dark below, drier and lighter on top of the clods.
    l.color = lerp(float3(0.040, 0.027, 0.015), float3(0.150, 0.108, 0.066), smoothstep(0.34, 0.72, high)) * (0.55 + 0.9 * fine);
    l.height = 0.15 * high + 0.012 * fine;
    l.roughness = lerp(0.36, 0.88, smoothstep(0.38, 0.60, high));
    l.tilt = 0;
    return l;
}

/// Water stands in the low parts of flat ground. Returns how much there is, 0 to 1.
float Puddle(float2 xz, float flatness, float wet, float mud, float detail)
{
    float low = Fbm2(xz * 0.42 + 90) * 0.7 + Noise2(xz * 1.6) * 0.3, level = lerp(0.16, 0.47, wet) * step(0.01, wet);
    float rain = smoothstep(level, level - 0.07, low), flat = smoothstep(0.955, 0.985, flatness);
    [branch] if (mud > 0)
    {
        // Between the clods, so every pool has a ragged edge.
        float edge = lerp(0.40, 0.52, wet) * smoothstep(0.3, 0.8, mud);
        rain = max(rain, smoothstep(edge, edge - 0.045, Clods(xz, detail)));
    }
    return rain * flat;
}

/// Rings that run away from where drops hit the water: the slope in x and z, and how bright crests and the spot itself are.
float3 Rings(float2 xz, float time, int many)
{
    float3 sum = 0;
    for (int i = 0; i < many; i++)
    {
        // In each square one drop after the other falls, always somewhere else.
        float side = 0.34 + 0.07 * (i % 4);
        float2 q = xz / side + i * float2(7.71, 3.37), c = floor(q);
        float own = Hash2(c + i * 31), turn = time * (1.05 + own * 0.5) + own * 9, t = frac(turn), n = floor(turn) % 97;
        float2 away = (frac(q) - 0.36 - 0.28 * float2(Hash2(c + n * 1.7), Hash2(c + 5 + n * 2.3))) * side;
        float r = length(away), front = 0.004 + t * 0.36 * side, left = 1 - t;
        float inside = front - r, waves = sin(inside * 2 * PI / 0.026) * smoothstep(-0.008, 0.004, inside) * exp(-max(inside, 0) * 26);
        sum.xy += away / max(r, 0.003) * waves * left * left;
        sum.z += max(waves, 0) * left * left * 0.30;
        sum.z += smoothstep(0.020, 0.004, r) * smoothstep(0.10, 0, t);
    }
    return sum;
}
