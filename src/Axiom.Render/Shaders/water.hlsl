// Lakes and rivers. The surface bends the picture behind it, takes light away with depth, and mirrors the world.
#ifdef VERTEX
cbuffer Water : register(b1, space1)
#else
cbuffer Water : register(b1, space3)
#endif
{
    row_major float4x4 View; // the camera
    float4 Breeze;           // wind direction x and z, strength, seconds
    float4 Screen;           // size of a pixel, 0 to 1
    float4 Stirred[8];       // where something moves in the water: x, height, z, strength
};

struct WaterVaryings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float4 data : TEXCOORD2; // flow x and z, depth
};

/// Long waves: height, then slopes along x and z. Must match Swell in Water.cs.
float3 Swell(float2 xz, float depth)
{
    static const float3 Waves[4] = { float3(0, 13, 0.4), float3(0.55, 8.5, 0.3), float3(-0.75, 5.9, 0.2), float3(1.2, 4.1, 0.1) };
    float3 sum = 0;
    for (int i = 0; i < 4; i++)
    {
        float s, c;
        sincos(Waves[i].x, s, c);
        float2 way = float2(Breeze.x * c - Breeze.y * s, Breeze.x * s + Breeze.y * c);
        float k = 2 * PI / Waves[i].y, at = dot(xz, way) * k - Breeze.w * sqrt(9.8 * k);
        sum += Waves[i].z * float3(sin(at), way * k * cos(at));
    }
    return sum * (0.012 + 0.10 * Breeze.z * Breeze.z) * saturate(depth / 1.6);
}

#ifdef VERTEX
WaterVaryings WaterVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3)
{
    WaterVaryings o;
    o.position = position;
    o.position.y += Swell(position.xz, data.z * 5.1).x;
    o.normal = normal;
    o.data = data;
    o.clip = mul(float4(o.position, 1), ViewProjection);
    return o;
}
#else

Texture2D Behind : register(t2, space2);  // the finished picture without water
Texture2D Nearness : register(t3, space2); // 1 / distance from the camera
SamplerState BehindSampler : register(s2, space2);
SamplerState NearnessSampler : register(s3, space2);

float DistanceAt(float2 uv) { return min(1 / max(Nearness.SampleLevel(NearnessSampler, uv, 0).r, 1e-5), 5000); }

/// Light at a point of the picture: Finish in common.hlsl backwards.
float3 LightAt(float2 uv)
{
    float3 y = min(pow(Behind.SampleLevel(BehindSampler, uv, 0).rgb, 2.2), 0.985);
    float3 a = 2.51 - 2.43 * y, b = 0.03 - 0.59 * y;
    return (sqrt(b * b + 0.56 * a * y) - b) / (2 * a);
}

/// Smooth noise and its slopes.
float3 NoiseSlope(float2 x)
{
    float2 i = floor(x), f = x - i, u = f * f * f * (f * (f * 6 - 15) + 10), d = 30 * f * f * (f * (f - 2) + 1);
    float a = Hash2(i), b = Hash2(i + float2(1, 0)), c = Hash2(i + float2(0, 1)), e = Hash2(i + 1);
    float across = a - b - c + e;
    return float3(a + (b - a) * u.x + (c - a) * u.y + across * u.x * u.y, d * (float2(b - a, c - a) + across * u.yx));
}

/// Hides detail that is smaller than a pixel. What it hides makes the surface rougher instead.
float Visible(float2 at, float slope, inout float hidden)
{
    float show = 1 - smoothstep(0.25, 0.75, max(length(ddx(at)), length(ddy(at))));
    hidden += slope * slope * (1 - show * show);
    return show;
}

/// Small waves pushed by the wind, longer across it than along it.
float2 WindRipples(float2 xz, float strength, inout float hidden)
{
    static const float Turns[6] = { 0.35, -0.5, 0.8, -0.2, 0.55, -0.9 };
    float2 slope = 0;
    float size = 0.45; // waves per meter
    for (int i = 0; i < 6; i++)
    {
        float s, c;
        sincos(Turns[i], s, c);
        float2 way = float2(Breeze.x * c - Breeze.y * s, Breeze.x * s + Breeze.y * c), side = float2(-way.y, way.x);
        float2 at = float2(dot(xz, way) * size - Breeze.w * sqrt(1.56 * size), dot(xz, side) * size * 0.55) + i * 17.3;
        float steep = strength * (i < 2 ? 0.10 : 0.13);
        float2 n = NoiseSlope(at).yz * steep * Visible(at, steep, hidden);
        slope += way * n.x + side * n.y * 0.55;
        size *= 1.85;
    }
    return slope;
}

/// Waves carried along by a current. Two copies take turns, so the pattern can travel without being stretched.
float2 FlowRipples(float2 xz, float2 flow, float speed, inout float hidden, out float foam)
{
    float2 slope = 0, way = flow / max(speed, 0.01);
    foam = 0;
    float turn = Breeze.w * 0.7 + Noise2(xz * 0.35);
    float steep = 0.05 + 0.075 * min(speed, 2.5);
    for (int k = 0; k < 2; k++)
    {
        float phase = frac(turn + k * 0.5), weight = 1 - abs(phase * 2 - 1);
        float2 p = xz - flow * (phase - 0.5) / 0.7 + k * 31.7;
        float size = 1.2;
        for (int i = 0; i < 4; i++)
        {
            float2 at = p * size + i * 9.1;
            slope += NoiseSlope(at).yz * steep * Visible(at, steep * 0.5, hidden) * weight;
            size *= 1.9;
        }
        // Foam is drawn out along the current: the average of a few places up and down the stream.
        float streaks = 0;
        for (int j = -2; j <= 2; j++)
        {
            float2 at = p + way * j * 0.13 * (0.5 + speed);
            streaks += (Noise2(at * 2.3) * 0.5 + Noise2(at * 5.1 + 7) * 0.3 + Noise2(at * 11.7 + 3) * 0.2) / 5;
        }
        foam += weight * smoothstep(0.50, 0.66, streaks);
    }
    return slope;
}

/// Small patches of foam that drift with the current, in the same two turns as the ripples. The drift must start over:
/// the current differs from place to place, so a pattern that is carried on forever is torn into grains.
float Froth(float2 xz, float2 flow)
{
    float turn = Breeze.w * 0.5 + Noise2(xz * 0.35), sum = 0;
    for (int k = 0; k < 2; k++)
    {
        float phase = frac(turn + k * 0.5);
        sum += (1 - abs(phase * 2 - 1)) * Fbm2(xz * 3.1 - flow * (phase - 0.5) * 1.2 + k * 31.7 + Breeze.w * 0.06);
    }
    return sum;
}

/// Bright moving lines where waves gather the sunlight on the bed.
float Caustics(float2 xz)
{
    float t = Breeze.w;
    float a = 1 - abs(NoiseSlope(xz * 2.1 + float2(t * 0.35, t * 0.22)).x * 2 - 1);
    float b = 1 - abs(NoiseSlope(xz.yx * 2.7 + float2(-t * 0.28, t * 0.31) + 5).x * 2 - 1);
    float lines = a * b;
    return lines * lines * lines * lines * 2.6;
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

float4 WaterFragment(WaterVaryings input) : SV_Target0
{
    float3 p = input.position, toCamera = CameraPosition.xyz - p;
    float distance = length(toCamera), wind = Breeze.z;
    float3 v = toCamera / distance;
    float2 flow = (input.data.xy * 255 - 128) / 32, uv = input.clip.xy * Screen.xy;
    float speed = length(flow), current = smoothstep(0.08, 0.35, speed), hidden = 0;

    // The shape of the surface.
    float2 slope = -input.normal.xz / input.normal.y + Swell(p.xz, input.data.z * 5.1).yz;
    float ruffled = lerp(0.35, 1.1, smoothstep(0.30, 0.65, Fbm2(p.xz * 0.035 - Breeze.xy * Breeze.w * 0.05))); // calm patches and gusts
    slope += WindRipples(p.xz, (0.05 + 0.62 * min(wind, 1.2)) * ruffled * lerp(1, 0.35, current), hidden);
    float foam = 0;
    [branch] if (current > 0)
    {
        slope += FlowRipples(p.xz, flow, speed, hidden, foam) * current;
        foam *= smoothstep(1.0, 2.8, speed);
    }
    for (int i = 0; i < 8 && Stirred[i].w > 0; i++)
    {
        float2 away = p.xz - Stirred[i].xz;
        float r = length(away);
        if (r > 4 || abs(p.y - Stirred[i].y) > 1) continue;
        slope += away / max(r, 0.05) * cos(r * 9 - Breeze.w * 11) * Stirred[i].w * exp(-r * 0.9) * smoothstep(0.05, 0.4, r) * 0.55;
    }
    [branch] if (Weather.w > 0 && distance < 40)
    {
        float2 e = float2(0.012, 0);
        float here = Rings(p.xz, Breeze.w);
        slope += float2(Rings(p.xz + e.xy, Breeze.w) - here, Rings(p.xz + e.yx, Breeze.w) - here) / e.x * 0.006 * Weather.w * exp(-distance / 6);
    }
    float3 n = normalize(float3(-slope.x, 1, -slope.y));

    // What lies behind, moved by the waves. Things in front of the water must not be smeared into it.
    float straight = DistanceAt(uv), through = max(straight - distance, 0);
    float4 bent = mul(float4(p + float3(n.x, 0, n.z) * min(through, 2) * 0.55, 1), View);
    float2 uvBent = clamp(bent.xy / bent.w * float2(0.5, -0.5) + 0.5, 0.001, 0.999);
    float far = DistanceAt(uvBent);
    if (far < distance) { uvBent = uv; far = straight; }
    float3 bed = CameraPosition.xyz - v * far;
    float here = input.data.z * 5.1, depth = DepthBehind(p, input.normal, bed, here), path = clamp(far - distance, 0, depth * 1.9 + 0.02); // leaves in front of the water give a negative distance
    float shallow = DepthBehind(p, input.normal, p - v * through, here);
    float3 below = LightAt(uvBent);

    float sun = SunLight(p + float3(0, 0.03, 0), float3(0, 1, 0));
    float3 sunlight = LightColor.rgb * sun, skylight = Ambient(float3(0, 1, 0));
    float bright = dot(sunlight, 1) * saturate(LightDirection.y) / (dot(sunlight, 1) * saturate(LightDirection.y) + dot(skylight, 1) * PI + 1e-4);
    [branch] if (depth < 4 && bright > 0.02)
        below *= 1 + (Caustics(bed.xz + LightDirection.xz * depth * 0.6) - 0.28) * 1.5 * bright * smoothstep(0.03, 0.45, depth) * exp(-depth * 0.55) * exp(-distance / 30);

    // Red light goes first. What floats in the water sends some light back.
    float3 color = below * exp(-path * float3(0.70, 0.34, 0.46));
    float3 murk = float3(0.030, 0.040, 0.020) * (skylight * 1.1 + sunlight * (0.10 + 0.22 * saturate(LightDirection.y)));
    color += murk * (1 - exp(-path * 0.55));

    // The mirror. Seen from above water is clear, seen flat it reflects everything.
    float3 mirrored = reflect(-v, n);
    mirrored.y = abs(mirrored.y) + 0.01;
    mirrored = normalize(mirrored);
    float facing = saturate(dot(n, v));
    float shine = 0.02 + 0.98 * pow(1 - facing, 5) / (1 + 14 * hidden);
    // Two rays, spread a little as real ripples would, and different in each pixel of a block. Without this, reflected
    // leaves and reeds turn into grains.
    float2 pixel = floor(input.clip.xy) % 2;
    float2 spread = (float2(pixel.x + pixel.y * 0.5, pixel.y + pixel.x * 0.5) - 0.75) * (0.012 + 0.05 * sqrt(hidden));
    float3 one = normalize(mirrored + float3(spread.x, 0, spread.y)), two = normalize(mirrored - float3(spread.y, 0, -spread.x) * 0.7);
    color = lerp(color, Share((Mirror(p, one) + Mirror(p, two)) / 2, input.clip.xy), shine);

    Material m = (Material)0;
    m.normal = n;
    m.roughness = clamp(sqrt(sqrt(0.0003 + hidden * 0.5)), 0.13, 0.5);
    m.open = 1;
    color += Shade(m, v, LightDirection.xyz, sunlight) * 0.5;
    float3 toLamp = LampPosition.xyz - p;
    float lamp2 = dot(toLamp, toLamp);
    float3 lamplight = 0;
    if (LampPosition.w > 0 && lamp2 < 144)
    {
        float fade = saturate(1 - lamp2 / 144);
        lamplight = LampColor.rgb * LampLight(p, float3(0, 1, 0)) * fade * fade / (lamp2 + 0.12);
        color += Shade(m, v, toLamp * rsqrt(lamp2), lamplight) * 0.5;
    }

    // Foam: in rapids, along the shore and around things, and on the crests of a storm.
    float froth = Froth(p.xz, flow), lap = 0.05 + 0.035 * sin(Breeze.w * 1.3 + Noise2(p.xz * 0.6) * 9);
    foam = max(foam, smoothstep(lap * (1 + 2 * wind + speed), 0, shallow) * smoothstep(0.42, 0.62, froth) * (0.35 + 0.4 * min(wind + speed, 1)));
    float crest = Swell(p.xz, input.data.z * 5.1).x / max(0.012 + 0.10 * wind * wind, 0.001);
    foam = max(foam, smoothstep(0.9, 1.4, wind) * smoothstep(0.35, 0.75, crest + (froth - 0.5) * 1.6) * smoothstep(0.45, 0.65, Fbm2(p.xz * 1.7 - Breeze.xy * Breeze.w * 0.9)) * 0.8);
    color = lerp(color, float3(0.72, 0.76, 0.77) * (skylight + (sunlight * saturate(LightDirection.y + 0.15) + lamplight) / PI), saturate(foam) * 0.85);

    // A thin film at the very edge, so the shore has no hard line.
    color = lerp(LightAt(uv), color, smoothstep(0, 0.035, shallow));
    if (Air.x > 0) color = lerp(color, SkyColor(float3(-v.x, max(-v.y, 0), -v.z)), 1 - exp(-pow(distance / Air.x, 1.6)));
    return Finish(color);
}
#endif
