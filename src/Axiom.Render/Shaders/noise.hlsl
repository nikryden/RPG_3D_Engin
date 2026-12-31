// Repeatable noise and the look of growing grass, shared by vertex and fragment shaders.
static const float PI = 3.14159265;

/// Dice for things that are numbered, such as blades of grass and drops.
uint Scramble(uint v)
{
    v = v * 747796405u + 2891336453u;
    v = ((v >> ((v >> 28) + 4)) ^ v) * 277803737u;
    return (v >> 22) ^ v;
}
float Roll(inout uint state) { state = Scramble(state); return state / 4294967296.0; }

float Hash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float ValueNoise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    return lerp(
        lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x),
             lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
        lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
             lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

float Fbm(float3 p)
{
    float sum = 0, weight = 0.5;
    for (int i = 0; i < 4; i++) { sum += weight * ValueNoise(p); p = p * 2.03 + 7.1; weight *= 0.5; }
    return sum / 0.9375;
}

float Hash2(float2 p) { return Hash(float3(p, 0.37)); }

float Noise2(float2 x)
{
    float2 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash2(i), Hash2(i + float2(1, 0)), f.x), lerp(Hash2(i + float2(0, 1)), Hash2(i + 1), f.x), f.y);
}

float Fbm2(float2 p)
{
    float sum = 0, weight = 0.5;
    for (int i = 0; i < 4; i++) { sum += weight * Noise2(p); p = float2(p.x * 1.62 - p.y * 1.22, p.x * 1.22 + p.y * 1.62) + 7.1; weight *= 0.5; }
    return sum / 0.9375;
}

/// The color of grass at a place, from lush to dry. Blades and the ground below them use the same.
float3 GrassTint(float2 xz)
{
    float dry = smoothstep(0.46, 0.80, Fbm2(xz * 0.045) + (Noise2(xz * 0.8) - 0.5) * 0.22);
    float3 tint = lerp(float3(0.066, 0.132, 0.018), float3(0.138, 0.150, 0.040), dry);
    return tint * lerp(0.75, 1.2, Noise2(xz * 0.31 + 40));
}

/// How strongly hand-made paint covers the natural ground. Noise makes the edges ragged.
/// Paint is stored once per meter, so its edges would run straight from point to point. Noise of several sizes frays them.
float PaintCover(float total, float2 xz)
{
    float fray = (Fbm2(xz * 0.9) - 0.5) * 0.55 + (Fbm2(xz * 2.9 + 21) - 0.5) * 0.65 + (Noise2(xz * 11) - 0.5) * 0.16;
    return smoothstep(0.20, 0.68, total + fray * smoothstep(0, 0.12, total) * smoothstep(1.02, 0.8, total));
}

/// Natural ground by steepness: x is grass, y is earth, z is rock.
float3 NaturalGround(float steep, float2 xz)
{
    steep += (Fbm2(xz * 0.9 + 9) - 0.5) * 0.10 + (Fbm2(xz * 2.7 + 5) - 0.5) * 0.09;
    float bare = smoothstep(0.11, 0.21, steep), rock = smoothstep(0.17, 0.27, steep);
    // Small worn patches also on flat ground.
    bare = max(bare, smoothstep(0.74, 0.84, Fbm2(xz * 0.21 + 60)) * 0.9);
    return float3((1 - bare) * (1 - rock), bare * (1 - rock), rock);
}
