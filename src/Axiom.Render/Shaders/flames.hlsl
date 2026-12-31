// Fires: tongues of flame made from rising noise, and sparks. Uses the lists of mist.hlsl: Feet holds the place and the
// width of a fire, and Ways.x a number of its own.
struct FlameVaryings
{
    float4 clip : SV_Position;
    float2 uv : TEXCOORD0;   // across -1 to 1, up 0 to 1
    float4 look : TEXCOORD1; // strength, 1 for a spark, a number of its own, distance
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
    if (part < FlameTongues)
    {
        // Broad ones in the middle and small ones around it. They lean with the wind, more at the top.
        float a = part * 2.4 + seed, away = part == 0 ? 0 : 0.30, high = (part == 0 ? 1.55 : 0.75 + 0.45 * Roll(state)) * size;
        high *= 1 + 0.16 * sin(Eye.w * (5 + part) + a) + 0.10 * sin(Eye.w * 13.7 + a * 3);
        p.xz += float2(cos(a), sin(a)) * away * size;
        p += right * corner.x * size * (part == 0 ? 0.62 : 0.36) + float3(0, corner.y * high, 0);
        p.xz += Wind.xy * Wind.z * corner.y * corner.y * high * 0.55;
        o.look = float4(1, 0, a + seed * 7, length(p - Eye.xyz));
        o.uv = corner;
    }
    else
    {
        float life = 0.9 + 1.5 * Roll(state), turn = Eye.w / life + Roll(state), age = frac(turn);
        state = Scramble(state + (uint)floor(turn) * 17u);
        float a = Roll(state) * 6.28, b = Roll(state), c = Roll(state);
        p += float3(cos(a) * 0.28 * size * b, size * (0.35 + 1.1 * c) + age * life * (0.7 + 0.9 * b), sin(a) * 0.28 * size * b);
        p.xz += float2(sin(Eye.w * 3 + a * 5), cos(Eye.w * 2.6 + a * 3)) * age * 0.16 + Wind.xy * Wind.z * age * age * 1.6;
        float distance = length(p - Eye.xyz), wide = max(0.0035 + 0.004 * c, distance * 0.0008);
        p += (right * corner.x + normalize(RayUp.xyz) * (corner.y * 2 - 1)) * wide;
        o.look = float4(Roll(state) < 0.55 ? saturate((1 - age) * 3) : 0, 1, a, distance);
        o.uv = float2(corner.x, corner.y * 2 - 1);
    }
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}
#else

float4 FlameFragment(FlameVaryings input) : SV_Target0
{
    float strength = input.look.x;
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
    uint2 size;
    Nearness.GetDimensions(size.x, size.y);
    float behind = 1 / max(Nearness.SampleLevel(NearnessSampler, input.clip.xy / size, 0).r, 1e-5);
    // Red at the edges and the tips, orange, and yellow in the heart. At the foot you can look through.
    float heat = fire * (1.15 - 0.65 * t);
    float3 color = lerp(float3(1.5, 0.16, 0.015), float3(3.6, 1.05, 0.10), smoothstep(0.08, 0.42, heat));
    color = lerp(color, float3(6.5, 3.4, 0.85), smoothstep(0.42, 0.95, heat));
    return float4(Finish(color).rgb, saturate(fire * 1.7) * (0.35 + 0.5 * smoothstep(0, 0.3, t)) * strength * saturate((behind - input.look.w + 0.25) / 0.3));
}
#endif
