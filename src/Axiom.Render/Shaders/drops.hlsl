struct DropVaryings { float4 clip : SV_Position; float2 uv : TEXCOORD0; float2 look : TEXCOORD1; float3 place : TEXCOORD2; };

float4 DropFragment(DropVaryings input) : SV_Target0
{
    if (RoomAt(input.place) > 0) discard;
    bool snow = input.look.x > 0.5;
    float2 d = float2(input.uv.x, input.uv.y * 2 - 1);
    float soft = snow ? smoothstep(1, 0.3, length(d)) * 0.9 : (1 - abs(d.x)) * (1 - d.y * d.y) * 0.34;
    float3 light = Ambient(float3(0, 1, 0)) * (snow ? 1.3 : 1.15) + LightColor.rgb * 0.06;
    return float4(Finish(light).rgb, soft * input.look.y);
}
