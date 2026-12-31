// What is behind and above the water: the finished picture without it, mirrors, and things that stand in a current.
#ifndef VERTEX
Texture2D Behind : register(t2, space2);  // the finished picture without water
Texture2D Nearness : register(t3, space2); // 1 / distance from the camera
SamplerState BehindSampler : register(s2, space2);
SamplerState NearnessSampler : register(s3, space2);

float DistanceAt(float2 uv) { return min(1 / max(Nearness.SampleLevel(NearnessSampler, uv, 0).r, 1e-5), 5000); }

/// Light at a point of the picture: Finish in common.hlsl backwards.
float3 LightAt(float2 uv)
{
    return min(Unfinish(Behind.SampleLevel(BehindSampler, uv, 0).rgb), 12);
}

/// The sky or the world in the mirror. Follows the ray through the picture until it goes behind something.
float3 Mirror(float3 p, float3 way)
{
    float3 sky = CloudySky(way);
    if (Air.x > 0) sky = lerp(sky, SkyColor(way), 0.25);
    float stride = 0.22, t = stride, before = 0;
    for (int i = 0; i < 40; i++)
    {
        float3 q = p + way * t;
        float4 clip = mul(float4(q, 1), View);
        float2 uv = clip.xy / clip.w * float2(0.5, -0.5) + 0.5;
        if (clip.w < 0.05 || any(abs(uv - 0.5) > 0.5)) break;
        float gap = length(q - CameraPosition.xyz) - DistanceAt(uv);
        if (gap > 0 && gap < stride * 1.6 + 0.4)
        {
            float low = before, high = t;
            for (int k = 0; k < 5; k++)
            {
                float middle = (low + high) / 2;
                float3 m = p + way * middle;
                clip = mul(float4(m, 1), View);
                uv = clip.xy / clip.w * float2(0.5, -0.5) + 0.5;
                if (length(m - CameraPosition.xyz) > DistanceAt(uv)) high = middle; else low = middle;
            }
            float2 edge = abs(uv - 0.5) * 2;
            return lerp(LightAt(uv), sky, smoothstep(0.82, 1, max(edge.x, edge.y)));
        }
        before = t;
        stride *= 1.12;
        t += stride;
    }
    return sky;
}

/// How deep a point behind the surface lies. Measured from the slope of the surface: seen from below, the bed further
/// up a stream is higher than the water in front of it. The depth of the bed right here helps where the slope bends.
float DepthBehind(float3 surface, float3 normal, float3 behind, float here)
{
    float3 away = surface - behind;
    return clamp(max(dot(away, normal) / normal.y, min(length(away), here)), 0, 30);
}

/// The average of a block of 2 x 2 pixels, which are always drawn together.
float3 Share(float3 color, float2 pixel)
{
    float2 side = (floor(pixel) % 2) * 2 - 1;
    color -= ddx_fine(color) * side.x * 0.5;
    return color - ddy_fine(color) * side.y * 0.5;
}

/// White water behind what stands in a current: looks up the stream for something that sticks out of the water there.
float Trail(float3 p, float2 flow, float speed)
{
    float2 way = flow / speed, side = float2(-way.y, way.x);
    float found = 0, aside = (Noise2(p.xz * 2.3 - flow * Breeze.w * 0.35) - 0.5) * 0.30;
    for (int i = 1; i <= 6; i++)
    {
        float back = (i - 0.4) * 0.17 * min(0.5 + speed, 2);
        float3 q = p - float3(way.x, 0, way.y) * back + float3(side.x, 0, side.y) * aside * i / 6;
        q.y += 0.05;
        float4 clip = mul(float4(q, 1), View);
        float2 uv = clip.xy / clip.w * float2(0.5, -0.5) + 0.5;
        if (any(abs(uv - 0.5) > 0.5)) continue;
        float3 to = q - CameraPosition.xyz;
        float far = length(to), there = 1 / max(Nearness.Load(int3(uv / Screen.xy, 0)).r, 1e-5); // exactly this pixel, no mix of near and far
        // Close to the ray and to the water: a stone or a leg, not a leaf in front of it all.
        if (there < far && there > far - 0.55) found = max(found, 1 - (i - 1) / 6.0);
    }
    return found;
}
#endif
