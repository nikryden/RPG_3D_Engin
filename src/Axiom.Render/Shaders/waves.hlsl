// How water moves: long waves, ripples from wind and current, foam, and falling water.
#ifdef VERTEX
cbuffer Water : register(b1, space1)
#else
cbuffer Water : register(b1, space3)
#endif
{
    row_major float4x4 View; // the camera
    float4 Breeze;           // wind direction x and z, strength, seconds
    float4 Screen;           // size of a pixel, 0 to 1. Then how muddy the water is
    float4 Ripples[48];      // where something moved in the water: x, height, z, strength. Newest first
    float4 Ages[12];         // how long ago, in seconds, four in each
    float4 Silt[24];         // mud that was stirred up: x, height, z, strength. Newest first
    float4 SiltAges[6];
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
    return sum * (0.012 + 0.10 * Breeze.z * Breeze.z) * (1 - smoothstep(0.004, 0.035, Cold.y)) * saturate(depth / 1.6);
}

/// Smooth noise and its slopes.
float3 NoiseSlope(float2 x)
{
    float2 i = floor(x), f = x - i, u = f * f * f * (f * (f * 6 - 15) + 10), d = 30 * f * f * (f * (f - 2) + 1);
    float a = Hash2(i), b = Hash2(i + float2(1, 0)), c = Hash2(i + float2(0, 1)), e = Hash2(i + 1);
    float across = a - b - c + e;
    return float3(a + (b - a) * u.x + (c - a) * u.y + across * u.x * u.y, d * (float2(b - a, c - a) + across * u.yx));
}

/// Waves of fast water over a rough bed. They almost stand still while the water runs through them. Height, then slopes.
float3 Chop(float2 xz, float2 flow, float rapid)
{
    float turn = Breeze.w * 0.45 + Noise2(xz * 0.35);
    float3 sum = 0;
    for (int k = 0; k < 2; k++)
    {
        float phase = frac(turn + k * 0.5);
        float2 p = xz - flow * (phase - 0.5) * 0.75 + k * 31.7;
        float3 a = NoiseSlope(p * 0.8), b = NoiseSlope(p * 1.9 + 7);
        sum += (1 - abs(phase * 2 - 1)) * (float3(a.x - 0.5, a.yz * 0.8) + 0.45 * float3(b.x - 0.5, b.yz * 1.9));
    }
    return sum * rapid * 0.62;
}

/// Falling water: long white threads, as thin or full as the place. What we see at a place left the ledge some time
/// ago, longer the further it fell. So the threads stretch as they speed up, and never tear.
float Threads(float3 p, float3 normal, float fallen, float layer)
{
    float2 facing = normal.xz * normal.xz / max(dot(normal.xz, normal.xz), 1e-4);
    float left = Breeze.w - sqrt(fallen / 4.9 + 0.01) + layer * 3.7, sum = 0;
    for (int i = 0; i < 2; i++)
    {
        float weight = i == 0 ? facing.x : facing.y;
        if (weight < 0.02) continue;
        // Threads wander sideways a little, and split up on the way down.
        float across = (i == 0 ? p.z : p.x) + layer * 7.3 + 0.10 * (Noise2(float2(left * 1.3, i * 5 + 0.5)) - 0.5) * min(fallen, 3);
        sum += weight * (Noise2(float2(across * 1.3, left * 1.5) + i * 9) * 0.38 + Noise2(float2(across * 3.9, left * 3.4) + 5) * 0.28
            + Noise2(float2(across * 11, left * 6.5) + 11) * 0.20 + Noise2(float2(across * 29, left * 13) + 23) * 0.14);
    }
    return sum;
}

/// Water leaves the ledge in clumps, so the curtain swells and thins on its way down. In meters, outwards.
float Swelling(float3 p, float3 normal, float fallen, float layer)
{
    float left = Breeze.w - sqrt(fallen / 4.9 + 0.01) + layer * 3.7;
    float2 side = normalize(float2(-normal.z, normal.x) + 1e-5);
    float lumps = Noise2(float2(dot(p.xz, side) * 1.5 + layer * 5, left * 2.2)) * 0.65 + Noise2(float2(dot(p.xz, side) * 3.7, left * 4.6 + layer * 9)) * 0.35;
    return (lumps - 0.4) * min(0.03 + fallen * 0.16, 0.75);
}

#ifndef VERTEX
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

/// Waves carried along by a current: long ridges that lie along it, as over a rough bed, and small ones across it. Two
/// copies take turns, so the pattern can travel without being stretched. The pattern is turned into the current in steps
/// of an eighth of a half turn and mixed between two of them: turned smoothly, it would be twisted into spirals.
/// Flecks are the bubbles that drift along, 0 to 1.
float2 FlowRipples(float2 xz, float2 flow, float speed, inout float hidden, out float flecks)
{
    float2 slope = 0;
    flecks = 0;
    float beat = Breeze.w * 0.55 + Noise2(xz * 0.35), steep = 0.045 + 0.075 * min(speed, 2.2);
    float turn = atan2(flow.y, flow.x) / PI * 8, part = turn - floor(turn);
    for (int d = 0; d < 2; d++)
    {
        float share = d == 0 ? 1 - part : part, s, c;
        share = smoothstep(0.15, 0.85, share);
        if (share < 0.01) continue;
        sincos((floor(turn) + d) * PI / 8, s, c);
        float2 way = float2(c, s), side = float2(-s, c);
        for (int k = 0; k < 2; k++)
        {
            float phase = frac(beat + k * 0.5), weight = (1 - abs(phase * 2 - 1)) * share, size = 0.9;
            float2 p = float2(dot(xz, way) - speed * (phase - 0.5) / 0.55, dot(xz, side)) + k * 31.7;
            for (int i = 0; i < 4; i++)
            {
                float2 squeeze = float2(i < 2 ? 0.42 : 0.70, 1.25) * size, at = p * squeeze + i * 9.1;
                float2 n = NoiseSlope(at).yz * squeeze / size * steep * Visible(at, steep * 0.5, hidden) * weight;
                slope += way * n.x + side * n.y;
                size *= 2.1;
            }
            flecks += weight * smoothstep(0.62, 0.80, Noise2(p * float2(0.9, 5.5) + 3) * 0.42 + Noise2(p * float2(4, 17)) * 0.30 + Noise2(p * float2(17, 41)) * 0.28);
        }
    }
    return slope;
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

/// Foam as it lies on wild water: a white web with holes, that closes where there is more of it. Amount is 0 to 1.
float Web(float2 xz, float2 flow, float amount)
{
    float turn = Breeze.w * 0.7 + Noise2(xz * 0.35), sum = 0;
    for (int k = 0; k < 2; k++)
    {
        float phase = frac(turn + k * 0.5);
        float2 p = xz - flow * (phase - 0.5) / 0.7 + k * 31.7;
        p += (float2(Noise2(p * 1.9), Noise2(p * 1.9 + 40)) - 0.5) * 0.55;
        float a = 1 - abs(Noise2(p * 1.7) * 2 - 1), b = 1 - abs(Noise2(p * 4.1 + 9) * 2 - 1), c = 1 - abs(Noise2(p * 9.7 + 3) * 2 - 1);
        sum += (1 - abs(phase * 2 - 1)) * (a * 0.42 + b * 0.36 + c * 0.22);
    }
    float edge = lerp(0.95, 0.30, amount);
    return smoothstep(edge, edge + 0.20, sum);
}

/// Foam seen close by: a heap of bubbles of a few sizes. Amount is how much lies here, 0 to 1. Slopes of its surface in xy,
/// how much of the light gets there in z, and how much it covers in w. Size is bubbles per meter. Loose bubbles float
/// side by side as a thin froth, and do not heap up.
float4 Suds(float2 xz, float amount, float pixel, float size, bool loose)
{
    float3 lumps = NoiseSlope(xz * 11);
    float4 o = float4(-lumps.yz * 0.5, 0.45 + 0.75 * lumps.x, 0);
    float full = amount * 1.5 + (lumps.x - 0.5) * 0.9, cover = smoothstep(0.55, 0.85, full);
    if (loose) o = float4(0, 0, 0.9, 0);
    if (loose) cover = 0.35 * amount * lumps.x * smoothstep(0.1, 0.5, pixel * size); // too far away to see single ones
    for (int k = 0; k < 2; k++)
    {
        float show = 1 - smoothstep(0.15, 0.45, pixel * size);
        if (show <= 0) break;
        float2 p = xz * size + k * 11.3, cell = floor(p), to = 0;
        float best = 9, own = 0;
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                float2 c = cell + float2(i, j), away = p - c - float2(Hash2(c), Hash2(c + 57.3));
                float d = dot(away, away) / (0.45 + 0.75 * Hash2(c + 91.7));
                if (d < best) { best = d; to = away; own = Hash2(c + 23.1); }
            }
        // Each bubble is a dome, dark where it meets the next. At the rim of the heap only single ones are left.
        float dome = saturate(1 - best * 1.7);
        o.xy += to * show * (k == 0 ? 1.7 : 1.1);
        o.z *= lerp(1, 0.45 + 0.65 * sqrt(dome), show);
        cover = max(cover, show * smoothstep(0, 0.12, dome) * step(own, saturate(full * 1.5 - 0.25)));
        size *= 2.3;
    }
    o.w = cover;
    return o;
}

struct Surf
{
    float reach; // how far the water has run up on land, in meters
    float wet;   // how far up the sand is still wet
    float foam;  // how much foam lies here, 0 to 1: a thin roll along the edge
    float roll;  // how it is rounded: slope towards the shore, above 0 at the front
    float behind; // how far behind that edge this is, so that the foam can ride on it
    float crest; // slope of the wave that comes in, towards the shore
};

/// Small waves that run up a beach: fast up, slowly back. Two take turns, and each has an edge of its own. Shore is the
/// distance to the calm waterline, above 0 in the water.
Surf Breakers(float2 xz, float shore, float strength)
{
    Surf o = (Surf)0;
    for (int k = 0; k < 2; k++)
    {
        float turn = Breeze.w / 9 + Noise2(xz * 0.09) * 1.6 + k * 0.5, own = floor(turn), phase = turn - own;
        float lobes = Noise2(xz * 0.45 + own * 13.7 + k * 5) * 0.62 + Noise2(xz * 1.35 + own * 7.3) * 0.27 + Noise2(xz * 3.6 + own * 3.1) * 0.11;
        float size = (0.15 + 1.15 * smoothstep(0.2, 0.8, lobes)) * strength;
        float up = phase < 0.2 ? sin(phase / 0.2 * PI / 2) : 0.5 + 0.5 * cos(min((phase - 0.2) / 0.5, 1) * PI);
        float behind = shore + up * size, old = saturate((phase - 0.15) / 0.6);
        o.reach = max(o.reach, up * size);
        o.wet = max(o.wet, size * (phase < 0.2 ? up : 1 - 0.45 * (phase - 0.2) / 0.8));
        // The water pushes a thin roll of foam in front of it, thicker here, broken there, that slowly falls together.
        float full = smoothstep(0, 0.08, phase) * (1 - old) * min(strength * 1.3, 1);
        float breadth = (0.07 + 0.42 * lobes * lobes) * (0.75 + 0.5 * min(strength, 1.4)), into = behind / breadth;
        float heap = smoothstep(0, 0.10, into) * (0.25 + 0.75 * smoothstep(0.75, 0.12, into)) * smoothstep(1, 0.6, into) * full * smoothstep(0.30, 0.62, Noise2(xz * 1.9 + own * 5.3 + k * 9) + 0.25 * strength);
        if (heap > o.foam) { o.foam = heap; o.behind = behind + own * 3.7 + k; o.roll = lerp(1.5, -0.35, smoothstep(0, 0.35, into)); }
        // The same wave before it arrives.
        float off = shore - (1 - phase) * 4.2, near = smoothstep(3.4, 0.4, shore) * smoothstep(0, 0.35, shore), wide = 0.20 + 0.10 * shore;
        o.crest += off / wide * exp(-off * off / (2 * wide * wide)) * near * 0.30 * strength * (0.4 + lobes);
    }
    return o;
}

/// Mud from the bed around the feet of whoever wades: clouds that grow, curl and thin out. 0 to 1.
float Stirred(float3 p)
{
    float sum = 0;
    for (int i = 0; i < 24 && Silt[i].w > 0; i++)
    {
        float2 away = p.xz - Silt[i].xz;
        float age = SiltAges[i / 4][i % 4], wide = 0.16 + 0.36 * sqrt(age);
        if (dot(away, away) > 9 * wide * wide || abs(p.y - Silt[i].y) > 0.8) continue;
        // Curls: the place is bent by a noise that has its own turn in every cloud.
        float2 bend = float2(Noise2(p.xz * 2.1 + i * 3.7 + age * 0.12), Noise2(p.xz * 2.1 + 31 + age * 0.12)) - 0.5;
        float2 at = away + bend * wide * 1.5;
        float lumps = 0.45 + 1.1 * Fbm2((p.xz + bend * 0.5) * 3.3 + age * 0.05);
        sum += Silt[i].w * exp(-dot(at, at) / (wide * wide)) * lumps * smoothstep(0, 0.35, age) * pow(saturate(1 - age / 14), 1.3);
    }
    return 1 - exp(-sum * 2.4);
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
