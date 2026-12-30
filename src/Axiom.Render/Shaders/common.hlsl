// Shared by every fragment shader. SDL_GPU puts fragment textures in space2 and uniforms in space3.
// Must match FrameUniforms in Frame.cs.
cbuffer Frame : register(b0, space3)
{
    float4 CameraPosition;
    float4 SunDirection;     // where the sun is, also below the horizon
    float4 LightDirection;   // where the shadow-casting light is: sun or moon
    float4 LightColor;
    float4 Zenith;
    float4 Horizon;
    float4 Glow;
    float4 Ground;
    float4 LampPosition;     // w: 1 when there is a lamp
    float4 LampColor;        // color times power
    float4 Air;              // fog distance (0 is none), seconds, stars, unused
    float4 ShadowTexel;      // size of one shadow texel in meters, for the 3 sun maps
    row_major float4x4 SunMaps[3];
    row_major float4x4 LampMaps[6];
};

static const float PI = 3.14159265;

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

float3 SkyColor(float3 dir)
{
    float up = saturate(dir.y);
    float3 color = lerp(Horizon.rgb, Zenith.rgb, 1 - exp(-up * 3.5));
    // A low sun colors its side of the sky.
    float towards = dot(normalize(dir.xz + 1e-5), normalize(SunDirection.xz + 1e-5)) * 0.5 + 0.5;
    color += Glow.rgb * (0.12 + 0.88 * pow(towards, 5)) * exp(-up * 6) * 0.55;
    return color;
}

/// Light that reaches a surface from the whole sky and the ground around it.
float3 Ambient(float3 n)
{
    float3 above = lerp(Horizon.rgb, Zenith.rgb, 0.5) + Glow.rgb * 0.11;
    return lerp(Ground.rgb, above, n.y * 0.5 + 0.5);
}

float3 ToneMap(float3 x) { return saturate(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14)); }
float4 Finish(float3 color) { return float4(pow(ToneMap(color), 1 / 2.2), 1); }
