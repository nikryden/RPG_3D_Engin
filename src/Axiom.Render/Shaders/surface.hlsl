// Materials made from math, lit by the sky, one sun or moon, and one lamp.
cbuffer Surface : register(b1, space3)
{
    float4 BaseColor;
    float4 Look; // kind, roughness, pattern scale, glow
};

Texture2DArray SunShadows : register(t0, space2);
Texture2DArray LampShadows : register(t1, space2);
SamplerComparisonState SunCompare : register(s0, space2);
SamplerComparisonState LampCompare : register(s1, space2);

struct Varyings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2;
    float4 paint : TEXCOORD3;
};

struct Material { float3 color; float roughness; float metal; float3 glow; float soft; float3 normal; };

/// Tilts a normal along a bumpy noise field.
float3 Bump(float3 n, float3 p, float strength)
{
    const float e = 0.08;
    float h = ValueNoise(p);
    float3 slope = float3(ValueNoise(p + float3(e, 0, 0)), ValueNoise(p + float3(0, e, 0)), ValueNoise(p + float3(0, 0, e))) - h;
    slope -= n * dot(slope, n);
    return normalize(n - slope / e * strength);
}

Material Evaluate(float3 p, float3 local, float3 n, float3 v, float distance, float4 paint)
{
    Material m;
    m.color = BaseColor.rgb;
    m.roughness = Look.y;
    m.metal = 0;
    m.glow = 0;
    m.soft = 0;
    m.normal = n;
    float3 q = local * Look.z;
    int kind = (int)Look.x;
    if (kind == 1) // metal: uneven polish with darker patches
    {
        float worn = Fbm(q);
        m.metal = 1;
        m.color *= lerp(0.65, 1.15, worn);
        m.roughness = saturate(m.roughness + (worn - 0.5) * 0.35);
    }
    else if (kind == 2) // wood: wobbly growth rings, stretched along X
    {
        float3 w = q * float3(0.12, 1, 1);
        float rings = frac(length(w.yz) * 3 + Fbm(w * 2) * 2.5);
        m.color *= lerp(0.55, 1.1, smoothstep(0, 0.7, rings) * (1 - smoothstep(0.85, 1, rings)));
        m.color *= lerp(0.85, 1.1, ValueNoise(q * float3(1, 14, 14)));
    }
    else if (kind == 3) // stone: large blotches and fine grain
    {
        m.color *= lerp(0.6, 1.2, Fbm(q)) * lerp(0.85, 1.1, ValueNoise(q * 24));
        m.roughness = saturate(m.roughness + (ValueNoise(q * 11) - 0.5) * 0.2);
    }
    else if (kind == 4) // lit glass: brightest where we look past it at the lamp
    {
        float3 toLamp = LampPosition.xyz - p;
        float3 past = toLamp - dot(toLamp, v) * v;
        float core = exp(-dot(past, past) * 900);
        float streaks = lerp(0.75, 1.1, Fbm(q * float3(2, 0.4, 2)));
        m.glow = lerp(m.color, float3(1, 0.86, 0.6), core * 0.7) * Look.w * streaks * (0.35 + 1.6 * core);
        m.color *= 0.25;
    }
    else if (kind == 5) // ground: grass, dry patches, earth on slopes and bare rock where it is steep
    {
        float large = Fbm(float3(p.x, 0, p.z) * 0.045), small = Fbm(float3(p.x, 0, p.z) * 0.9);
        float near = exp(-distance / 28);
        float blades = lerp(0.5, ValueNoise(p * float3(26, 4, 26)), near);
        float3 grass = lerp(float3(0.075, 0.125, 0.030), float3(0.190, 0.185, 0.050), smoothstep(0.38, 0.68, large + (small - 0.5) * 0.3));
        grass *= 0.62 + 0.45 * small + 0.5 * (blades - 0.5);
        float3 earth = float3(0.17, 0.115, 0.07) * (0.7 + 0.6 * small);
        float3 rock = float3(0.24, 0.23, 0.215) * (0.55 + 0.8 * Fbm(p * 0.55));
        float steep = 1 - n.y + (small - 0.5) * 0.10;
        m.color = lerp(grass, earth, smoothstep(0.12, 0.19, steep));
        m.color = lerp(m.color, rock, smoothstep(0.20, 0.29, steep));
        // Paint made by hand goes on top. The noise gives it ragged edges instead of soft ones.
        float total = dot(paint, 1);
        if (total > 0)
        {
            float3 sand = float3(0.42, 0.33, 0.19) * (0.78 + 0.35 * small + 0.12 * (blades - 0.5));
            float flower = step(0.80, ValueNoise(p * float3(9, 0, 9))) * near;
            float3 petals = lerp(float3(0.75, 0.62, 0.12), float3(0.55, 0.30, 0.62), step(0.5, ValueNoise(p * float3(1.3, 0, 1.3))));
            float3 meadow = lerp(float3(0.085, 0.175, 0.035) * (0.62 + 0.45 * small + 0.5 * (blades - 0.5)), petals, flower * 0.8);
            float3 path = earth * (0.85 + 0.3 * blades);
            float3 painted = (paint.x * path + paint.y * rock + paint.z * sand + paint.w * meadow) / total;
            m.color = lerp(m.color, painted, smoothstep(0.25, 0.60, total + (small - 0.5) * 0.45));
        }
        m.roughness = 0.95;
        m.normal = Bump(n, p * 7, 0.10 * near);
    }
    else if (kind == 6) // leaves: clumps of lighter and darker green that let light through
    {
        float clump = Fbm(q * 2.2);
        m.color *= lerp(0.40, 1.5, clump) * lerp(0.7, 1.3, ValueNoise(q * 11));
        m.soft = 0.55;
        m.normal = Bump(n, q * 4, 0.28 * exp(-distance / 60));
    }
    else if (kind == 7) // cloth: a fine weave with soft folds
    {
        float weave = lerp(0.5, ValueNoise(q * float3(9, 2, 9)), exp(-distance / 5));
        m.color *= lerp(0.75, 1.15, Fbm(q * 0.25)) * (0.8 + 0.4 * weave);
        m.soft = 0.2;
    }
    return m;
}

// Standard GGX reflection plus diffuse, for one light.
float3 Shade(Material m, float3 v, float3 l, float3 light)
{
    float raw = dot(m.normal, l);
    float3 wrapped = m.soft * m.color / PI * light * saturate(raw * 0.5 + 0.5) * 0.6;
    float nl = saturate(raw);
    if (nl <= 0) return wrapped;
    float3 h = normalize(v + l);
    float nv = saturate(dot(m.normal, v)) + 1e-4, nh = saturate(dot(m.normal, h)), vh = saturate(dot(v, h));
    float a = max(m.roughness * m.roughness, 0.004), a2 = a * a;
    float base = nh * nh * (a2 - 1) + 1;
    float d = a2 / (PI * base * base);
    float g = 0.5 / (nl * sqrt(nv * nv * (1 - a2) + a2) + nv * sqrt(nl * nl * (1 - a2) + a2));
    float3 f0 = lerp(0.04, m.color, m.metal);
    float3 f = f0 + (1 - f0) * pow(1 - vh, 5);
    float3 diffuse = (1 - f) * (1 - m.metal) * (1 - m.soft) * m.color / PI;
    return (diffuse + d * g * f) * light * nl + wrapped;
}

float3 ToMap(float4 clip) { return float3(clip.xy / clip.w * float2(0.5, -0.5) + 0.5, clip.z / clip.w); }

/// How much of the sun or moon reaches a point: 0 in shadow, 1 in the open.
float SunLight(float3 p, float3 n)
{
    for (int i = 0; i < 3; i++)
    {
        float texel = ShadowTexel[i];
        float3 at = ToMap(mul(float4(p + n * texel * 1.6, 1), SunMaps[i]));
        float edge = max(abs(at.x - 0.5), abs(at.y - 0.5));
        if (edge > 0.49) continue;
        float sum = 0;
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
                sum += SunShadows.SampleCmpLevelZero(SunCompare, float3(at.xy + float2(x, y) / 2048, i), at.z);
        sum /= 9;
        return i == 2 ? lerp(sum, 1, smoothstep(0.42, 0.49, edge)) : sum;
    }
    return 1;
}

float LampLight(float3 p, float3 n)
{
    float3 d = p - LampPosition.xyz, a = abs(d);
    // The side of a cube around the lamp that this point is seen through.
    int face = a.x > a.y && a.x > a.z ? (d.x > 0 ? 0 : 1) : a.y > a.z ? (d.y > 0 ? 2 : 3) : (d.z > 0 ? 4 : 5);
    float range = max(a.x, max(a.y, a.z));
    float3 at = ToMap(mul(float4(p + n * (0.002 + range * 0.008), 1), LampMaps[face]));
    float sum = 0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
            sum += LampShadows.SampleCmpLevelZero(LampCompare, float3(at.xy + float2(x, y) * 1.3 / 1024, face), at.z);
    return sum / 9;
}

float4 SurfaceFragment(Varyings input) : SV_Target0
{
    float3 p = input.position, n = normalize(input.normal);
    float3 toCamera = CameraPosition.xyz - p;
    float distance = length(toCamera);
    float3 v = toCamera / distance;
    Material m = Evaluate(p, input.local, n, v, distance, input.paint);

    float3 color = m.glow;
    color += Shade(m, v, LightDirection.xyz, LightColor.rgb * SunLight(p, n));

    float3 toLamp = LampPosition.xyz - p;
    float lamp2 = dot(toLamp, toLamp);
    if (LampPosition.w > 0 && lamp2 < 144)
    {
        float fade = saturate(1 - lamp2 / 144);
        color += Shade(m, v, toLamp * rsqrt(lamp2), LampColor.rgb * LampLight(p, n) * fade * fade / (lamp2 + 0.12));
    }

    float3 f0 = lerp(0.04, m.color, m.metal);
    float rim = pow(1 - saturate(dot(m.normal, v)), 5) * (1 - m.roughness);
    color += Ambient(m.normal) * m.color * (1 - m.metal);
    color += Ambient(lerp(reflect(-v, m.normal), m.normal, m.roughness * m.roughness)) * (f0 + (1 - f0) * rim) * (1 - m.soft);

    if (Air.x > 0)
    {
        float fog = 1 - exp(-pow(distance / Air.x, 1.6));
        color = lerp(color, SkyColor(float3(-v.x, max(-v.y, 0), -v.z)), fog);
    }
    return Finish(color);
}
