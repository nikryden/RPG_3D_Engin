// Mist and spray where waterfalls land, and smoke from chimneys.
#ifdef VERTEX
cbuffer Mist : register(b1, space1)
{
    float4 Feet[32]; // where water lands: x, height, z, and how far it fell. For smoke: the top of the chimney
    float4 Ways[32]; // the direction it came from: x and z. Then 1 for smoke
};
#endif

struct MistVaryings
{
    float4 clip : SV_Position;
    float2 uv : TEXCOORD0;
    float4 look : TEXCOORD1; // strength, 1 for a drop and -1 for smoke, a number of its own, distance
};

#ifdef VERTEX
/// Every fall has 40 of these: puffs that rise and spread, and drops that jump up and fall back. Each lives shortly
/// and then starts again somewhere else.
MistVaryings MistVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    static const float2 Corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };
    float4 foot = Feet[instance / 40];
    bool smoke = Ways[instance / 40].z > 0.5;
    float2 way = Ways[instance / 40].xy, side = float2(-way.y, way.x);
    uint state = Scramble(instance * 7919u + 13u);
    bool drop = instance % 40 >= 14 && !smoke;
    float high = min(foot.w, 14), life = drop ? 0.55 + 0.06 * high : 2.4 + 1.6 * Roll(state);
    if (smoke) life = 11;
    float turn = Eye.w / life + (smoke ? (instance % 40) / 40.0 : Roll(state)), age = frac(turn);
    state = Scramble(state + (uint)floor(turn) * 31u);

    float a = Roll(state) - 0.5, b = Roll(state), c = Roll(state), own = Roll(state);
    float3 p = foot.xyz + float3(side.x, 0, side.y) * a * 1.3 + float3(way.x, 0, way.y) * (0.6 * sqrt(foot.w) - 0.4 + 0.7 * c); // where the curtain lands
    float size, strength;
    if (smoke)
    {
        // One after another out of the chimney: thin at first, then slower, wider and carried off by the wind.
        float rise = 1 - exp(-age * 1.9), wave = Eye.w * 0.35 - age * 5;
        p = foot.xyz + float3(a * 0.10, rise * 5.2 / (1 + Wind.z * 0.7), (b - 0.5) * 0.10);
        p.xz += Wind.xy * (0.35 + Wind.z * 1.6) * age * (1 + age) * 2.2 + float2(sin(wave), cos(wave * 0.8)) * age * 0.55 + (float2(a, b - 0.5)) * age * 0.9;
        size = 0.13 + 1.15 * age;
        strength = 0.34 * saturate(age * 14) * pow(1 - age, 1.5);
    }
    else if (drop)
    {
        float t = age * life;
        float3 speed = float3(way.x, 0, way.y) * (0.2 + 1.3 * b) + float3(side.x, 0, side.y) * a * 2.2;
        speed.y = (1.1 + 0.32 * high) * (0.35 + 0.65 * c);
        p += speed * t;
        p.y -= 4.9 * t * t;
        size = 0.008 + 0.014 * own * own;
        strength = 0.6 * step(foot.y - 0.05, p.y) * saturate((1 - age) * 5);
    }
    else
    {
        p += float3(way.x, 0, way.y) * age * (0.3 + 0.35 * high) * b;
        p.y += 0.1 + age * (0.25 + 0.30 * high) * (0.4 + 0.6 * c);
        p.xz += Wind.xy * Wind.z * age * age * 2.5;
        size = lerp(0.25, 0.7 + 0.20 * high, sqrt(age));
        strength = 0.62 * saturate(high / 3) * saturate(age * 6) * (1 - age) * (1 - age * 0.4);
    }

    float distance = length(p - Eye.xyz);
    if (drop) size = max(size, distance * 0.0009);
    float2 corner = Corners[id];
    p += (normalize(RayRight.xyz) * corner.x + normalize(RayUp.xyz) * corner.y) * size;
    MistVaryings o;
    o.uv = corner;
    o.look = float4(strength * saturate(distance - 0.5) * (smoke ? 1 : 1 - smoothstep(drop ? 25 : 90, drop ? 35 : 120, distance)), smoke ? -1 : drop, own, distance);
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}
#else

Texture2D Nearness : register(t3, space2); // 1 / distance from the camera
SamplerState NearnessSampler : register(s3, space2);

float4 MistFragment(MistVaryings input) : SV_Target0
{
    float r = length(input.uv), soft = saturate(1 - r);
    [branch] if (input.look.y < 0.5)
    {
        // Ragged, and fading where it touches something, so no edges show.
        soft *= soft * (3 - 2 * soft) * smoothstep(0.15, 0.75, Fbm2(input.uv * 1.3 + input.look.z * 90));
        uint2 size;
        Nearness.GetDimensions(size.x, size.y);
        float behind = 1 / max(Nearness.SampleLevel(NearnessSampler, input.clip.xy / size, 0).r, 1e-5);
        soft *= saturate((behind - input.look.w) / 0.6);
    }
    float3 light = Ambient(float3(0, 1, 0)) * 0.95 + LightColor.rgb * (0.05 + 0.12 * saturate(LightDirection.y));
    if (input.look.y < -0.5) light *= float3(0.86, 0.87, 0.90);
    return float4(Finish(light).rgb, saturate(soft * input.look.x * 1.6));
}
#endif
