// Runs at half size over the finished world: dark corners where things meet, and sunbeams in the air.
Texture2D Nearness : register(t2, space2); // 1 / distance from the camera
SamplerState NearnessSampler : register(s2, space2);

cbuffer Lens : register(b1, space3)
{
    float4 Right, Up, Forward; // of the camera, as long as the picture is wide and high at 1 m
    float4 Texel;              // size of a texel of the target, then of its source
};

struct SkyVaryings { float4 clip : SV_Position; float3 ray : TEXCOORD0; };

float NearAt(float2 uv) { return Nearness.SampleLevel(NearnessSampler, uv, 0).r; }
/// A point of the picture in meters, seen from the camera.
float3 PlaceAt(float2 uv) { return normalize(Forward.xyz + (uv.x * 2 - 1) * Right.xyz + (1 - uv.y * 2) * Up.xyz) / max(NearAt(uv), 0.0005); }

/// One quick look at the shadow map: does the sun shine at this place in the air?
float Sunny(float3 p)
{
    for (int i = 0; i < 3; i++)
    {
        float3 at = ToMap(mul(float4(p, 1), SunMaps[i]));
        if (max(abs(at.x - 0.5), abs(at.y - 0.5)) < 0.49) return SunShadows.SampleCmpLevelZero(SunCompare, float3(at.xy, i), at.z);
    }
    return 1;
}

float4 HazeFragment(SkyVaryings input) : SV_Target0
{
    // The middle of a texel here is a corner of four in the big picture. This takes the same one of them every time.
    float2 uv = input.clip.xy * Texel.xy - Texel.zw * 0.5;
    float near = NearAt(uv), distance = 1 / max(near, 0.0005);
    float3 ray = normalize(Forward.xyz + (uv.x * 2 - 1) * Right.xyz + (1 - uv.y * 2) * Up.xyz), p = ray * distance;
    // Sixteen different values in every block of 4 x 4 texels, which the blur in lens.hlsl averages exactly.
    static const float Order[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    uint2 at = (uint2)input.clip.xy & 3;
    float grain = (Order[at.y * 4 + at.x] + 0.5) / 16;

    float open = 1;
    [branch] if (distance < 70)
    {
        // The slope from whichever neighbor is on the same surface.
        float3 l = PlaceAt(uv - float2(Texel.z, 0)) - p, r = PlaceAt(uv + float2(Texel.z, 0)) - p;
        float3 u = PlaceAt(uv - float2(0, Texel.w)) - p, d = PlaceAt(uv + float2(0, Texel.w)) - p;
        float3 across = dot(l, l) < dot(r, r) ? -l : r, down = dot(u, u) < dot(d, d) ? -u : d;
        float3 n = normalize(cross(down, across));
        float hidden = 0, turn = grain * 6.283;
        float2 scale = 0.5 / float2(length(Right.xyz), length(Up.xyz)) / distance;
        for (int i = 0; i < 14; i++)
        {
            float far = (i + 0.5 + grain * 0.8) / 14.8, reach = 0.03 + 1.25 * far * far;
            float2 way; sincos(turn + i * 2.39996, way.y, way.x);
            float3 to = PlaceAt(uv + way * min(reach * scale, 0.12)) - p;
            float gap = length(to) + 1e-4;
            hidden += max(dot(n, to) / gap - 0.10 - distance * 0.002, 0) * saturate(1.4 - gap / (reach + 0.15) * 0.7);
        }
        open = pow(saturate(1 - hidden / 14 * 2.1), 1.5);
        open = lerp(open, 1, smoothstep(45, 70, distance));
    }

    // Meters of sunlit air on the way.
    float lit = 0;
    [branch] if (dot(LightColor.rgb, 1) > 0.01)
    {
        const int steps = 22;
        float path = min(distance, 90);
        for (int i = 0; i < steps; i++)
        {
            float a = (i + grain) / steps;
            float3 q = CameraPosition.xyz + ray * path * a * a;
            lit += Sunny(q) * 2 * a * path / steps;
        }
    }
    return float4(open, lit, near, 1);
}
