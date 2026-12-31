struct DropVaryings { float4 clip : SV_Position; float2 uv : TEXCOORD0; float2 look : TEXCOORD1; float3 place : TEXCOORD2; };

float3 DropLight(float much) { return Ambient(float3(0, 1, 0)) * much + LightColor.rgb * 0.06; }

float4 DropFragment(DropVaryings input) : SV_Target0
{
    // It ends where it hits a roof, and there is none in a house.
    if (Open(input.place, 0, 0) < 0.5 || RoomAt(input.place) > 0) discard;
    bool snow = input.look.x > 0.5;
    float2 d = float2(input.uv.x, input.uv.y * 2 - 1);
    float soft = snow ? smoothstep(1, 0.3, length(d)) * 0.9 : (1 - abs(d.x)) * (1 - d.y * d.y) * 0.34;
    return float4(Finish(DropLight(snow ? 1.3 : 1.15)).rgb, soft * input.look.y);
}

struct SplashVaryings { float4 clip : SV_Position; float2 uv : TEXCOORD0; float3 look : TEXCOORD1; };

/// A small crown that opens, and droplets that fly out of it and fall back.
float4 SplashFragment(SplashVaryings input) : SV_Target0
{
    float t = input.look.x, seed = input.look.y;
    float2 at = float2(input.uv.x, input.uv.y * 1.75);
    float crown = abs(length(float2(at.x, (at.y - 0.20) * 3)) - 0.10 - 0.75 * sqrt(t));
    float cover = smoothstep(0.16, 0, crown) * (1 - t) * (1 - t) * 0.75;
    for (int i = 0; i < 7; i++)
    {
        float a = frac(seed * 13.7 + i * 0.381966), b = frac(seed * 7.3 + i * 0.7549), high = 1.2 + 4.4 * b * b;
        float2 drop = float2((a * 2 - 1) * (0.15 + 0.75 * t), 0.20 + high * t * (1 - t));
        // Fast ones are drawn out along their way.
        float2 way = float2((a * 2 - 1) * 0.75, high * (1 - 2 * t)), off = at - drop;
        off -= way * clamp(dot(off, way) / max(dot(way, way), 0.01), -0.045, 0.045);
        cover = max(cover, smoothstep(0.05 + 0.08 * frac(b * 7.1), 0.01, length(off)) * smoothstep(1, 0.7, t) * (0.5 + 0.5 * a));
    }
    return float4(Finish(DropLight(1.2)).rgb, cover * 0.62 * input.look.z);
}
