// Ice on still water: clear and dark while thin, then milky, with cracks, bubbles, frost and snow.
#ifndef VERTEX
struct Sheet
{
    float cover;   // how much of the pixel is ice
    float milk;    // how white it is inside
    float snow;    // what lies on it
    float2 slope;
    float rough, wet;
};

/// The distance to the edges of irregular fields, and a number for the field. Cracks run along these edges.
float2 Fields(float2 x)
{
    float2 cell = floor(x), f = x - cell, nearest = 0;
    float least = 8, own = 0;
    for (int j = -1; j <= 1; j++)
        for (int i = -1; i <= 1; i++)
        {
            float2 g = float2(i, j), r = g + float2(Hash2(cell + g), Hash2(cell + g + 71.3)) - f;
            float d = dot(r, r);
            if (d < least) { least = d; nearest = r; own = Hash2(cell + g + 13.1); }
        }
    float edge = 8;
    for (int k = -1; k <= 1; k++)
        for (int l = -1; l <= 1; l++)
        {
            float2 g = float2(l, k), r = g + float2(Hash2(cell + g), Hash2(cell + g + 71.3)) - f, apart = r - nearest;
            if (dot(apart, apart) > 1e-4) edge = min(edge, dot((nearest + r) / 2, normalize(apart)));
        }
    return float2(edge, own);
}

/// White lines in the ice, seen from the side as walls that reach down into it.
float Cracks(float2 xz, float size, float thin, float pixel)
{
    float2 bent = xz + (float2(Noise2(xz * 0.9), Noise2(xz * 0.9 + 40)) - 0.5) * 0.9 + (float2(Noise2(xz * 6), Noise2(xz * 6 + 17)) - 0.5) * 0.07;
    float2 f = Fields(bent / size);
    float there = smoothstep(0.24, 0.42, Noise2(xz * 0.7 / size + 5) * 0.6 + f.y * 0.4), wide = thin * (0.5 + Noise2(xz * 3));
    return there * smoothstep(wide + pixel, 0, f.x * size) * saturate(wide / (pixel * 0.7 + 1e-4));
}

/// How thick the ice is over water of a depth. Must match Ice.Thickness in Climate.cs, but the edge is ragged here.
float IceThickness(float2 xz, float depth, float speed)
{
    float still = smoothstep(0.075, 0.045, speed), t = Cold.y;
    float thick = max(t - 0.03 * saturate(depth / 2) - Cold.z * 0.03 * exp(-depth / 0.12), 0) * still;
    // Along a stream only the brim freezes, where hardly any water moves.
    float brim = min(t, 0.03) * smoothstep(0.16, 0.02, depth + 0.05 * speed + 0.10 * (Fbm2(xz * 2.1) - 0.5)) * (1 - Cold.z) * (1 - still);
    return max(thick, brim);
}

Sheet IceAt(float3 p, float3 v, float depth, float speed, float distance)
{
    Sheet o = (Sheet)0;
    float thick = IceThickness(p.xz, depth, speed);
    [branch] if (thick <= 0) return o;
    float ragged = Fbm2(p.xz * 0.55 + 7) * 0.6 + Noise2(p.xz * 2.6) * 0.25 + Noise2(p.xz * 9) * 0.15 - 0.5;
    float pixel = max(length(ddx(p.xz)), length(ddy(p.xz)));
    o.cover = smoothstep(0, 0.0015 + pixel * 0.02, thick + ragged * 0.018 - 0.004);
    [branch] if (o.cover <= 0) return o;
    float near = exp(-distance / 14), inside = min(thick, 0.12);
    // Looked at from the side, what is deeper in the ice moves.
    float2 deep = p.xz - v.xz / max(v.y, 0.25) * inside * 0.75;
    float clouds = Fbm2(p.xz * 0.33 + 20), patch = Fbm2(p.xz * 1.3 + 3);
    o.milk = saturate(smoothstep(0.01, 0.10, thick) * lerp(0.04, 0.58, smoothstep(0.40, 0.72, clouds * 0.7 + patch * 0.3)));
    float lines = max(Cracks(p.xz, 3.7, 0.016, pixel), Cracks(deep, 3.7, 0.07, pixel) * 0.42);
    lines = max(lines, max(Cracks(p.xz + 31, 1.15, 0.006, pixel) * 0.65, Cracks(deep + 31, 1.15, 0.03, pixel) * 0.24) * saturate(1.3 - pixel * 30));
    o.milk = max(o.milk, lines * smoothstep(0.015, 0.05, thick));
    // Bubbles that froze one above the other.
    [branch] if (near > 0.1)
        for (int k = 1; k <= 2; k++)
        {
            float2 q = (p.xz - v.xz / max(v.y, 0.25) * inside * 0.45 * k) * (k == 1 ? 9 : 14) + k * 17.3, c = floor(q);
            float own = Hash2(c), r = length(frac(q) - 0.5 - (float2(Hash2(c + 3), Hash2(c + 9)) - 0.5) * 0.5), size = 0.05 + 0.22 * own * own;
            o.milk = max(o.milk, step(0.68, Noise2(p.xz * 0.8 + k * 7) + 0.25 * own) * smoothstep(size, size * 0.7, r) * 0.55 * near);
        }
    o.wet = Cold.z * smoothstep(0.62, 0.40, patch);
    // Wind blows snow off the ice, so there is less than on land. It lies in streaks and against the shore.
    float2 along = float2(dot(p.xz, Breeze.xy), dot(p.xz, float2(-Breeze.y, Breeze.x)));
    float drift = Fbm2(along * float2(0.10, 0.34)) * 0.7 + Fbm2(along * float2(0.7, 2.2) + 9) * 0.3 + 0.14 * smoothstep(0.7, 0, depth);
    o.snow = smoothstep(0.66, 0.50, 1.26 - drift - Weather.y * 0.54) * smoothstep(0.01, 0.12, Weather.y) * smoothstep(0.02, 0.05, thick);
    o.milk = max(o.milk, Cold.w * 0.30 * smoothstep(0.35, 0.85, Noise2(p.xz * 5) * 0.5 + exp(-distance / 4) * Noise2(p.xz * 45) * 0.4 + 0.25));
    float3 bumps = NoiseSlope(p.xz * 1.9), fine = NoiseSlope(p.xz * 11);
    o.slope = bumps.yz * 0.012 + fine.yz * 0.016 * near * (1 - o.wet);
    o.slope += NoiseSlope(p.xz * 2.7 + 50).yz * 0.10 * o.snow + NoiseSlope(p.xz * 26).yz * 0.05 * near * o.snow;
    o.rough = lerp(lerp(0.13, 0.42, o.milk), 0.10, o.wet);
    return o;
}
#endif
