// Lakes and rivers. The surface bends the picture behind it, takes light away with depth, and mirrors the world.
struct WaterVaryings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float4 data : TEXCOORD2; // flow x and z, depth, how wild it is below a fall
    float3 fall : TEXCOORD3; // meters below the ledge, layer of the fall or 0, and how rough rapids are
};

#ifdef VERTEX
WaterVaryings WaterVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3)
{
    WaterVaryings o;
    o.position = position;
    o.fall = float3((more.x + more.y * 256) * 255 / 2048, round(more.z * 255), more.w);
    o.position.y += Swell(position.xz, data.z * 5.1).x + (more.w > 0 ? Chop(position.xz, (data.xy * 255 - 128) / 32, more.w).x : 0);
    if (more.z > 0) o.position.xz += normalize(normal.xz + 1e-5) * Swelling(position, normal, o.fall.x, o.fall.y);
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
        foam *= smoothstep(0.7, 1.4, speed) * 0.6;
    }
    float upright = input.normal.y / length(input.normal), fall = 1 - smoothstep(0.62, 0.90, upright), wild = input.data.w * (1 - fall), threads = 0;
    float layer = round(input.fall.y), fallen = input.fall.x, rapid = input.fall.z, relief = 1, clump = 1;
    if (layer > 1.5) fall = 1;
    [branch] if (fall > 0)
    {
        threads = Threads(p, input.normal, fallen, layer);
        // The layers in front are only clumps and drops. Further down there are more of them.
        [branch] if (layer > 1.5)
        {
            // Their edges break up into drops, finer than the threads, and near drops are round.
            float drops = (Noise2(float2(dot(p.xz, normalize(float2(-input.normal.z, input.normal.x) + 1e-5)) * 46, (Breeze.w - sqrt(fallen / 4.9 + 0.01)) * 30 + layer * 9)) - 0.5) * 0.17;
            float thin = threads + drops - lerp(0.72, layer > 2.5 ? 0.60 : 0.555, saturate(fallen / 2.2));
            clip(thin);
            clump = smoothstep(0, 0.10, thin);
        }
        // Threads are round, so one side of each is brighter.
        float2 side = normalize(float2(-input.normal.z, input.normal.x) + 1e-5);
        float beside = Threads(p + float3(side.x, 0, side.y) * 0.035, input.normal, fallen, layer);
        float3 round_ = normalize(normalize(input.normal) * float3(1, 0.4, 1) - float3(side.x, 0, side.y) * clamp((beside - threads) * 9, -1.1, 1.1));
        relief = 0.45 + 0.75 * saturate(dot(round_, LightDirection.xyz) * 0.6 + 0.4);
    }
    float3 chop = 0;
    [branch] if (rapid > 0)
    {
        chop = Chop(p.xz, flow, rapid);
        slope += chop.yz;
    }
    [branch] if (wild > 0)
    {
        // Water boils up below a fall.
        float t = Breeze.w;
        slope += (NoiseSlope(p.xz * 1.6 + float2(t * 0.9, -t * 0.7)).yz + NoiseSlope(p.xz * 3.4 + float2(-t * 1.3, t * 1.1) + 9).yz * 0.8) * 0.28 * wild;
    }
    // Rings that were left behind and grow. Where many of them touch they add up to a wake.
    float wash = 0;
    for (int i = 0; i < 48 && Ripples[i].w > 0; i++)
    {
        float2 away = p.xz - Ripples[i].xz;
        float age = Ages[i / 4][i % 4], r = length(away), off = r - 0.12 - 0.85 * age, wide = 0.10 + 0.17 * age;
        if (r > 4.5 || abs(p.y - Ripples[i].y) > 0.8) continue;
        float left = saturate(1 - age / 3.6);
        slope += away / max(r, 0.05) * cos(off * 2 * PI / (0.34 + 0.20 * age)) * exp(-off * off / (2 * wide * wide)) * Ripples[i].w * left * left * smoothstep(0, 0.12, age + 0.05) * 0.85 / (0.7 + r * 0.5);
        wash = max(wash, smoothstep(0.42 + 0.25 * age, 0.05, r) * saturate(Ripples[i].w * 1.5 - 0.25) * exp(-age * 1.5));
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
    float here = input.data.z * 5.1, depth = DepthBehind(p, input.normal, bed, here), path = clamp(far - distance, 0, depth * 1.9 + 0.02) * (1 - 0.9 * fall); // leaves in front of the water give a negative distance
    float shallow = DepthBehind(p, input.normal, p - v * through, here);
    float3 below = LightAt(uvBent);

    float sun = SunLight(p + float3(0, 0.03, 0), float3(0, 1, 0));
    float3 sunlight = LightColor.rgb * sun, skylight = Ambient(float3(0, 1, 0));
    float bright = dot(sunlight, 1) * saturate(LightDirection.y) / (dot(sunlight, 1) * saturate(LightDirection.y) + dot(skylight, 1) * PI + 1e-4);
    [branch] if (depth < 4 && bright > 0.02)
        below *= 1 + (Caustics(bed.xz + LightDirection.xz * depth * 0.6) - 0.28) * 1.5 * bright * smoothstep(0.03, 0.45, depth) * exp(-depth * 0.55) * exp(-distance / 30);

    // Red light goes first. What floats in the water sends some light back.
    float3 color = below * exp(-path * float3(0.60, 0.14, 0.19));
    float3 murk = lerp(float3(0.011, 0.042, 0.036), float3(0.030, 0.040, 0.038), fall) * (skylight * 1.1 + sunlight * (0.10 + 0.22 * saturate(LightDirection.y)));
    color += murk * (1 - exp(-path * 0.55));

    // The mirror. Seen from above water is clear, seen flat it reflects everything.
    float3 mirrored = reflect(-v, n);
    mirrored.y = abs(mirrored.y) + 0.01;
    mirrored = normalize(mirrored);
    float facing = saturate(dot(n, v));
    float shine = (0.02 + 0.98 * pow(1 - facing, 5) / (1 + 14 * hidden)) * (1 - fall);
    // Two rays, spread a little as real ripples would, and different in each pixel of a block. Without this, reflected
    // leaves and reeds turn into grains.
    float2 pixel = floor(input.clip.xy) % 2;
    float2 spread = (float2(pixel.x + pixel.y * 0.5, pixel.y + pixel.x * 0.5) - 0.75) * (0.012 + 0.05 * sqrt(hidden));
    float3 one = normalize(mirrored + float3(spread.x, 0, spread.y)), two = normalize(mirrored - float3(spread.y, 0, -spread.x) * 0.7);
    color = lerp(color, Share(fall > 0.95 ? 0 : (Mirror(p, one) + Mirror(p, two)) / 2, input.clip.xy), shine);

    Material m = (Material)0;
    m.normal = n;
    m.roughness = clamp(sqrt(sqrt(0.0003 + hidden * 0.5)), 0.13, 0.5);
    m.open = 1;
    color += Shade(m, v, LightDirection.xyz, sunlight) * 0.5 * (1 - fall);
    float3 toLamp = LampPosition.xyz - p;
    float lamp2 = dot(toLamp, toLamp);
    float3 lamplight = 0;
    if (LampPosition.w > 0 && lamp2 < 144)
    {
        float fade = saturate(1 - lamp2 / 144);
        lamplight = LampColor.rgb * LampLight(p, float3(0, 1, 0)) * fade * fade / (lamp2 + 0.12);
        color += Shade(m, v, toLamp * rsqrt(lamp2), lamplight) * 0.5 * (1 - fall);
    }

    // Foam: in rapids, along the shore and around things, and on the crests of a storm.
    float froth = Froth(p.xz, flow), lap = 0.05 + 0.035 * sin(Breeze.w * 1.3 + Noise2(p.xz * 0.6) * 9);
    foam = max(foam, smoothstep(lap * (1 + 2 * wind + 4 * speed), 0, shallow) * smoothstep(0.42, 0.62, froth) * (0.35 + 0.4 * min(wind + speed, 1)));
    foam = max(foam, fall * lerp(0.12, 1, smoothstep(0.36, 0.58, threads)) * smoothstep(0.0, 0.12, here * upright) * smoothstep(0, 0.35, fallen + 0.1));
    if (layer > 1.5) foam = 1;
    float churned = max(saturate(rapid * 0.95 + chop.x * 1.6) * smoothstep(0, 0.15, rapid), max(wild, wash * 0.75));
    [branch] if (churned > 0.01) foam = max(foam, Web(p.xz, flow, saturate(churned)) * smoothstep(0, 0.2, churned));
    float crest = Swell(p.xz, input.data.z * 5.1).x / max(0.012 + 0.10 * wind * wind, 0.001);
    foam = max(foam, smoothstep(0.9, 1.4, wind) * smoothstep(0.35, 0.75, crest + (froth - 0.5) * 1.6) * smoothstep(0.45, 0.65, Fbm2(p.xz * 1.7 - Breeze.xy * Breeze.w * 0.9)) * 0.8);
    color = lerp(color, float3(0.72, 0.76, 0.77) * (lerp(skylight, dot(skylight, 1.0 / 3), 0.6 * fall) + (sunlight * lerp(saturate(dot(n, LightDirection.xyz) * 0.8 + 0.2), saturate(LightDirection.y + 0.15), max(fall, 0.35)) + lamplight) / PI) * lerp(1, (0.30 + 1.15 * threads) * relief * lerp(0.74, 1.10, clump * (layer > 1.5 ? 1 : 0.35)), fall), saturate(foam) * lerp(0.85, 0.93, fall));

    // A thin film at the very edge, so the shore has no hard line. Fast water has a frayed edge.
    float fray = max(saturate(speed * 0.8), wild) * (1 - fall);
    color = lerp(LightAt(uv), color, smoothstep(0, 0.035 + 0.12 * fall + 0.05 * fray, shallow * upright - fray * 0.16 * Noise2(p.xz * 5.3 - flow * 0.1)));
    if (Air.x > 0) color = lerp(color, SkyColor(float3(-v.x, max(-v.y, 0), -v.z)), 1 - exp(-pow(distance / Air.x, 1.6)));
    return Finish(color);
}
#endif
