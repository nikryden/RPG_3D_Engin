struct SkyVaryings { float4 clip : SV_Position; float3 ray : TEXCOORD0; };

float4 SkyFragment(SkyVaryings input) : SV_Target0
{
    float3 dir = normalize(input.ray);
    float3 color = SkyColor(dir);
    float sun = dot(dir, SunDirection.xyz);
    float3 sunColor = LightColor.rgb * step(0.999, dot(SunDirection.xyz, LightDirection.xyz) + 0.01);

    // Stars sit in the cells of a grid on a big sphere. Some twinkle.
    if (Air.z > 0 && dir.y > 0)
    {
        float3 cell = floor(dir * 170);
        float pick = Hash(cell);
        float3 offset = frac(dir * 170) - 0.5;
        float star = (1 - Weather.z) * smoothstep(0.30, 0.05, length(offset)) * step(0.972, pick);
        star *= 0.65 + 0.35 * sin(Air.y * (2 + pick * 5) + pick * 900);
        color += star * Air.z * saturate(dir.y * 6) * float3(0.8, 0.88, 1);
        float moon = smoothstep(0.99955, 0.99975, dot(dir, LightDirection.xyz));
        color += moon * Air.z * float3(0.9, 0.92, 0.85) * lerp(0.6, 1, Fbm(dir * 60));
    }

    color = Clouds(color, dir);
    color += sunColor * (1 - smoothstep(0.35, 0.8, Weather.z)) * (smoothstep(0.99992, 0.99996, sun) * 12 + pow(saturate(sun), 350) * 0.5) * step(-0.01, dir.y);
    return Finish(color);
}
