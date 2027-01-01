// How light falls on a material: sun or moon with soft shadows, one lamp, and the sky.
Texture2DArray SunShadows : register(t0, space2);
Texture2DArray LampShadows : register(t1, space2);
SamplerComparisonState SunCompare : register(s0, space2);
SamplerComparisonState LampCompare : register(s1, space2);

struct Material
{
    float3 color; float roughness; float metal; float3 glow; float soft; float3 normal;
    float3 through; // light that shines through from behind
    float open;     // how much of the sky reaches this point, 0 to 1
};

/// The way strands of hair run at this point, or 0 for everything that is not hair.
static float3 Strand = 0;
static float2 StrandShift = 0; // every lock is turned a little: where its glints are, and how clear they are

/// Hair after Kajiya and Kay, with the two glints of Marschner: a white one that is mirrored by the surface of each hair
/// and lies nearer to the root, and one with the color of the hair that went through it and lies nearer to the tip.
float3 ShadeHair(Material m, float3 v, float3 l, float3 light)
{
    float raw = dot(m.normal, l), around = saturate(raw * 0.55 + 0.45);
    float3 h = normalize(v + l);
    float3 first = normalize(Strand + m.normal * (StrandShift.x - 0.10)), second = normalize(Strand + m.normal * (StrandShift.x + 0.16));
    float a = dot(first, h), b = dot(second, h), along = dot(Strand, l);
    float white = smoothstep(-1, 0, a) * pow(saturate(1 - a * a), 55), own = smoothstep(-1, 0, b) * pow(saturate(1 - b * b), 11);
    float3 diffuse = m.color / PI * lerp(0.35, 1, sqrt(saturate(1 - along * along))) * around;
    float3 glints = (0.020 * white * StrandShift.y * StrandShift.y + lerp(m.color, dot(m.color, 0.333), 0.25) * 0.26 * own * StrandShift.y) * saturate(raw * 1.6 + 0.35);
    float3 behind = m.through * (0.10 + 0.5 * pow(saturate(dot(-v, l)), 4)) / PI;
    return (diffuse + glints + behind) * light;
}

// Standard GGX reflection plus diffuse, for one light.
float3 Shade(Material m, float3 v, float3 l, float3 light)
{
    [branch] if (StrandShift.y > 0) return ShadeHair(m, v, l, light);
    float raw = dot(m.normal, l);
    float3 wrapped = m.soft * m.color / PI * light * saturate(raw * 0.5 + 0.5) * 0.6;
    // Thin leaves glow when the light is behind them.
    wrapped += m.through * light * (0.10 + 0.5 * pow(saturate(dot(-v, l)), 4)) / PI;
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

/// How much of the sky above a point is free: 0 below a roof, where no rain and no snow falls. Only what is more than
/// a bit higher counts. Soft is how wide the edge is, in meters.
float Open(float3 p, float bit, float soft)
{
    float2 at = (p.xz - Above.xy) / (2 * max(Above.z, 0.01)) + 0.5;
    if (Above.z <= 0 || max(abs(at.x - 0.5), abs(at.y - 0.5)) > 0.49) return 1;
    float depth = (Above.w - p.y - bit) / AboveRange;
    float sum = SunShadows.SampleCmpLevelZero(SunCompare, float3(at, 3), depth);
    if (soft <= 0) return sum;
    for (int i = 0; i < 8; i++)
    {
        float2 way; // around in a circle, near and far in turn
        sincos(i * 2.3999632, way.x, way.y);
        sum += SunShadows.SampleCmpLevelZero(SunCompare, float3(at + way * soft * sqrt((i + 1) / 8.0) / (2 * Above.z), 3), depth);
    }
    return sum / 9;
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
