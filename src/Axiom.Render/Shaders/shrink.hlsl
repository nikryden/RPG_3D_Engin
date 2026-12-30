// Makes smaller and smaller pictures of the light, for the glow around bright things.
Texture2D Source : register(t0, space2);
SamplerState SourceSampler : register(s0, space2);

cbuffer Lens : register(b1, space3)
{
    float4 Right, Up, Forward; // of the camera, as long as the picture is wide and high at 1 m
    float4 Texel;              // size of a texel of the target, then of its source
};

struct SkyVaryings { float4 clip : SV_Position; float3 ray : TEXCOORD0; };

/// Makes a picture of half the size, softly. Lights stay finished, so one bright dot cannot flicker.
float4 ShrinkFragment(SkyVaryings input) : SV_Target0
{
    float2 uv = input.clip.xy * Texel.xy, s = Texel.zw;
    float3 sum = Source.SampleLevel(SourceSampler, uv, 0).rgb * 0.25;
    sum += (Source.SampleLevel(SourceSampler, uv + float2(s.x, s.y), 0).rgb + Source.SampleLevel(SourceSampler, uv + float2(-s.x, s.y), 0).rgb
          + Source.SampleLevel(SourceSampler, uv + float2(s.x, -s.y), 0).rgb + Source.SampleLevel(SourceSampler, uv - s, 0).rgb) * 0.1875;
    return float4(sum, 1);
}
