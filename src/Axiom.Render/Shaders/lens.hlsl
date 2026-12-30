// The last steps to a picture: glow around bright things, sunbeams, dark corners and colors.
Texture2D Source : register(t0, space2);
SamplerState SourceSampler : register(s0, space2);
Texture2D Haze : register(t1, space2);
SamplerState HazeSampler : register(s1, space2);
Texture2D Nearness : register(t2, space2);
SamplerState NearnessSampler : register(s2, space2);
Texture2D Glow0 : register(t3, space2);
SamplerState GlowSampler0 : register(s3, space2);
Texture2D Glow1 : register(t4, space2);
SamplerState GlowSampler1 : register(s4, space2);
Texture2D Glow2 : register(t5, space2);
SamplerState GlowSampler2 : register(s5, space2);
Texture2D Glow3 : register(t6, space2);
SamplerState GlowSampler3 : register(s6, space2);
Texture2D Glow4 : register(t7, space2);
SamplerState GlowSampler4 : register(s7, space2);

cbuffer Lens : register(b1, space3)
{
    float4 Right, Up, Forward; // of the camera, as long as the picture is wide and high at 1 m
    float4 Texel;              // size of a texel of the target, then of its source
};

struct SkyVaryings { float4 clip : SV_Position; float3 ray : TEXCOORD0; };


/// Reads a small picture smoothly, so its texels cannot be seen.
float3 Soft(Texture2D small, SamplerState sampling, float2 uv)
{
    uint2 size;
    small.GetDimensions(size.x, size.y);
    float2 s = 0.75 / size;
    float3 sum = 0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
            sum += small.SampleLevel(sampling, uv + float2(x, y) * s, 0).rgb * (2 - abs(x)) * (2 - abs(y));
    return Unfinish(sum / 16);
}

float4 LensFragment(SkyVaryings input) : SV_Target0
{
    float2 uv = input.clip.xy * Texel.xy;
    float4 stored = Source.SampleLevel(SourceSampler, uv, 0);
    float3 color = Unfinish(stored.rgb);

    // The half size picture is grainy. Neighbors at the same distance smooth it.
    float near = Nearness.SampleLevel(NearnessSampler, uv, 0).r, total = 1e-5;
    float2 haze = 0, corner = floor(uv / (Texel.xy * 2) - 1.5);
    for (int y = 0; y < 4; y++)
        for (int x = 0; x < 4; x++)
        {
            float3 h = Haze.SampleLevel(HazeSampler, (corner + float2(x, y) + 0.5) * Texel.xy * 2, 0).xyz;
            float w = 1 / (0.06 + abs(h.z - near) / max(near, 0.002));
            haze += h.xy * w;
            total += w;
        }
    haze /= total;
    float light = dot(color, float3(0.25, 0.6, 0.15));
    float open = lerp(haze.x, 1, saturate(light * 0.32)); // mostly where only the sky shines
    color *= lerp(1, lerp(open, 1, 0.12) , stored.a); // not on water, whose bed is measured instead

    float3 ray = normalize(input.ray);
    float sun = saturate(dot(ray, LightDirection.xyz)), low = 1 - smoothstep(0.1, 0.8, LightDirection.y);
    float beams = haze.y * lerp(0.00055, 0.0013, low) * (0.55 + 1.3 * pow(sun, 5) + 2.2 * pow(sun, 24)) * step(0.001, Air.x);
    color += LightColor.rgb * beams;

    float3 glow = Soft(Glow0, GlowSampler0, uv) * 0.30 + Soft(Glow1, GlowSampler1, uv) * 0.25 + Soft(Glow2, GlowSampler2, uv) * 0.20
        + Soft(Glow3, GlowSampler3, uv) * 0.15 + Soft(Glow4, GlowSampler4, uv) * 0.10;
    color = lerp(color, glow, 0.085) + max(glow - 1.1, 0) * 0.10;

    // Colors as in a warm painting: sunny parts golden, shadows a little blue, greens rich.
    light = dot(color, float3(0.25, 0.6, 0.15));
    color *= lerp(float3(0.965, 0.995, 1.05), float3(1.045, 1.005, 0.93), smoothstep(0.03, 0.8, light));
    color = max(lerp(light, color, 1.16), 0);
    float2 off = uv - 0.5;
    color *= 1 - 0.42 * smoothstep(0.16, 0.62, dot(off, off));
    float3 shown = pow(ToneMap(color * 1.06), 1 / 2.2);
    shown = lerp(shown, shown * shown * (3 - 2 * shown), 0.22);
    return float4(shown + (Hash2(input.clip.xy) - 0.5) / 255, 1);
}
