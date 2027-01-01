// Fires. The gas of a large one is worked out cell by cell (Blaze.cs), and here we look through it. Candles are tongues
// made from rising noise. Uses the lists of mist.hlsl: Feet holds the place and the width of a fire, Ways.x a number of
// its own, Ways.y is 1 outdoors, and Ways.zw how the air moves there.
static const float FireThinnest = 0.05, FireAcross = 2.6, FireUp = 2.6 * 52 / 32; // as in FireLayer.cs and Blaze.cs
struct FlameVaryings
{
    float4 clip : SV_Position;
    float2 uv : TEXCOORD0;   // across -1 to 1, up 0 to 1
    float4 look : TEXCOORD1; // strength, 1 for a spark, a number of its own, distance
    nointerpolation float4 foot : TEXCOORD2; // of a large fire: place and width
    nointerpolation float4 lean : TEXCOORD3; // where the wind blows it, and how it is turned
    float3 at : TEXCOORD4;   // a point on the way of the eye through the gas
};

#ifdef VERTEX
static const uint FlameParts = 26, FlameTongues = 6;

FlameVaryings FlameVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    static const float2 Corners[6] = { float2(-1, 0), float2(1, 0), float2(1, 1), float2(-1, 0), float2(1, 1), float2(-1, 1) };
    float4 foot = Feet[instance / FlameParts];
    uint part = instance % FlameParts, state = Scramble(instance * 6271u + 29u);
    float seed = Ways[instance / FlameParts].x, size = foot.w;
    float2 corner = Corners[id];
    float3 right = normalize(RayRight.xyz), p = foot.xyz;
    FlameVaryings o;
    bool large = size >= FireThinnest;
    o.foot = foot;
    float2 air = Ways[instance / FlameParts].zw;
    bool open = Ways[instance / FlameParts].y > 0.5;
    o.lean = float4(air * 1.25 / (length(air) + 4), sin(seed), cos(seed)); // more wind bends it less and less
    o.at = 0;
    if (large && part == 0)
    {
        // A sheet before the box of gas that hides all of it. The camera may be inside.
        float3 middle = p + float3(0, 0.5 * FireUp * size, 0), to = middle - Eye.xyz;
        float far = length(to), radius = length(float3(0.5 * FireAcross, 0.5 * FireUp, 0.5 * FireAcross)) * size, near = max(far - radius, 0.12);
        float wide = far > radius * 1.1 ? near * radius / sqrt(far * far - radius * radius) : near * 2.4;
        float3 ahead = to / max(far, 1e-3), side = normalize(cross(ahead, float3(0.001, 1, 0)));
        o.at = Eye.xyz + ahead * near + (side * corner.x + cross(side, ahead) * (corner.y * 2 - 1)) * wide;
        o.look = float4(1, 2, seed, far);
        o.uv = corner;
        p = o.at;
    }
    else if (large && part < FlameTongues) { o.look = 0; o.uv = 0; p = Eye.xyz; }
    else if (part < FlameTongues)
    {
        // Broad ones in the middle and small ones around it. They lean with the wind, more at the top.
        float a = part * 2.4 + seed, away = part == 0 ? 0 : 0.30, high = (part == 0 ? 1.55 : 0.75 + 0.45 * Roll(state)) * size;
        high *= 1 + 0.16 * sin(Eye.w * (5 + part) + a) + 0.10 * sin(Eye.w * 13.7 + a * 3);
        p.xz += float2(cos(a), sin(a)) * away * size;
        p += right * corner.x * size * (part == 0 ? 0.62 : 0.36) + float3(0, corner.y * high, 0);
        p.xz += o.lean.xy * corner.y * corner.y * high * 1.1;
        o.look = float4(1, 0, a + seed * 7, length(p - Eye.xyz));
        o.uv = corner;
    }
    else
    {
        float life = 0.9 + 1.5 * Roll(state), turn = Eye.w / life + Roll(state), age = frac(turn);
        state = Scramble(state + (uint)floor(turn) * 17u);
        float a = Roll(state) * 6.28, b = Roll(state), c = Roll(state);
        // Sparks are light: they go where the hot gas and then the wind carry them, and indoors up the chimney.
        float seconds = age * life, since = Eye.w - seconds;
        p += float3(cos(a) * 0.28 * size * b, size * (0.35 + 1.1 * c), sin(a) * 0.28 * size * b);
        for (int k = 0; k < 4; k++)
        {
            float t = (k + 0.5) * seconds / 4, mixed = open ? 1 - exp(-t * 2.5) : 0.35 * exp(-t * 2);
            float3 flow = float3(air.x, 0, air.y) * mixed + Eddies(p * 2.6 + float3(a, since * 0.8, 0)) * (open ? 0.35 : 0.16);
            flow.y += (0.7 + 0.9 * b) * (open ? exp(-t * 0.6) : 1 + t);
            if (!open) flow.xz -= (p.xz - foot.xz) * 1.6;
            p += flow * seconds / 4;
        }
        float distance = length(p - Eye.xyz), wide = max(0.0035 + 0.004 * c, distance * 0.0008);
        p += (right * corner.x + normalize(RayUp.xyz) * (corner.y * 2 - 1)) * wide;
        o.look = float4(large && Roll(state) < 0.55 ? saturate((1 - age) * 3) : 0, 1, a, distance);
        o.uv = float2(corner.x, corner.y * 2 - 1);
    }
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}
#else
Texture3D Gas : register(t4, space2); // how hot it is: x, z and up, see Blaze.cs
SamplerState GasSampler : register(s4, space2);

float Behind(float4 clip)
{
    uint2 size;
    Nearness.GetDimensions(size.x, size.y);
    return 1 / max(Nearness.SampleLevel(NearnessSampler, clip.xy / size, 0).r, 1e-5);
}

/// What glows in a fire is soot. Its color follows from how hot it is, as that of iron.
float3 Glowing(float heat)
{
    float3 color = lerp(float3(0.9, 0.06, 0.004), float3(3.6, 0.75, 0.05), smoothstep(0.10, 0.42, heat));
    color = lerp(color, float3(8.0, 3.3, 0.55), smoothstep(0.35, 0.72, heat));
    return lerp(color, float3(13, 8.2, 2.9), smoothstep(0.70, 1.0, heat));
}

/// Goes along the eye through the box of gas, and adds up what glows there and what it hides.
float4 Burning(FlameVaryings input)
{
    float size = input.foot.w;
    float3 eye = CameraPosition.xyz, ray = normalize(input.at - eye), foot = input.foot.xyz;
    float3 low = float3(-0.5 * FireAcross, 0, -0.5 * FireAcross) * size, high = float3(0.5 * FireAcross, FireUp, 0.5 * FireAcross) * size;
    // The wind may blow it out of its box.
    float2 lean = input.lean.xy * size * 1.6;
    low.xz += min(lean, 0);
    high.xz += max(lean, 0);
    float3 one = (low + foot - eye) / ray, other = (high + foot - eye) / ray, first = min(one, other), last = max(one, other);
    float from = max(max(first.x, max(first.y, first.z)), 0.02), to = min(min(last.x, min(last.y, last.z)), Behind(input.clip));
    if (to <= from) return 0;
    static const int Steps = 40;
    float pace = (to - from) / Steps, dice = frac(52.9829189 * frac(dot(input.clip.xy, float2(0.06711056, 0.00583715))));
    float3 light = 0;
    float clear = 1;
    for (int i = 0; i < Steps; i++)
    {
        float3 p = (eye + ray * (from + (i + dice) * pace) - foot) / size;
        float up = p.y / FireUp;
        p.xz -= input.lean.xy * up * up * 1.6;
        p.xz = float2(p.x * input.lean.w - p.z * input.lean.z, p.x * input.lean.z + p.z * input.lean.w);
        // Finer wisps than the cells can hold.
        float3 wisp = p * 7 + float3(0, -Air.y * 6, input.look.z);
        p += (float3(ValueNoise(wisp), ValueNoise(wisp + 17), ValueNoise(wisp + 41)) - 0.5) * 0.12 * smoothstep(0, 0.5, p.y);
        float heat = Gas.SampleLevel(GasSampler, float3(p.xz / FireAcross + 0.5, p.y / FireUp), 0).r;
        // Just above the wood the gas is clear, and only then begins to glow.
        float thick = smoothstep(0.10, 0.55, heat) * (0.15 + 0.85 * smoothstep(0.02, 0.45, p.y));
        float hides = 1 - exp(-thick * pace / size * 3.4);
        light += clear * hides * Glowing(heat * (1.05 - 0.35 * up));
        clear *= 1 - hides;
    }
    return float4(light / max(1 - clear, 1e-4), 1 - clear);
}

float4 FlameFragment(FlameVaryings input) : SV_Target0
{
    float strength = input.look.x;
    if (input.look.y > 1.5)
    {
        float4 fire = Burning(input);
        return float4(Finish(fire.rgb).rgb, fire.a);
    }
    if (input.look.y > 0.5)
        return float4(Finish(float3(9, 3.2, 0.6)).rgb, strength * saturate(1.3 - length(input.uv) * 1.3));
    float t = input.uv.y, own = input.look.z, time = Air.y;
    // Noise that rises, faster and finer at the top, bends the flame and tears off its tips.
    float slow = Noise2(float2(input.uv.x * 1.3 + own * 5, t * 1.7 - time * 1.9 + own)) - 0.5, fast = Noise2(float2(input.uv.x * 3.4 + own * 11, t * 4.2 - time * 4.1)) - 0.5;
    float x = input.uv.x + (slow * 1.15 + fast * 0.40) * t;
    float wide = 0.62 * pow(saturate(t * 6), 0.6) * pow(saturate(1 - t), 0.72) + 0.02;
    float inside = 1 - abs(x) / wide;                        // 1 in the heart and 0 at the edge
    float torn = Fbm2(float2(x * 2.8 + own * 3, t * 3.0 - time * 3.0)) - 0.30 - 0.05 * t;
    float fire = saturate(inside * 1.5) * saturate(torn * 4.5 + (1 - t) * 0.9);
    fire *= saturate(t * 9);
    float behind = Behind(input.clip);
    // Red at the edges and the tips, orange, and yellow in the heart. At the foot you can look through.
    float heat = fire * (1.15 - 0.65 * t);
    float3 color = lerp(float3(1.5, 0.16, 0.015), float3(3.6, 1.05, 0.10), smoothstep(0.08, 0.42, heat));
    color = lerp(color, float3(6.5, 3.4, 0.85), smoothstep(0.42, 0.95, heat));
    return float4(Finish(color).rgb, saturate(fire * 1.7) * (0.35 + 0.5 * smoothstep(0, 0.3, t)) * strength * saturate((behind - input.look.w + 0.25) / 0.3));
}
#endif
