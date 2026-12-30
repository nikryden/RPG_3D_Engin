// Grass blades and falling rain and snow. Both are made completely here, without any stored shapes.
cbuffer Tile : register(b1, space1)
{
    float4 Field;        // corner x and z of the ground grid, its side in points, blades in a full tile
    float4 Place;        // corner x and z of this tile, its size, parts per blade
    float4 Pressed[16];  // things that press grass down: x, height, z, radius
};

StructuredBuffer<uint2> Grid : register(t0, space0); // height as a float, then bare and meadow paint nearby water and its speed in 8 bits each

uint Scramble(uint v)
{
    v = v * 747796405u + 2891336453u;
    v = ((v >> ((v >> 28) + 4)) ^ v) * 277803737u;
    return (v >> 22) ^ v;
}
float Roll(inout uint state) { state = Scramble(state); return state / 4294967296.0; }

uint2 GridAt(int2 c) { return Grid[c.y * (int)Field.z + c.x]; }

Varyings Nothing()
{
    Varyings o = (Varyings)0;
    o.clip = float4(0, 0, -1, 1);
    return o;
}

Varyings GrassVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    uint state = Scramble(instance + Scramble((uint)(int)Place.x * 73856093u ^ (uint)(int)Place.y * 19349663u));
    float2 xz = Place.xy + float2(Roll(state), Roll(state)) * Place.z;

    // The same triangles as the ground mesh, or blades would float.
    float2 at = xz - Field.xy, f = frac(at);
    int2 c = (int2)floor(at);
    uint2 g00 = GridAt(c), g10 = GridAt(c + int2(1, 0)), g01 = GridAt(c + int2(0, 1)), g11 = GridAt(c + 1);
    float h00 = asfloat(g00.x), h10 = asfloat(g10.x), h01 = asfloat(g01.x), h11 = asfloat(g11.x);
    float2 slope = f.y > f.x ? float2(h11 - h01, h01 - h00) : float2(h10 - h00, h11 - h10);
    float3 root = float3(xz.x, h00 + dot(slope, f), xz.y);
    float3 up = normalize(float3(-slope.x, 1, -slope.y));

    // Far away there are fewer but wider blades. A blade shrinks before it disappears.
    float distance = length(root - Eye.xyz), near = distance / 9;
    float keep = 1 / (1 + near * near), rank = (instance + 0.5) / Field.w;
    if (rank > keep) return Nothing();
    float size = smoothstep(0, 0.3, 1 - rank / keep) * (1 - smoothstep(42, 58, distance));

    float4 w = float4((1 - f.x) * (1 - f.y), f.x * (1 - f.y), (1 - f.x) * f.y, f.x * f.y);
    float bare = dot(w, float4(g00.y & 255, g10.y & 255, g01.y & 255, g11.y & 255)) / 255;
    float meadow = dot(w, float4(g00.y >> 8 & 255, g10.y >> 8 & 255, g01.y >> 8 & 255, g11.y >> 8 & 255)) / 255;
    float total = bare + meadow, cover = total > 0 ? PaintCover(total, xz) : 0;
    float amount = lerp(NaturalGround(1 - up.y, xz).x, total > 0 ? meadow / total : 0, cover);
    // Reeds stand along quiet shores, in shallow water. Other grass keeps dry.
    float shore = dot(w, float4(g00.y >> 16 & 255, g10.y >> 16 & 255, g01.y >> 16 & 255, g11.y >> 16 & 255)) / 255;
    float above = shore > 0 ? 1 - shore * 2.008 : 1, thicket = Fbm2(xz * 0.13 + 70);
    bool reed = above < 0.10 && above > -0.55 && thicket > 0.52 && Roll(state) < 0.24 * smoothstep(0.52, 0.62, thicket) && g00.y >> 24 < 40;
    if (above < 0.05 && !reed) return Nothing();
    if (!reed && Roll(state) > smoothstep(0.25, 0.85, amount) * (1 - 0.93 * Falling.z)) return Nothing();
    meadow = total > 0 ? cover * meadow / total : 0;

    // Blades grow in tufts that share their height and direction.
    float tuft = Noise2(xz * 1.9), patch = Fbm2(xz * 0.23 + 17);
    float turn = (Noise2(xz * 1.3 + 30) * 2 + Roll(state) * 0.8) * 6.28;
    float height = lerp(0.07, 0.30, tuft * tuft * 0.5 + smoothstep(0.35, 0.7, patch) * 0.5) * (0.6 + 0.8 * Roll(state));
    height *= (1 + 0.55 * meadow) * (0.45 + 0.55 * amount) * size * (1 - 0.25 * Falling.z);
    float pick = Roll(state), shade = Roll(state);
    bool flower = pick < 0.045 * meadow && instance % 2 == 0;
    bool stalk = !flower && pick > 0.965; // a dry stalk with seeds
    if (flower || stalk) height = height * 1.25 + 0.06 * size;

    if (reed)
    {
        height = (0.75 + 0.75 * Roll(state) + max(-above, 0)) * size;
        flower = false; stalk = pick > 0.85;
    }

    float2 lean = float2(cos(turn), sin(turn)) * height * (reed ? 0.05 + 0.20 * shade * shade : flower ? 0.15 : 0.25 + 0.55 * Roll(state));
    float gust = Gust(xz), time = Eye.w;
    float2 blown = Wind.xy * (0.35 + 0.18 * sin(time * 2.6 + pick * 20 + xz.x * 0.8)) * gust * height * (reed ? 0.45 : 1.5);
    lean += blown + Falling.x * height * 0.15;
    for (int i = 0; i < 16 && Pressed[i].w > 0; i++)
    {
        float2 away = xz - Pressed[i].xz;
        float gap = length(away) - Pressed[i].w;
        if (gap > 0.22 || abs(root.y - Pressed[i].y) > 0.7) continue;
        float push = 1 - saturate(gap / 0.22);
        lean = lerp(lean, normalize(away + 1e-4) * height * 0.95, push);
        height *= 1 - 0.45 * push;
    }
    float rise = sqrt(max(height * height - dot(lean, lean) * 0.8, height * height * 0.03));

    int parts = (int)Place.w, row = id / 2;
    bool tip = (int)id == parts * 2;
    float t = tip ? 1 : row / (float)parts, across = tip ? 0 : (id & 1) * 2.0 - 1;
    if (flower && parts > 2) t = row == 0 ? 0 : row == 1 ? 0.90 : row == 2 ? 0.94 : row == 3 ? 0.99 : 1.03;
    float3 middle = root + up * rise * 0.65, top = root + up * rise + float3(lean.x, 0, lean.y);
    float3 a = lerp(root, middle, t), b = lerp(middle, top, t);
    float3 p = lerp(a, b, t), along = normalize(b - a + 1e-5);

    float width = lerp(0.0030, 0.0048, shade) * pow(1 / keep, 0.62) * (0.8 + meadow * 0.2);
    float taper = 1 - t * t * 0.75;
    if (reed) width *= 1.7;
    if (flower) { width *= 0.45; taper = row == 2 || row == 3 ? (0.011 + 0.006 * shade) / width * size : 1; }
    if (stalk) { width *= 0.5; taper = t > 0.6 && t < 1 ? (reed ? 4.5 : 3.2) : 1; }
    float face = turn * 1.7 + shade * 3;
    float3 side = normalize(float3(cos(face), 0, sin(face)));
    // Turn blades that are seen from their edge a little, so they do not vanish.
    float3 view = normalize(Eye.xyz - p);
    side = normalize(side - view * dot(side, view) * 0.6);
    p += side * across * width * taper;

    float3 normal = normalize(cross(side, along));
    normal *= dot(normal, view) < 0 ? -1 : 1;
    float3 color = GrassTint(xz) * lerp(0.75, 1.35, shade) * lerp(0.8, 1.5, t);
    color = lerp(color, float3(0.24, 0.19, 0.085) * (0.6 + 0.6 * t), stalk ? 0.85 : step(0.9, pick) * 0.5);
    color = lerp(color, color * float3(0.75, 1.15, 0.8), meadow);
    if (reed) color = stalk && t > 0.6 ? float3(0.085, 0.042, 0.018) : lerp(float3(0.10, 0.12, 0.035), float3(0.20, 0.19, 0.075), shade) * lerp(0.6, 1.15, t);
    if (flower && (row >= 2 || tip))
    {
        float kind = Noise2(xz * 0.7 + 3) + (shade - 0.5) * 0.3;
        color = kind < 0.42 ? float3(0.80, 0.78, 0.70) : kind < 0.56 ? float3(0.85, 0.62, 0.05) : float3(0.42, 0.16, 0.62);
    }
    color = lerp(color, float3(0.30, 0.25, 0.13), Falling.z * 0.8); // what sticks out of the snow is dry

    Varyings o;
    o.position = p;
    o.normal = normalize(normal * 0.45 + up * 0.9 + side * across * 0.25);
    o.local = float3(t, across, shade);
    o.data = float4(color, 0);
    o.more = float4(t, across * 0.5 + 0.5, 0, 0);
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}

struct DropVaryings { float4 clip : SV_Position; float2 uv : TEXCOORD0; float2 look : TEXCOORD1; };

/// Rain and snow fall through a box around the camera. What leaves it on one side comes back on the other.
DropVaryings DropVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    static const float2 Corners[6] = { float2(-1, 0), float2(1, 0), float2(1, 1), float2(-1, 0), float2(1, 1), float2(-1, 1) };
    uint state = Scramble(instance);
    float3 seed = float3(Roll(state), Roll(state), Roll(state)), box = float3(26, 15, 26);
    float own = Roll(state), time = Eye.w;
    bool snow = Falling.y > Falling.x;
    float3 speed = snow ? float3(Wind.x * Wind.z * 2.5, -1.1 - own * 0.6, Wind.y * Wind.z * 2.5)
        : float3(Wind.x * Wind.z * 5, -9.5 - own * 2, Wind.y * Wind.z * 5);
    float3 p = seed * box + speed * time;
    if (snow) p += float3(sin(time * 1.3 + own * 40), 0, cos(time * 1.1 + own * 60)) * 0.35;
    p = Eye.xyz + (frac((p - Eye.xyz) / box) - 0.5) * box;

    float2 corner = Corners[id];
    float3 view = p - Eye.xyz;
    float distance = length(view);
    float3 along = snow ? RayUp.xyz / length(RayUp.xyz) : normalize(speed);
    float3 side = normalize(cross(along, view));
    float width = snow ? 0.012 + 0.008 * own : 0.0022 + 0.0007 * distance;
    p += side * corner.x * width + along * (corner.y - 0.5) * (snow ? width * 2 : 0.42 + 0.25 * own);

    DropVaryings o;
    o.uv = corner;
    o.look = float2(snow ? 1 : 0, saturate(distance - 0.6) * (1 - smoothstep(9, 13, distance)));
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}
