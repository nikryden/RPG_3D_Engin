#ifdef VERTEX
cbuffer Screen : register(b0, space1) { float4 ScreenSize; };
#else
Texture2D Letters : register(t0, space2);
SamplerState Linear : register(s0, space2);
#endif

struct Varyings { float4 clip : SV_Position; float2 uv : TEXCOORD0; float4 color : TEXCOORD1; };

#ifdef VERTEX
Varyings GuiVertex(float2 position : TEXCOORD0, float2 uv : TEXCOORD1, float4 color : TEXCOORD2)
{
    Varyings o;
    o.clip = float4(position / ScreenSize.xy * float2(2, -2) + float2(-1, 1), 0, 1);
    o.uv = uv;
    o.color = color;
    return o;
}
#else
float4 GuiFragment(Varyings input) : SV_Target0 { return input.color * Letters.Sample(Linear, input.uv); }
#endif
