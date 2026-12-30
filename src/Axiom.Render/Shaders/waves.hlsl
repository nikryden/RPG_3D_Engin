// How water moves: long waves, ripples from wind and current, foam, and falling water.
#ifdef VERTEX
cbuffer Water : register(b1, space1)
#else
cbuffer Water : register(b1, space3)
#endif
{
    row_major float4x4 View; // the camera
    float4 Breeze;           // wind direction x and z, strength, seconds
    float4 Screen;           // size of a pixel, 0 to 1
    float4 Stirred[8];       // where something moves in the water: x, height, z, strength
};

/// Long waves: height, then slopes along x and z. Must match Swell in Water.cs.
float3 Swell(float2 xz, float depth)
{
    static const float3 Waves[4] = { float3(0, 13, 0.4), float3(0.55, 8.5, 0.3), float3(-0.75, 5.9, 0.2), float3(1.2, 4.1, 0.1) };
    float3 sum = 0;
    for (int i = 0; i < 4; i++)
    {
        float s, c;
        sincos(Waves[i].x, s, c);
        float2 way = float2(Breeze.x * c - Breeze.y * s, Breeze.x * s + Breeze.y * c);
        float k = 2 * PI / Waves[i].y, at = dot(xz, way) * k - Breeze.w * sqrt(9.8 * k);
        sum += Waves[i].z * float3(sin(at), way * k * cos(at));
    }
    return sum * (0.012 + 0.10 * Breeze.z * Breeze.z) * saturate(depth / 1.6);
}

#ifndef VERTEX
/// Smooth noise and its slopes.
float3 NoiseSlope(float2 x)
{
    float2 i = floor(x), f = x - i, u = f * f * f * (f * (f * 6 - 15) + 10), d = 30 * f * f * (f * (f - 2) + 1);
    float a = Hash2(i), b = Hash2(i + float2(1, 0)), c = Hash2(i + float2(0, 1)), e = Hash2(i + 1);
    float across = a - b - c + e;
    return float3(a + (b - a) * u.x + (c - a) * u.y + across * u.x * u.y, d * (float2(b - a, c - a) + across * u.yx));
}

/// Hides detail that is smaller than a pixel. What it hides makes the surface rougher instead.
float Visible(float2 at, float slope, inout float hidden)
{
    float show = 1 - smoothstep(0.25, 0.75, max(length(ddx(at)), length(ddy(at))));
    hidden += slope * slope * (1 - show * show);
    return show;
}

/// Small waves pushed by the wind, longer across it than along it.
float2 WindRipples(float2 xz, float strength, inout float hidden)
{
    static const float Turns[6] = { 0.35, -0.5, 0.8, -0.2, 0.55, -0.9 };
    float2 slope = 0;
    float size = 0.45; // waves per meter
    for (int i = 0; i < 6; i++)
    {
        float s, c;
        sincos(Turns[i], s, c);
        float2 way = float2(Breeze.x * c - Breeze.y * s, Breeze.x * s + Breeze.y * c), side = float2(-way.y, way.x);
        float2 at = float2(dot(xz, way) * size - Breeze.w * sqrt(1.56 * size), dot(xz, side) * size * 0.55) + i * 17.3;
        float steep = strength * (i < 2 ? 0.10 : 0.13);
        float2 n = NoiseSlope(at).yz * steep * Visible(at, steep, hidden);
        slope += way * n.x + side * n.y * 0.55;
        size *= 1.85;
    }
    return slope;
}

/// Waves carried along by a current. Two copies take turns, so the pattern can travel without being stretched.
float2 FlowRipples(float2 xz, float2 flow, float speed, inout float hidden, out float foam)
{
    float2 slope = 0, way = flow / max(speed, 0.01);
    foam = 0;
    float turn = Breeze.w * 0.7 + Noise2(xz * 0.35);
    float steep = 0.05 + 0.075 * min(speed, 2.5);
    for (int k = 0; k < 2; k++)
    {
        float phase = frac(turn + k * 0.5), weight = 1 - abs(phase * 2 - 1);
        float2 p = xz - flow * (phase - 0.5) / 0.7 + k * 31.7;
        float size = 1.2;
        for (int i = 0; i < 4; i++)
        {
            float2 at = p * size + i * 9.1;
            slope += NoiseSlope(at).yz * steep * Visible(at, steep * 0.5, hidden) * weight;
            size *= 1.9;
        }
        // Foam is drawn out along the current: the average of a few places up and down the stream.
        float streaks = 0;
        for (int j = -2; j <= 2; j++)
        {
            float2 at = p + way * j * 0.13 * (0.5 + speed);
            streaks += (Noise2(at * 2.3) * 0.5 + Noise2(at * 5.1 + 7) * 0.3 + Noise2(at * 11.7 + 3) * 0.2) / 5;
        }
        foam += weight * smoothstep(0.50, 0.66, streaks);
    }
    return slope;
}

/// Falling water: long white threads, as thin or full as the place. What we see at a place left the ledge some time
/// ago, longer the further it fell. So the threads stretch as they speed up, and never tear.
float Threads(float3 p, float3 normal, float fallen)
{
    float2 facing = normal.xz * normal.xz / max(dot(normal.xz, normal.xz), 1e-4);
    float left = Breeze.w - sqrt(fallen / 4.9 + 0.01), sum = 0;
    for (int i = 0; i < 2; i++)
    {
        float weight = i == 0 ? facing.x : facing.y;
        if (weight < 0.02) continue;
        // Threads wander sideways a little, and split up on the way down.
        float across = (i == 0 ? p.z : p.x) + 0.10 * (Noise2(float2(left * 1.3, i * 5 + 0.5)) - 0.5) * min(fallen, 3);
        sum += weight * (Noise2(float2(across * 1.5, left * 0.8) + i * 9) * 0.36 + Noise2(float2(across * 4.7, left * 2.6) + 5) * 0.28
            + Noise2(float2(across * 13, left * 5.5) + 11) * 0.22 + Noise2(float2(across * 31, left * 11) + 23) * 0.14);
    }
    return sum;
}

/// Small patches of foam that drift with the current, in the same two turns as the ripples. The drift must start over:
/// the current differs from place to place, so a pattern that is carried on forever is torn into grains.
float Froth(float2 xz, float2 flow)
{
    float turn = Breeze.w * 0.5 + Noise2(xz * 0.35), sum = 0;
    for (int k = 0; k < 2; k++)
    {
        float phase = frac(turn + k * 0.5);
        sum += (1 - abs(phase * 2 - 1)) * Fbm2(xz * 3.1 - flow * (phase - 0.5) * 1.2 + k * 31.7 + Breeze.w * 0.06);
    }
    return sum;
}

/// Bright moving lines where waves gather the sunlight on the bed.
float Caustics(float2 xz)
{
    float t = Breeze.w;
    float a = 1 - abs(NoiseSlope(xz * 2.1 + float2(t * 0.35, t * 0.22)).x * 2 - 1);
    float b = 1 - abs(NoiseSlope(xz.yx * 2.7 + float2(-t * 0.28, t * 0.31) + 5).x * 2 - 1);
    float lines = a * b;
    return lines * lines * lines * lines * 2.6;
}
#endif
