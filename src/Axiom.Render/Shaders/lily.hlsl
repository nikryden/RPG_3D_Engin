// Water lilies: see LilyShapes.cs for what the vertices say. Own is a number from 0 to 1 for each leaf and flower.

/// Veins of a leaf: they run from the stem to the edge and fork twice on the way. How near the closest one is, in meters.
float LilyVeins(float2 local, float r, float veins)
{
    float turn = atan2(-local.y, local.x);
    float around = (turn < 0 ? turn + 2 * PI : turn) * veins / (2 * PI) + (Noise2(local * 55) - 0.5) * 0.16;
    float f = abs(frac(around) - 0.5);
    f = abs(f - 0.25 * smoothstep(0.42, 1.05, r));
    f = abs(f - 0.125 * smoothstep(0.70, 1.10, r));
    return f * 2 * PI / veins * length(local);
}

void LilyPlant(inout Material m, inout float height, inout float thirst, float3 local, float4 data, float4 more, float pixel, float distance)
{
    float own = data.x, r = more.x, part = round(more.y * 255 / 80);
    bool under = data.y > 0.5;
    if (part < 0.5)
    {
        float old = smoothstep(0.62, 1, own), young = smoothstep(0.22, 0, own), hue = frac(own * 7.3), detail = exp(-distance / 5);
        float veins = 15 + floor(hue * 5), near = LilyVeins(local.xz, r, veins), wide = lerp(0.0017, 0.0005, saturate(r)), soft = max(wide, pixel);
        float vein = (1 - smoothstep(soft * 0.35, soft * 1.1, near)) * wide / soft;
        float2 place = local.xz * 40 + own * 50;
        float blotch = Fbm2(place * 0.8), grain = Fbm2(place * 6);
        float3 green = lerp(float3(0.030, 0.062, 0.013), float3(0.062, 0.092, 0.020), hue);
        green = lerp(green, float3(0.105, 0.075, 0.024), young * 0.75);       // young leaves are bronze
        green = lerp(green, float3(0.165, 0.145, 0.026), old * (0.35 + 0.6 * smoothstep(0.35, 0.65, blotch))); // old ones turn yellow
        m.color = green * lerp(0.72, 1.28, blotch) * lerp(0.86, 1.14, grain) * lerp(1.18, 0.95, r);
        m.color = lerp(m.color, m.color * 1.55 + float3(0.022, 0.026, 0.006), vein * (under ? 0.9 : 0.62));
        // The edge dries first: a thin reddish line on fresh leaves, a ragged brown band on old ones.
        float worn = (0.018 + 0.22 * old + 0.05 * hue) * lerp(0.2, 1.6, Fbm2(place * 1.7 + 9));
        float dry = smoothstep(1 - worn, 1 - worn * 0.45, r);
        m.color = lerp(m.color, lerp(float3(0.145, 0.090, 0.026), float3(0.090, 0.046, 0.018), grain), dry * 0.88);
        // Brown spots with a yellow ring, and holes where something ate.
        float spots = Noise2(place * 2.3 + 77) * 0.7 + Noise2(place * 5.1) * 0.3, rare = lerp(0.90, 0.68, max(old, 0.35 * hue));
        m.color = lerp(m.color, float3(0.190, 0.170, 0.030), smoothstep(rare - 0.07, rare, spots) * 0.6);
        m.color = lerp(m.color, float3(0.062, 0.034, 0.014), smoothstep(rare, rare + 0.03, spots) * 0.9);
        if (own > 0.45 && spots > rare + 0.075 && r > 0.25) discard;
        if (under) m.color = lerp(m.color, float3(0.155, 0.060, 0.045) * (0.7 + 0.6 * blotch), 0.75);
        // Between the veins the leaf bulges a little.
        height = (smoothstep(0, 0.0065, near) * 0.00075 + grain * 0.00022) * detail * (1 - smoothstep(0.0012, 0.004, pixel));
        m.roughness = lerp(lerp(0.34, 0.47, grain), 0.85, max(dry, under ? 0.6 : 0));
        m.through = m.color * lerp(float3(1.25, 1.35, 0.42), float3(1.5, 1.2, 0.5), max(old, young)) * (1 - 0.45 * vein) * 0.75;
        m.soft = 0.22;
        thirst = 0.12;
    }
    else if (part < 1.5) m.color = lerp(float3(0.055, 0.050, 0.018), float3(0.045, 0.028, 0.014), r);
    else if (part < 2.5)
    {
        // White, or pink with more color at the heart.
        bool pink = own > 0.58;
        float lines = 0.5 + 0.5 * sin(atan2(local.z, local.x) * 160);
        m.color = pink ? lerp(float3(0.48, 0.08, 0.18), float3(0.68, 0.38, 0.47), smoothstep(0.05, 0.95, r + (own - 0.8) * 0.8)) : lerp(float3(0.52, 0.53, 0.32), float3(0.66, 0.65, 0.62), smoothstep(0.05, 0.45, r));
        m.color *= lerp(0.93, 1, lines);
        if (under && data.z > 0.5) m.color = lerp(float3(0.085, 0.110, 0.032), m.color, 0.25 * smoothstep(0.6, 1, r));
        m.open = lerp(0.55, 1, smoothstep(0, 0.6, r));
        m.through = m.color * 0.35 * m.open;
        m.soft = 0.5;
        m.roughness = 0.6;
        thirst = 0.06;
    }
    else
    {
        m.color = lerp(float3(0.42, 0.17, 0.01), float3(0.58, 0.32, 0.03), r);
        m.soft = 0.4;
        m.open = 0.8;
        m.through = m.color * 0.3;
        thirst = 0.1;
    }
}
