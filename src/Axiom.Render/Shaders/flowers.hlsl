// Wild flowers in the grass. Each has a stem and up to 10 petals, all made here from its number.

/// Buttercup, ox-eye daisy, cow parsley, meadow cranesbill and red clover. Every sort has its own places.
int SortOf(float2 xz, float pick)
{
    float2 at = xz * 0.10;
    float yellow = Noise2(at + 3) + 0.38, white = Noise2(at * 1.3 + 41), lace = Noise2(at * 0.8 + 77) - 0.02, blue = Noise2(at * 1.1 + 19) - 0.06, red = Noise2(at * 1.7 + 63) - 0.08;
    float all = yellow * yellow + white * white + lace * lace + blue * blue + red * red, r = pick * all;
    if ((r -= yellow * yellow) < 0) return 0;
    if ((r -= white * white) < 0) return 1;
    if ((r -= lace * lace) < 0) return 2;
    return (r -= blue * blue) < 0 ? 3 : 4;
}

Varyings FlowerVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    static const float2 Corners[6] = { float2(0, -1), float2(0, 1), float2(1, -1), float2(1, -1), float2(0, 1), float2(1, 1) };
    uint state = Scramble(instance * 31u + Scramble((uint)(int)Place.x * 73856093u ^ (uint)(int)Place.y * 19349663u ^ 5u));
    float2 xz = Place.xy + float2(Roll(state), Roll(state)) * Place.z, at = xz - Field.xy, f = frac(at);
    int2 c = (int2)floor(at);
    uint4 g00 = GridAt(c), g10 = GridAt(c + int2(1, 0)), g01 = GridAt(c + int2(0, 1)), g11 = GridAt(c + 1);
    float h00 = asfloat(g00.x), h10 = asfloat(g10.x), h01 = asfloat(g01.x), h11 = asfloat(g11.x);
    float2 slope = f.y > f.x ? float2(h11 - h01, h01 - h00) : float2(h10 - h00, h11 - h10);
    float3 root = float3(xz.x, h00 + dot(slope, f), xz.y);

    float4 w = float4((1 - f.x) * (1 - f.y), f.x * (1 - f.y), (1 - f.x) * f.y, f.x * f.y);
    float bare = dot(w, float4(g00.y & 255, g10.y & 255, g01.y & 255, g11.y & 255)) / 255;
    float meadow = dot(w, float4(g00.y >> 8 & 255, g10.y >> 8 & 255, g01.y >> 8 & 255, g11.y >> 8 & 255)) / 255;
    float shore = dot(w, float4(g00.y >> 16 & 255, g10.y >> 16 & 255, g01.y >> 16 & 255, g11.y >> 16 & 255)) / 255;
    float wild = Wildness(xz, dot(w, float4(g00.z & 255, g10.z & 255, g01.z & 255, g11.z & 255)) / 255);
    float steep = 1 - 1 / sqrt(1 + dot(slope, slope));
    // They come in drifts, and grow in tall grass and on what is painted as meadow.
    float drift = smoothstep(0.36, 0.62, Fbm2(xz * 0.16 + 12)), chance = max(meadow, wild * (0.12 + 0.88 * drift));
    if (bare > 0.08 || shore > 0.45 || steep > 0.12 || Roll(state) > chance * (1 - Falling.z) * Strewn.y * (1 - 0.5 * Plants.w)) return Nothing();

    float distance = length(root - Eye.xyz), keep = 1 / (1 + distance * distance / 400), rank = (instance + 0.5) / Place.w;
    float size = (1 - smoothstep(38, 47, distance)) * smoothstep(0, 0.2, 1 - rank / keep) * (0.8 + 0.4 * Roll(state));
    int sort = SortOf(xz, Roll(state));
    float own = Roll(state), turn = Roll(state) * 6.28, tilt = Roll(state) * 0.5;
    static const float Heights[5] = { 0.42, 0.50, 0.78, 0.46, 0.30 };
    float height = Heights[sort] * lerp(0.55, 1.05, max(wild, meadow * 0.5)) * (0.75 + 0.5 * own) * min(size * 1.6, 1);

    // The stem leans, and the wind moves it.
    float2 lean = float2(cos(turn), sin(turn)) * height * (0.10 + 0.12 * own);
    lean += WayAt(xz, Eye.w) * (0.35 + 0.18 * sin(Eye.w * 2.4 + own * 20 + xz.x * 0.8)) * Gust(xz) * height * 0.8;
    float3 top = root + float3(lean.x, sqrt(max(height * height - dot(lean, lean), height * height * 0.1)), lean.y);
    float3 bend = lerp(root, top, 0.5) + float3(-lean.x, height * 0.06, -lean.y) * 0.18;
    float3 out0 = normalize(top - bend + float3(cos(turn), 0, sin(turn)) * height * tilt * 0.5);

    uint quad = id / 6;
    float2 corner = Corners[id % 6];
    // Far away blossoms are drawn larger, so that a meadow keeps its color.
    float larger = 1 + distance * 0.035;
    float3 p, normal, color;
    if (quad < 2)
    {
        float3 a = quad == 0 ? root : bend, b = quad == 0 ? bend : top;
        p = lerp(a, b, corner.x);
        float3 side = normalize(cross(b - a, p - Eye.xyz));
        p += side * corner.y * 0.0013 * larger;
        normal = normalize(float3(side.z, 0.8, -side.x));
        color = float3(0.075, 0.125, 0.025);
    }
    else
    {
        int n = (int)quad - 2;
        float3 u = normalize(cross(out0, abs(out0.y) > 0.9 ? float3(1, 0, 0) : float3(0, 1, 0))), v = cross(out0, u);
        if (sort == 2 || sort == 4)
        {
            // Many small blossoms: a flat plate of them on cow parsley, a ball on clover.
            float a = n * 2.39996 + own * 6, r = sqrt((n + 0.5) / 10), radius = (sort == 2 ? 0.046 : 0.011) * larger, one = (sort == 2 ? 0.013 : 0.0075) * larger;
            float3 way = u * cos(a) * r + v * sin(a) * r;
            float3 middle = top + way * radius + out0 * (sort == 2 ? -r * r * 0.012 : (1 - r * r) * radius * 1.3);
            float3 face = normalize(out0 + way * (sort == 2 ? 0.25 : 1.4));
            float3 x = normalize(cross(face, v + 0.01)), y = cross(face, x);
            float spin = own * 9 + n;
            p = middle + (x * (corner.x - 0.5) * 2 * cos(spin) + y * corner.y * cos(spin) - x * corner.y * sin(spin) + y * (corner.x - 0.5) * 2 * sin(spin)) * one * 0.8 * size;
            normal = face;
            color = sort == 2 ? float3(0.74, 0.76, 0.66) * (0.75 + 0.25 * Hash2(float2(n, own * 90))) : lerp(float3(0.52, 0.12, 0.30), float3(0.66, 0.36, 0.48), n / 10.0);
        }
        else
        {
            static const float Radii[4] = { 0.0160, 0.022, 0, 0.0175 }, Rises[4] = { 0.75, 0.10, 0, 0.28 };
            int petals = sort == 1 ? 8 : 5;
            bool heart = n >= petals;
            float radius = Radii[sort] * larger * size, rise = Rises[sort];
            float a = turn + (heart ? (n - petals) * 0.785 : n * 6.28319 / petals), wide = sort == 1 ? 0.33 : 0.62;
            float3 way = u * cos(a) + v * sin(a), across = cross(out0, way);
            if (heart)
            {
                // The middle: squares turned against each other look round.
                float r = radius * (sort == 1 ? 0.34 : 0.20);
                p = top + out0 * radius * (0.10 + 0.02 * n) + (way * (corner.x * 2 - 1) + across * corner.y) * r * 0.75;
                normal = out0;
                color = sort == 3 ? float3(0.45, 0.42, 0.48) : float3(0.78, 0.48, 0.03);
            }
            else
            {
                float t = corner.x;
                p = top + (way * t + out0 * t * t * rise) * radius + across * corner.y * radius * wide * lerp(0.35, 1, t);
                normal = normalize(out0 - way * rise * 0.5);
                color = sort == 0 ? float3(0.86, 0.60, 0.015) : sort == 1 ? float3(0.80, 0.80, 0.76) : float3(0.24, 0.20, 0.66);
                color *= lerp(0.72, 1.05, t) * (0.88 + 0.24 * own);
            }
        }
    }
    p = Yield(p, root.y, 1);
    Varyings o;
    o.position = p;
    o.normal = normalize(normal + float3(0, 0.35, 0));
    o.local = float3(1, 0, own);
    o.data = float4(color, 0);
    o.more = float4(quad < 2 ? 0.4 : 1, 0.5, 0, 0);
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}
