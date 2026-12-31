// Falling rain and snow, and what drops do where they land. The picture from above tells how high that is.
Texture2DArray FromAbove : register(t0, space0);
SamplerState Exact : register(s0, space0);

struct DropVaryings { float4 clip : SV_Position; float2 uv : TEXCOORD0; float2 look : TEXCOORD1; float3 place : TEXCOORD2; };

/// Rain and snow fall through a box around the camera. What leaves it on one side comes back on the other.
DropVaryings DropVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    static const float2 Corners[6] = { float2(-1, 0), float2(1, 0), float2(1, 1), float2(-1, 0), float2(1, 1), float2(-1, 1) };
    uint state = Scramble(instance);
    float3 seed = float3(Roll(state), Roll(state), Roll(state)), box = float3(26, 15, 26);
    float own = Roll(state), time = Eye.w;
    bool snow = Roll(state) * (Falling.x + Falling.y) < Falling.y; // both at once is sleet
    float3 speed = snow ? float3(Wind.x * Wind.z * 2.5, -1.1 - own * 0.6, Wind.y * Wind.z * 2.5)
        : float3(Wind.x * Wind.z * 5, -9.5 - own * 2, Wind.y * Wind.z * 5);
    float3 p = seed * box + speed * time;
    if (snow) p += float3(sin(time * 1.3 + own * 40), 0, cos(time * 1.1 + own * 60)) * 0.35;
    p = Eye.xyz + (frac((p - Eye.xyz) / box) - 0.5) * box;

    float2 corner = Corners[id];
    float3 view = p - Eye.xyz;
    float distance = length(view);
    float3 along = snow ? RayUp.xyz / length(RayUp.xyz) : normalize(speed);
    float3 side = normalize(cross(along, view));
    float width = snow ? 0.012 + 0.008 * own : 0.0022 + 0.0007 * distance;
    p += side * corner.x * width + along * (corner.y - 0.5) * (snow ? width * 2 : 0.42 + 0.25 * own);

    DropVaryings o;
    o.uv = corner;
    o.look = float2(snow ? 1 : 0, saturate(distance - 0.6) * (1 - smoothstep(9, 13, distance)));
    o.place = p;
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}

struct SplashVaryings { float4 clip : SV_Position; float2 uv : TEXCOORD0; float3 look : TEXCOORD1; };

/// Where a drop lands, water jumps up. Each of these lives for a moment, then lands somewhere else.
SplashVaryings SplashVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    static const float2 Corners[6] = { float2(-1, 0), float2(1, 0), float2(1, 1), float2(-1, 0), float2(1, 1), float2(-1, 1) };
    uint state = Scramble(instance);
    float own = Roll(state), age = Eye.w / (0.26 + 0.12 * own) + own * 17, t = frac(age);
    state = Scramble(instance * 7919 + (uint)floor(age) * 104729);
    // Many close by, and some further away, all where the camera looks.
    float box = instance % 3 == 0 ? 22 : 9;
    float2 middle = Eye.xz + normalize(RayForward.xz + 1e-5) * box * 0.42;
    float2 xz = float2(Roll(state), Roll(state)) * box;
    xz = middle + (frac((xz - middle) / box) - 0.5) * box;
    float seed = Roll(state), size = 0.6 + 0.7 * Roll(state);

    float2 at = (xz - Above.xy) / (2 * Above.z) + 0.5;
    float depth = FromAbove.SampleLevel(Exact, float3(at, 3), 0).r;
    float3 foot = float3(xz.x, Above.w - depth * AboveRange + 0.004, xz.y), view = foot - Eye.xyz;
    float distance = length(view);
    SplashVaryings o;
    float2 corner = Corners[id];
    o.uv = corner;
    o.look = float3(t, seed, smoothstep(0.7, 1.4, distance) * (1 - smoothstep(9, 13, distance)));
    bool none = depth >= 1 || any(abs(at - 0.5) > 0.49) || Falling.x < 0.02 || o.look.z <= 0;
    float3 side = normalize(cross(float3(0, 1, 0), view));
    // Leaning towards the eye, so that it does not vanish when seen from above.
    float3 up = normalize(float3(0, 1, 0) - view / distance * 0.5 * saturate(-view.y / distance));
    float3 p = foot + side * corner.x * 0.060 * size + up * (corner.y * 0.105 - 0.012) * size - view / distance * 0.02;
    o.clip = none ? float4(0, 0, -1, 1) : mul(float4(p, 1), ViewProjection);
    return o;
}
