// Food, wool, hides and shingles. Places are in the model, in meters. What is juicy lets some light in (through, soft)
// and glistens where it is moist or greasy; what is dry does neither.

/// Bread: a crust baked darker on top, torn open along pale cracks, with flour that stayed in the hollows.
void Baked(inout Material m, inout float height, float3 local, float3 side, float pixel)
{
    float fine = saturate(1 - pixel * 260), large = Fbm(local * 9), grain = Fbm(local * 70), blister = ValueNoise(local * 210);
    float top = saturate(side.y * 0.6 + 0.45), tear = abs(Fbm(local * float3(13, 7, 17) + 3) - 0.5);
    float open = 1 - smoothstep(0.010, 0.045, tear + (grain - 0.5) * 0.03);
    open *= smoothstep(0.35, 0.8, side.y);
    float3 dark = m.color * float3(0.40, 0.35, 0.33), gold = m.color * float3(1.10, 1.16, 1.25);
    float3 color = lerp(gold, dark, saturate(top * 0.75 - 0.05 + (large - 0.5) * 1.9));
    color *= lerp(1, 0.72 + 0.55 * blister, fine);
    color = lerp(color, float3(0.62, 0.45, 0.24) * (0.7 + 0.6 * grain), open * 0.85);
    float flour = smoothstep(0.50, 0.72, Fbm(local * 26 + 9) + 0.14 * side.y) * smoothstep(0.1, 0.7, side.y);
    m.color = lerp(color, float3(0.72, 0.66, 0.55), flour * 0.55);
    m.roughness = lerp(0.62, 0.95, max(flour, open));
    m.soft = 0.25;
    m.through = m.color * float3(0.30, 0.16, 0.06) * open;
    height = (grain * 0.0030 + blister * 0.0008 * fine - open * 0.0040) * saturate(1.3 - pixel * 120);
}

/// Meat. Scale 1 is fresh: red fibers, white marbling, wet. From 2 on it is cured: a dry brown skin over yellow fat.
void Fleshy(inout Material m, inout float height, float3 local, float3 n, float pixel)
{
    float fine = saturate(1 - pixel * 200), cured = saturate(Look.z - 1);
    float3 bent = local + (float3(ValueNoise(local * 14), ValueNoise(local * 14 + 7), ValueNoise(local * 14 + 19)) - 0.5) * 0.035;
    float fibers = ValueNoise(bent * float3(190, 24, 190)), strands = ValueNoise(bent * float3(75, 9, 75)), large = Fbm(local * 11);
    float vein = abs(Fbm(bent * float3(34, 15, 34) + 5) - 0.5), fat = (1 - smoothstep(0.012, 0.045, vein)) * smoothstep(0.38, 0.62, large);
    float3 fresh = m.color * lerp(0.62, 1.25, strands) * lerp(1, 0.75 + 0.5 * fibers, fine);
    fresh = lerp(fresh, float3(0.68, 0.50, 0.40), fat * 0.85);
    float patches = smoothstep(0.45, 0.80, large + (strands - 0.5) * 0.2), pepper = smoothstep(0.70, 0.80, ValueNoise(local * 330)) * fine;
    float3 smoked = m.color * lerp(float3(0.50, 0.46, 0.44), float3(1.05, 1.15, 1.00), patches) * lerp(0.8, 1.2, strands);
    smoked *= 1 - 0.55 * pepper * (1 - patches);
    m.color = lerp(fresh, smoked, cured);
    // Grease shines in patches, not everywhere alike.
    float greasy = smoothstep(0.35, 0.65, Fbm(local * 19 + 31));
    m.roughness = lerp(lerp(0.34, 0.20, greasy), lerp(0.72, 0.46, greasy), cured);
    m.soft = lerp(0.45, 0.25, cured);
    m.through = m.color * float3(0.55, 0.16, 0.09) * lerp(1, 0.45, cured);
    height = (strands * 0.0016 + fibers * 0.0005 * fine + (large - 0.5) * 0.006 * cured + fat * 0.0008) * saturate(1.3 - pixel * 90);
}

/// Fruit. Scale 1 is an apple: streaks from the stalk down, small dots, wax. 2 is a root, with rings and some soil. 3 is an egg.
void Fruity(inout Material m, inout float height, float3 local, float3 n, float pixel)
{
    float fine = saturate(1 - pixel * 260), large = Fbm(local * 17), dots = ValueNoise(local * 360);
    if (Look.z > 2.5) // egg
    {
        m.color *= lerp(0.84, 1.10, large) * (1 - 0.35 * fine * smoothstep(0.78, 0.86, dots));
        m.roughness = 0.52;
        m.soft = 0.35;
        m.through = m.color * float3(0.22, 0.12, 0.06);
        height = dots * 0.00012 * fine;
    }
    else if (Look.z > 1.5) // root
    {
        float rings = ValueNoise(float3(local.x * 30, local.y * 210, local.z * 210)), soil = smoothstep(0.54, 0.72, Fbm(local * 33 + 4) + 0.10 * (0.5 - n.y));
        m.color *= lerp(0.72, 1.18, large) * lerp(1, 0.80 + 0.35 * rings, fine);
        m.color = lerp(m.color, float3(0.10, 0.070, 0.045), soil * 0.65);
        m.roughness = lerp(0.46, 0.92, soil);
        m.soft = 0.30;
        m.through = m.color * float3(0.35, 0.18, 0.08) * (1 - soil);
        height = (rings * 0.0009 * fine + soil * 0.0010) * saturate(1.3 - pixel * 100);
    }
    else
    {
        float2 round = normalize(n.xz + 1e-4);
        float streaks = ValueNoise(float3(round * 11, large * 2)) * 0.6 + ValueNoise(float3(round * 34, n.y * 1.5)) * 0.4;
        float blush = saturate(0.55 + 0.5 * dot(n, normalize(float3(0.5, 0.45, 0.3))) + (streaks - 0.5) * 1.3);
        float3 green = float3(0.52, 0.44, 0.10);
        m.color = lerp(lerp(green, m.color, 0.35), m.color * lerp(0.70, 1.15, large), smoothstep(0.15, 0.75, blush));
        m.color = lerp(m.color, float3(0.66, 0.52, 0.28), 0.6 * fine * smoothstep(0.84, 0.90, dots));
        m.color *= 1 - 0.45 * smoothstep(0.86, 0.99, n.y); // the hollow around the stalk
        m.roughness = 0.24 + 0.16 * large;
        m.soft = 0.30;
        m.through = m.color * float3(0.40, 0.22, 0.08);
        height = large * 0.0016;
    }
}

/// Cheese and butter: smooth and a little see-through, with small holes, and a rind that was wiped and turned for months.
void Creamy(inout Material m, inout float height, float3 local, float3 side, float pixel)
{
    float fine = saturate(1 - pixel * 200), large = Fbm(local * 13), grain = Fbm(local * 90);
    float holes = smoothstep(0.73, 0.79, ValueNoise(local * 68)) * (1 - Look.z * 0.5 * step(1.5, Look.z));
    float mold = smoothstep(0.52, 0.72, Fbm(local * 30 + 12)) * step(1.5, Look.z); // scale 2 has a rind
    m.color *= lerp(0.80, 1.14, large) * lerp(1, 0.90 + 0.2 * grain, fine) * (1 - 0.45 * holes);
    m.color = lerp(m.color, float3(0.50, 0.44, 0.33), mold * 0.45);
    m.roughness = lerp(0.36 + 0.2 * large, 0.85, mold);
    m.soft = 0.45;
    m.through = m.color * float3(0.45, 0.32, 0.16);
    height = (grain * 0.0011 - holes * 0.0030 + mold * 0.0007) * saturate(1.3 - pixel * 90);
}

/// Tufts of wool: how high they stand, melted together where they meet, and a number of the nearest one.
float2 Tuft(float3 p)
{
    float3 cell = floor(p), from = p - cell;
    float first = 9, own = 0, all = 0;
    for (int i = 0; i < 27; i++)
    {
        float3 next = float3(i % 3, i / 3 % 3, i / 9) - 1, at = cell + next;
        float3 away = next + float3(Hash(at), Hash(at + 17.3), Hash(at + 41.7)) - from;
        float far = dot(away, away);
        if (far < first) { first = far; own = Hash(at + 71.9); }
        all += exp(-7 * far);
    }
    return float2(saturate(1 + log(all) / 7), own);
}

/// Wool. Scale 1 is a fleece: locks that curl. 2 is yarn, wound side by side. 3 is a thick woven blanket.
void Woolen(inout Material m, inout float height, float3 local, float3 n, float3 v, float pixel)
{
    float fine = saturate(1 - pixel * 170), large = Fbm(local * 8), fuzz = ValueNoise(local * 520);
    float deep = 0;
    if (Look.z < 1.5)
    {
        // Tufts of two sizes in no order, each with small waves that run its own way, and loose fibers that blur them.
        float3 bent = local + (float3(ValueNoise(local * 60), ValueNoise(local * 60 + 5), ValueNoise(local * 60 + 9)) - 0.5) * 0.016;
        float2 tuft = Tuft(bent * 42), small = Tuft(bent * 95 + 3);
        float3 way = normalize(float3(tuft.y, frac(tuft.y * 17.3), frac(tuft.y * 51.1)) - 0.5);
        float crimp = 0.5 + 0.5 * sin(dot(bent, way) * 1500 + ValueNoise(local * 130) * 7);
        float curl = tuft.x + small.x * 0.5;
        deep = 0.9 * smoothstep(1.15, 0.65, curl);
        m.color *= lerp(0.84, 1.10, large) * (0.95 + 0.10 * small.y) * (0.90 + 0.16 * fuzz) * lerp(1, 0.90 + 0.18 * crimp, fine);
        height = (curl * 0.0062 + crimp * 0.0005 * fine + fuzz * 0.0006 * fine) * saturate(1.3 - pixel * 60);
    }
    else if (Look.z < 2.5)
    {
        // The strands run along the skein (Z) and are laid around it.
        float turn = atan2(n.y, n.x) * 9 + local.z * 46 + (large - 0.5) * 7, strand = abs(frac(turn) - 0.5) * 2, ply = 0.5 + 0.5 * sin(local.z * 1500 + turn * 6.28);
        deep = smoothstep(0.55, 1, strand);
        m.color *= lerp(0.82, 1.15, ValueNoise(float3(floor(turn), 1, 1) * 3.7)) * lerp(1, 0.82 + 0.3 * ply, fine);
        height = ((1 - strand * strand) * 0.0035 + ply * 0.0006 * fine) * saturate(1.3 - pixel * 110);
    }
    else
    {
        float2 at = float2(local.x + local.y, local.z + local.y) * 260;
        float over = sin(at.x) * sin(at.y);
        m.color *= lerp(0.80, 1.12, large) * lerp(1, 0.82 + 0.30 * abs(over), fine);
        float stripe = smoothstep(0.40, 0.44, abs(frac(local.x * 2.9) - 0.5));
        m.color = lerp(m.color, m.color * 0.45, stripe);
        height = over * 0.0008 * fine + large * 0.004;
    }
    m.color *= 1 - (Look.z < 1.5 ? 0.26 : 0.5) * deep;
    m.open *= 1 - 0.35 * deep;
    m.roughness = 0.98;
    m.soft = 0.65;
    // Loose hairs all around it catch the light at the rim.
    float rim = pow(1 - saturate(dot(n, v)), 2.5) * (0.55 + 0.45 * fuzz);
    m.color = lerp(m.color, m.color * 1.35 + 0.03, rim);
    m.through = m.color * float3(0.55, 0.50, 0.42);
}

/// The water at the bottom of a well. It is a small dark mirror: in it one sees the sky in a ring of black stones.
void Welled(inout Material m, inout float3 tilt, float3 p, float3 v, int shaft)
{
    if (shaft < 0) { m.roughness = 0.1; return; }
    float time = Air.y;
    // Drops from the bucket and the stones make rings, and the water never lies quite still.
    float3 rings = Rings(p.xz * 0.45 + Pits[shaft].xz, time * 0.55, 1);
    float2 slow = float2(Noise2(p.xz * 2.1 + time * 0.23), Noise2(p.xz * 2.1 + 40 - time * 0.19)) - 0.5;
    float3 n = normalize(float3(rings.x * 0.10 + slow.x * 0.030, 1, rings.y * 0.10 + slow.y * 0.030)), r = reflect(-v, n);
    float up = Pits[shaft].y + 0.70 - p.y;
    float2 leaves = p.xz + r.xz * up / max(r.y, 0.05) - Pits[shaft].xz; // where the mirrored ray comes out of the shaft
    float sees = smoothstep(Pits[shaft].w * 1.02, Pits[shaft].w * 0.86, length(leaves)) * step(0.05, r.y);
    float mirrors = 0.02 + 0.98 * pow(1 - saturate(dot(n, v)), 5);
    // The eye gets used to the dark down there, so the picture of the sky is brighter than it would be outside.
    m.glow = SkyColor(r) * sees * (mirrors * 4.5 + 0.03) + Ambient(float3(0, 1, 0)) * (0.0022 + 0.10 * abs(rings.z));
    m.color = 0;
    m.roughness = 1;
    m.open = 0;
}

/// A hide or harness: grain, folds, scars and spots where it is thin and lighter.
void Tanned(inout Material m, inout float height, float3 local, float pixel)
{
    float fine = saturate(1 - pixel * 240), large = Fbm(local * 3.1 + 4), clouds = Fbm(local * 11), grain = Fbm(local * 130);
    float fold = abs(Fbm(local * float3(5, 9, 5) + 20) - 0.5), crease = (1 - smoothstep(0.0, 0.055, fold)) * smoothstep(0.45, 0.65, clouds), scar = (1 - smoothstep(0.002, 0.008 + pixel, abs(Fbm(local * 6.5 + 50) - 0.5))) * smoothstep(0.55, 0.7, large);
    float spine = exp(-local.x * local.x * 55); // darker where the back was
    m.color *= lerp(0.55, 1.45, large) * lerp(0.74, 1.24, clouds) * lerp(1, 0.84 + 0.32 * grain, fine);
    m.color *= 1 - 0.25 * spine * step(1.2, Look.z);
    m.color = lerp(m.color, m.color * float3(0.55, 0.48, 0.42), crease * 0.6);
    m.color = lerp(m.color, m.color * 1.6 + 0.02, scar * 0.22);
    m.roughness = lerp(0.82, 0.48, clouds);
    m.soft = 0.15;
    m.through = m.color * float3(0.45, 0.22, 0.09);
    height = (grain * 0.0011 * fine - crease * 0.0016 + large * 0.016) * saturate(1.3 - pixel * 40);
}

/// Split shingles of wood, or slates when the color is gray. Each row covers the joints of the one below it, no two are equally wide.
void Shingled(inout Material m, inout float height, float3 local, float3 side, float pixel)
{
    float slant = max(length(side.xz), 0.2), slate = 1 - smoothstep(0.10, 0.20, (m.color.r - m.color.b) / max(m.color.r, 0.01));
    float2 size = lerp(float2(0.135, 0.205), float2(0.24, 0.22), slate);
    float2 at = float2(dot(local.xz, float2(-side.z, side.x) / slant), local.y / slant);
    at.y += (ValueNoise(local * 1.3) - 0.5) * 0.06;
    float row = floor(at.y / size.y), up = at.y / size.y - row;
    // Ragged lower ends: below its own end one sees the row below.
    float cells = at.x / size.x + Hash2(float2(row, 3.3)) * 7, edge = floor(cells);
    float end = Hash2(float2(edge, row) + 7.7) * 0.16 + (ValueNoise(float3(at.x * 60, row, 1)) - 0.5) * 0.07 * (1 - slate);
    float below = up - end;
    if (below < 0) { row -= 1; up += 1; cells = at.x / size.x + Hash2(float2(row, 3.3)) * 7; edge = floor(cells); }
    float f = cells - edge, shift = (Hash2(float2(edge, row) + 1.1) - 0.5) * 0.3;
    float own = Hash2(float2(edge, row) + 13.1), other = Hash2(float2(row, edge) + 57.9), blur = pixel * 5;
    float gap = 1 - smoothstep(0.025, 0.06 + blur, min(f, 1 - f)), lip = below < 0 ? smoothstep(-0.20 - blur, 0, below) : 0;
    float coarse = saturate(1 - pixel * 16), fine = saturate(1 - pixel * 80);
    float grain = ValueNoise(float3((at.x + own) * 70, at.y * 5, own * 30)), fibers = ValueNoise(float3((at.x + own) * 210, at.y * 9, own * 50)), blotch = Fbm(local * 2.1 + own * 3);
    float3 color = m.color * lerp(0.55, 1.45, own) * lerp(float3(1.08, 1, 0.90), float3(0.94, 1, 1.06), other);
    color *= lerp(1, lerp(0.66, 1.25, grain), coarse * (1 - 0.6 * slate)) * lerp(1, 0.76 + 0.45 * fibers, fine * (1 - 0.6 * slate));
    // Weather turns wood silver, most at the ends that get wet.
    float gray = dot(color, float3(0.35, 0.45, 0.20));
    color = lerp(color, gray * float3(1.32, 1.28, 1.18), (0.35 + 0.45 * smoothstep(0.55, 0.15, up)) * (1 - slate) * blotch * 1.5);
    float moss = smoothstep(0.58, 0.76, Fbm(local * 1.2 + 8) + 0.16 * (1 - up) - 0.05);
    color = lerp(color, float3(0.070, 0.088, 0.026) * (0.5 + grain), 0.7 * moss * saturate(side.y * 3));
    float dark = saturate(max(gap * 0.75, lip * 0.8)) * saturate(1.3 - pixel * 9);
    m.color = color * (1 - 0.82 * dark);
    m.open *= 1 - 0.45 * dark;
    m.roughness = lerp(0.93, 0.55 + 0.25 * blotch, slate);
    height = (0.020 * (1 - up) - 0.010 * gap + (own - 0.5) * 0.008 + (grain * 0.0030 * coarse + fibers * 0.0010 * fine) * (1 - slate)) * saturate(1.2 - pixel * 20);
}
