// Forward shading with materials made from math. SDL_GPU binds vertex uniforms
// in space1 and fragment uniforms in space3.

#ifdef VERTEX
cbuffer Camera : register(b0, space1)
{
    row_major float4x4 ViewProjection;
};
#else
cbuffer Surface : register(b0, space3)
{
    float4 CameraPosition;
    float4 SunDirection;   // xyz points towards the sun
    float4 SunColor;
    float4 SkyColor;
    float4 GroundColor;
    float4 LampPosition;
    float4 LampColor;      // color times power
    float4 BaseColor;
    float4 Look;           // kind, roughness, pattern scale, glow
};
#endif

struct Input { float3 position : TEXCOORD0; float3 normal : TEXCOORD1; };
struct Varyings { float4 clip : SV_Position; float3 position : TEXCOORD0; float3 normal : TEXCOORD1; };

#ifdef VERTEX
Varyings VertexMain(Input input)
{
    Varyings o;
    o.position = input.position;
    o.normal = input.normal;
    o.clip = mul(float4(input.position, 1), ViewProjection);
    return o;
}
#else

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

struct Material { float3 color; float roughness; float metal; float3 glow; };

Material Evaluate(float3 p, float3 n, float3 v)
{
    Material m;
    m.color = BaseColor.rgb;
    m.roughness = Look.y;
    m.metal = 0;
    m.glow = 0;
    float3 q = p * Look.z;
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
        float3 past = toLamp - dot(toLamp, -v) * -v;
        float core = exp(-dot(past, past) * 900);
        float streaks = lerp(0.75, 1.1, Fbm(q * float3(2, 0.4, 2)));
        m.glow = lerp(m.color, float3(1, 0.86, 0.6), core * 0.7) * Look.w * streaks * (0.35 + 1.6 * core);
        m.color *= 0.25;
    }
    return m;
}

// Standard GGX reflection plus diffuse, for one light.
float3 Shade(Material m, float3 n, float3 v, float3 l, float3 light)
{
    float nl = saturate(dot(n, l));
    if (nl <= 0) return 0;
    float3 h = normalize(v + l);
    float nv = saturate(dot(n, v)) + 1e-4, nh = saturate(dot(n, h)), vh = saturate(dot(v, h));
    float a = max(m.roughness * m.roughness, 0.004), a2 = a * a;
    float base = nh * nh * (a2 - 1) + 1;
    float d = a2 / (PI * base * base);
    float g = 0.5 / (nl * sqrt(nv * nv * (1 - a2) + a2) + nv * sqrt(nl * nl * (1 - a2) + a2));
    float3 f0 = lerp(0.04, m.color, m.metal);
    float3 f = f0 + (1 - f0) * pow(1 - vh, 5);
    float3 diffuse = (1 - f) * (1 - m.metal) * m.color / PI;
    return (diffuse + d * g * f) * light * nl;
}

float3 Sky(float3 dir) { return lerp(GroundColor.rgb, SkyColor.rgb, smoothstep(-0.35, 0.5, dir.y)); }

float3 ToneMap(float3 x) { return saturate(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14)); }

float4 FragmentMain(Varyings input) : SV_Target0
{
    float3 p = input.position, n = normalize(input.normal);
    float3 v = normalize(CameraPosition.xyz - p);
    Material m = Evaluate(p, n, v);

    float3 color = m.glow;
    color += Shade(m, n, v, SunDirection.xyz, SunColor.rgb);
    float3 toLamp = LampPosition.xyz - p;
    float distance2 = dot(toLamp, toLamp);
    color += Shade(m, n, v, toLamp * rsqrt(distance2), LampColor.rgb / max(distance2, 1e-4));

    float3 f0 = lerp(0.04, m.color, m.metal);
    float rim = pow(1 - saturate(dot(n, v)), 5) * (1 - m.roughness);
    color += Sky(n) * m.color * (1 - m.metal);
    color += Sky(lerp(reflect(-v, n), n, m.roughness * m.roughness)) * (f0 + (1 - f0) * rim);

    return float4(pow(ToneMap(color), 1 / 2.2), 1);
}
#endif
