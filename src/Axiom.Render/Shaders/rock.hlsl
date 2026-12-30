// Natural rock: layers, broken faces and grain. Every part gives its height and its slope, so light falls on it exactly.

/// Smooth noise in xyz and, in w, its value: its slopes and height at once.
float4 NoiseSlope3(float3 x)
{
    float3 i = floor(x), f = x - i, u = f * f * (3 - 2 * f), d = 6 * f * (1 - f);
    float a = Hash(i), b = Hash(i + float3(1, 0, 0)), c = Hash(i + float3(0, 1, 0)), e = Hash(i + float3(1, 1, 0));
    float g = Hash(i + float3(0, 0, 1)), h = Hash(i + float3(1, 0, 1)), k = Hash(i + float3(0, 1, 1)), l = Hash(i + 1);
    float k1 = b - a, k2 = c - a, k3 = g - a, k4 = a - b - c + e, k5 = a - c - g + k, k6 = a - b - g + h, k7 = -a + b + c - e + g - h - k + l;
    return float4(d * float3(k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z, k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x, k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y),
        a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z);
}

/// Stone breaks along flat faces. Slope of the face in xyz, height in w. Own is a number for the piece, edge is 0 on its border.
float4 Broken(float3 p, out float own, out float edge)
{
    float3 cell = floor(p - 0.5), id = 0, middle = 0;
    float first = 9, second = 9;
    for (int i = 0; i < 8; i++)
    {
        float3 c = cell + float3(i & 1, i >> 1 & 1, i >> 2 & 1);
        float3 at = c + 0.5 + (float3(Hash(c), Hash(c + 17.1), Hash(c + 31.7)) - 0.5) * 0.8, away = at - p;
        float far = dot(away, away);
        if (far < first) { second = first; first = far; id = c; middle = at; }
        else second = min(second, far);
    }
    own = Hash(id + 5.3);
    edge = sqrt(second) - sqrt(first);
    float3 lean = float3(Hash(id + 41.3), Hash(id + 53.9), Hash(id + 67.7)) - 0.5;
    return float4(lean, dot(p - middle, lean) + own * 0.5);
}

struct Stone { float3 color; float height; float3 tilt; float hollow; };

/// Scale is how large its features are, 1 for a cliff. Pixel is the size of a pixel here in meters: smaller detail is left out.
Stone NaturalStone(float3 p, float3 n, float3 base, float scale, float pixel)
{
    float3 q = p / scale;
    pixel /= scale;
    float4 bend = NoiseSlope3(q * 0.45 + 9), bend2 = NoiseSlope3(q * 1.7 + 30);
    float4 bend3 = NoiseSlope3(q * 5.3 + 60);
    float3 warped = q + (float3(bend.w, bend2.w, bend2.x * 0.3 + 0.5) - 0.5) * float3(0.6, 0.35, 0.6) + (bend3.w - 0.5) * float3(0.16, 0.05, -0.16);

    Stone s;
    float3 slope = 0;
    float height = 0;

    // Layers, tilted a little. Some are hard and stick out, soft ones are worn away.
    float3 axis = normalize(float3(0.20, 1, 0.13));
    float along = dot(warped, axis) * 3.1 + (bend2.w - 0.5) * 0.35 + (bend3.w - 0.5) * 0.45, layer = floor(along), f = along - layer;
    float mine = Hash2(float2(layer, 3.1)), below = Hash2(float2(layer - 1, 3.1)), step0 = smoothstep(0, 0.34, f);
    float layered = smoothstep(0.30, 0.62, bend.w) * (1 - smoothstep(0.08, 0.25, pixel));
    height += lerp(below, mine, step0) * 0.075 * layered;
    float t = saturate(f / 0.34);
    slope += axis * (mine - below) * 6 * t * (1 - t) / 0.34 * 3.1 * 0.075 * layered;

    // Broken faces, large and small.
    float own, edge, own2, edge2;
    float4 large = Broken(warped * float3(0.85, 1.35, 0.85), own, edge);
    slope += large.xyz * float3(0.85, 1.35, 0.85) * 0.75 * (1 - smoothstep(0.3, 0.8, pixel));
    height += large.w * 0.16;
    float show = 1 - smoothstep(0.05, 0.16, pixel);
    own2 = 0.5; edge2 = 1;
    [branch] if (show > 0)
    {
        float4 small = Broken(warped * float3(3.4, 6.3, 3.4) + 11, own2, edge2);
        slope += small.xyz * float3(3.4, 6.3, 3.4) * 0.085 * show;
        height += small.w * 0.022 * show;
    }

    // Grain, from a hand down to a few millimeters.
    float grain = 0.5, size = 6.5, amount = 0.030;
    for (int i = 0; i < 4; i++)
    {
        float seen = 1 - smoothstep(0.25, 0.7, pixel * size);
        if (seen <= 0) break;
        float4 g = NoiseSlope3(q * size + i * 13.7);
        slope += g.xyz * size * amount * seen;
        height += (g.w - 0.5) * amount * seen;
        grain += (g.w - 0.5) * 0.42 * seen;
        size *= 2.3; amount *= 0.42;
    }

    float crack = 1 - smoothstep(0.0, 0.03, edge) * lerp(1, smoothstep(0, 0.05, edge2), 0.35 * show);
    crack *= smoothstep(0.45, 0.75, bend2.w) * (1 - smoothstep(0.04, 0.12, pixel));
    s.hollow = saturate(crack * 0.5 + (0.10 - height) * 2.2);

    // Color: grey next to warm brown, darker and lighter layers, rust that ran down, and pale lichen.
    float3 warm = base * float3(1.08, 0.96, 0.78), cool = base * float3(0.88, 0.94, 0.98);
    s.color = lerp(cool, warm, smoothstep(0.32, 0.72, bend.w * 0.55 + bend2.w * 0.3 + own * 0.15));
    s.color *= lerp(0.86, 1.12, lerp(own, own2, 0.5 * show)) * lerp(1, lerp(0.72, 1.18, mine), layered * 0.8) * lerp(0.35, 1.65, saturate(grain)) * lerp(0.62, 1.38, Fbm(q * 3.1 + 17));
    float rust = smoothstep(0.56, 0.80, ValueNoise(q * float3(1.9, 0.55, 1.9) + 70));
    s.color = lerp(s.color, s.color * float3(1.25, 0.86, 0.55), rust * 0.6);
    float lichen = smoothstep(0.62, 0.70, ValueNoise(q * 3.3 + 50) * 0.75 + grain * 0.25) * show;
    s.color = lerp(s.color, lerp(float3(0.36, 0.36, 0.27), float3(0.36, 0.27, 0.08), step(0.7, ValueNoise(q * 0.8 + 90))), lichen * 0.45);
    s.color *= lerp(1, 0.30, s.hollow);
    s.height = height * scale;
    s.tilt = slope;
    return s;
}

/// Turns a normal by the slope of what lies on the surface.
float3 Tilt(float3 n, float3 slope) { return normalize(n - (slope - n * dot(slope, n))); }

/// Moss likes flat, shaded and damp places. Returns how much there is.
float Moss(float3 p, float3 n, float damp, float hollow)
{
    float patches = Fbm(p * 0.9 + 12) * 0.6 + ValueNoise(p * 4.3) * 0.25;
    return smoothstep(0.50, 0.64, patches + n.y * 0.24 - 0.10 - n.z * 0.05 + damp * 0.16 + hollow * 0.10);
}

float3 MossColor(float3 p, float detail)
{
    float tufts = lerp(0.5, Fbm(p * 24), detail);
    return lerp(float3(0.030, 0.052, 0.008), float3(0.135, 0.175, 0.030), tufts) * lerp(0.75, 1.3, ValueNoise(p * 1.3 + 5));
}
