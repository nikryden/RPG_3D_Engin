// Animals: fur made of layers of hairs, wet scales, fins, frog skin and the wings of butterflies. All of it is math.
// Places are where a point was made (local), so patterns stay on the body. Coats are numbered as in Coat, Coat.cs.
struct BeastVaryings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2;
    float4 data : TEXCOORD3; // height above water nearby, which layer of the fur (0 is the skin, 1 the tips), how long it is here, height above the feet
    nointerpolation float4 more : TEXCOORD4; // coat, a number of its own
};

/// The colors of fur. BaseColor is the main one; white is where many animals are white: chest, belly, paws and snout.
float3 FurColor(float3 at, int coat, float own)
{
    float3 side = float3(abs(at.x), at.yz);
    float uneven = (Fbm(at * 14 + own * 9) - 0.5), fine = (ValueNoise(at * float3(160, 90, 60)) - 0.5);
    static const float3 coats[] = { float3(0.155, 0.070, 0.030), float3(0.022, 0.020, 0.019), float3(0.260, 0.215, 0.165), float3(0.520, 0.225, 0.070), float3(0.020, 0.018, 0.018) };
    float3 color = coats[coat] * (1 + 0.5 * uneven + 0.35 * fine);
    if (coat <= 1) // dogs: 0.52 m high at the shoulder, nose at z = 0.62
    {
        float belly = smoothstep(0.30, 0.22, at.y + uneven * 0.10) * smoothstep(-0.32, -0.20, at.z);
        float chest = smoothstep(0.22, 0.30, at.z + uneven * 0.10) * smoothstep(0.50, 0.42, at.y + uneven * 0.1);
        float muzzle = smoothstep(0.50, 0.545, at.z + uneven * 0.03) + smoothstep(0.014, 0.006, side.x + uneven * 0.02) * smoothstep(0.36, 0.40, at.z) * smoothstep(0.55, 0.60, at.y);
        float socks = smoothstep(0.15, 0.09, at.y + uneven * 0.08), tip = smoothstep(-0.52, -0.58, at.z + uneven * 0.05);
        float pale = saturate(max(max(belly, chest), max(muzzle, max(socks, tip))));
        // A dark saddle along the back on the brown one.
        float saddle = coat == 0 ? smoothstep(0.44, 0.53, at.y + uneven * 0.12) * smoothstep(0.34, 0.2, at.z) : 0;
        color = lerp(color, color * 0.30, saddle * 0.85);
        return lerp(color, (coat == 0 ? float3(0.52, 0.40, 0.26) : float3(0.66, 0.63, 0.58)) * (1 + 0.25 * fine), pale);
    }
    // Cats: 0.27 m high at the shoulder, nose at z = 0.26.
    if (coat <= 3)
    {
        // Stripes run around the body and the legs, and along the back. On the forehead they make an M.
        float bend = Fbm(at * 22 + own * 5) * 1.6, body = at.z * 210 + bend * 3 + side.y * 14, legs = at.y * 260 + bend * 2, tail = at.z * 190;
        float where_ = at.y < 0.13 ? sin(legs) : at.z < -0.20 ? sin(tail) : at.z > 0.17 ? sin(side.x * 420 + bend) * smoothstep(0.27, 0.30, at.y) : sin(body);
        float stripe = smoothstep(0.15, 0.75, where_) * smoothstep(0.10, 0.02, abs(at.y - 0.2) - 0.10);
        stripe = max(stripe, smoothstep(0.016, 0.008, side.x) * smoothstep(0.235, 0.25, at.y) * step(at.z, 0.14));
        color *= lerp(1.12, coat == 2 ? 0.26 : 0.52, stripe);
        float pale = saturate(smoothstep(0.165, 0.135, at.y + uneven * 0.05) * smoothstep(0.10, 0.125, at.y) + smoothstep(0.225, 0.24, at.z) * smoothstep(0.275, 0.262, at.y));
        return lerp(color, coat == 2 ? float3(0.42, 0.37, 0.30) : float3(0.68, 0.52, 0.36), pale * 0.75);
    }
    float bib = smoothstep(0.12, 0.15, at.z + uneven * 0.06) * smoothstep(0.262, 0.246, at.y + uneven * 0.03), paws = smoothstep(0.055, 0.04, at.y + uneven * 0.04);
    return lerp(color, float3(0.72, 0.70, 0.66), saturate(bib + paws));
}

static float LegsBelow = 0.30, FineHair = 1;

/// Hairs: returns how much of this pixel they cover at this layer. Shade is how deep in the fur the light still is.
float Hairs(float3 at, float layer, float fur, float pixel, float distance, out float shade)
{
    // Hair lies along the body and down the legs. Short fur has fine hairs, and little shadow between them.
    at *= (at.y > LegsBelow ? float3(1, 1, 0.45) : float3(1, 0.45, 1)) * FineHair;
    float tufts = ValueNoise(at * 260), hairs = ValueNoise(at * 900);
    float seen = saturate(1.6 - pixel * 900);
    float height = lerp(tufts, lerp(hairs, tufts, 0.05 + 0.28 * saturate(fur * 45)), seen);
    shade = lerp(lerp(lerp(0.80, 0.42, saturate(fur * 32)), 1.12, layer) * lerp(1, 0.78 + 0.44 * height, seen), 0.92, smoothstep(9, 22, distance));
    if (layer <= 0) return 1;
    float edge = lerp(0.20, 0.72, layer);
    return saturate((height - edge) / max(0.10, pixel * 160) + 0.5);
}

/// Scales in rows along the body: x and y are the tilt of the surface, z is dark between them, w is a number for each.
float4 ScaleRows(float2 at, float size)
{
    float2 q = at / size;
    float4 best = 0;
    // Each scale lies over the next one towards the tail. The first disc from the front that holds the point is on top.
    float row = floor(q.y * 2);
    float reach = -1e9;
    for (int j = -1; j <= 1; j++)
    {
        float r = row + j, shift = frac(r * 0.5) * 1.0;
        float2 middle = float2((floor(q.x - shift) + shift + 0.5), (r + 0.5) * 0.5);
        for (int i = 0; i <= 1; i++)
        {
            float2 d = q - middle - float2(i, 0);
            float far = length(d);
            if (far < 0.72 && middle.x + i > reach) { reach = middle.x + i; best = float4(d * 1.1, smoothstep(0.55, 0.72, far), Hash2(float2(middle.x + i, r))); }
        }
    }
    return best;
}

Material Hide(BeastVaryings i, float3 n, float distance, out float cover)
{
    Material m;
    float3 at = i.local;
    int kind = (int)Look.x, coat = (int)i.more.x;
    float own = i.more.y, pixel = distance * 0.0012, height = 0, thirst = 0.4, near = exp(-distance / 5);
    m.color = BaseColor.rgb;
    m.roughness = Look.y;
    m.metal = m.soft = 0;
    m.glow = m.through = 0;
    m.open = 1;
    m.normal = n;
    cover = 1;
    if (kind == 24)
    {
        float shade;
        if (coat > 1) { LegsBelow = 0.15; FineHair = 1.7; }
        cover = Hairs(at, i.data.y, i.data.z, pixel, distance, shade);
        m.color = FurColor(at, coat, own) * shade;
        m.soft = 0.45;
        m.through = m.color * 0.5 * i.data.y;
        m.open = lerp(lerp(0.95, 0.45, saturate(i.data.z * 32)), 1, i.data.y);
        if (distance > 9) m.open = max(m.open, smoothstep(9, 22, distance) * 0.9);
        m.color = lerp(m.color, float3(0.12, 0.09, 0.06), 0.35 * smoothstep(0.07, 0.0, i.data.w)); // dust on the paws
        // Hairs glisten along their length, not across.
        m.normal = normalize(n + (float3(Hash(floor(at * 700)), Hash(floor(at * 700) + 5), Hash(floor(at * 700) + 9)) - 0.5) * 0.7 * near);
        m.roughness = 0.62;
    }
    else if (kind == 25) // fish: dark above, silver on the sides, white below
    {
        float size = 1 / Look.z;
        float4 scale = ScaleRows(float2(-at.z, at.y), size);
        float seen = saturate(1.5 - pixel / size * 3) * (at.z > Look.w * (0.74 + 0.16 * pow(saturate(abs(at.y) / (Look.w * 0.28)), 2)) ? 0 : 1); // no scales on the head
        float up = i.normal.y; // countershading follows the body
        float back = smoothstep(-0.004, 0.022, at.y), belly = smoothstep(-0.008, -0.028, at.y);
        float3 silver = m.color;
        if (coat == 10) // perch: green-gold with dark bars and a white belly
        {
            float bars = smoothstep(0.25, 0.75, sin(at.z * 150 + 0.7 + (Noise2(at.zy * 40) - 0.5) * 1.6)) * smoothstep(-0.026, 0.004, at.y) * step(at.z, 0.085);
            m.color = lerp(m.color, m.color * float3(0.20, 0.26, 0.20), back);
            m.color = lerp(m.color, float3(0.028, 0.035, 0.022), bars * 0.85);
        }
        else if (coat == 12) // pike: olive with rows of pale spots
        {
            float spots = smoothstep(0.60, 0.72, ValueNoise(float3(at.x * 20, at.y * 75, at.z * 42) + own * 7));
            m.color = lerp(m.color * 0.62, float3(0.42, 0.40, 0.16), spots * 0.8);
            m.color = lerp(m.color, m.color * 0.4, smoothstep(0.02, 0.055, at.y));
        }
        else m.color = lerp(m.color, float3(0.030, 0.042, 0.045), back); // roach: blue-gray back
        m.color = lerp(m.color, float3(0.62, 0.60, 0.52), belly * 0.85);
        // The cover of the gills is a plate with a dark edge, and the mouth a line below the nose. Look.w is where the head begins.
        float tall = Look.w * 0.28, gill = at.z - Look.w * (0.74 + 0.16 * pow(saturate(abs(at.y) / tall), 2));
        float edge = smoothstep(Look.w * 0.035, 0, abs(gill)) * smoothstep(tall, tall * 0.7, abs(at.y));
        float mouth = smoothstep(Look.w * 0.022, 0, abs(at.y + Look.w * 0.075 - (at.z - Look.w * 1.5) * 0.25)) * step(Look.w * 1.42, at.z);
        m.color *= (1 - 0.62 * edge) * (1 - 0.75 * mouth) * (1 + 0.25 * smoothstep(0, Look.w * 0.12, gill) * smoothstep(Look.w * 0.5, 0, gill));
        m.color *= lerp(1, (0.78 + 0.5 * scale.w) * (1 - 0.55 * scale.z), seen);
        m.metal = lerp(0.45, 0.1, max(back * 0.6, belly));
        m.roughness = 0.30;
        height = seen * (0.5 - dot(scale.xy, scale.xy)) * size * 0.07;
        thirst = 0;
    }
    else if (kind == 26) // fins: rays with thin skin between them, which light shines through
    {
        float rays = abs(frac((at.y * 0.8 + at.x + at.z * 0.35) * Look.z) - 0.5) * 2, seen = saturate(1.4 - pixel * Look.z * 2);
        m.color *= lerp(1, lerp(0.65, 1.15, rays), seen);
        m.through = m.color * 0.9;
        m.soft = 0.3;
        cover = lerp(0.78, lerp(1, 0.62, rays), seen);
        thirst = 0;
    }
    else if (kind == 27) // frogs: wet skin with warts, dark spots and a pale line along the back
    {
        float3 cells = at * 95 + own * 13;
        float spots = smoothstep(0.60, 0.68, ValueNoise(cells)) * smoothstep(-0.012, 0.0, at.y), warts = ValueNoise(at * 420);
        float line_ = smoothstep(0.0022, 0.0010, abs(at.x)) * smoothstep(0.0, 0.01, at.y);
        m.color = lerp(m.color, lerp(m.color.grr * float3(1.1, 0.9, 0.35), m.color, own), 0.55) * (0.75 + 0.5 * Fbm(at * 120));
        m.color = lerp(m.color, float3(0.022, 0.020, 0.010), spots * 0.9);
        m.color = lerp(m.color, float3(0.34, 0.42, 0.10), line_ * 0.8);
        m.color = lerp(m.color, float3(0.50, 0.47, 0.34), smoothstep(-0.005, -0.014, at.y));
        m.roughness = 0.32;
        m.soft = 0.15;
        height = warts * 0.00022 * near;
        thirst = 0.1;
    }
    else if (kind == 28) // wings of butterflies: veins from the shoulder, and a pattern for each kind
    {
        float2 q = float2(abs(at.x), at.z) / Look.z; // 1 is the tip of the front wing
        bool fore = Look.w > 0.5;
        float far = length(q), angle = atan2(q.y, q.x), edge = smoothstep(0.80, 0.98, far * (fore ? 1 : 1.32));
        float lead = 0.80 * q.x + 0.16 - q.y; // how far behind the front edge
        float3 dark = float3(0.016, 0.012, 0.010);
        float dust = 0.85 + 0.3 * Fbm(at * 900);
        if (coat == 30) // brimstone: pale yellow with one orange spot
            m.color = lerp(float3(0.70, 0.66, 0.10), float3(0.72, 0.24, 0.03), smoothstep(0.055, 0.03, length(q - (fore ? float2(0.50, 0.22) : float2(0.42, -0.30)))));
        else if (coat == 31) // peacock: brick red with an eye on every wing
        {
            m.color = lerp(float3(0.36, 0.060, 0.022), float3(0.09, 0.05, 0.035), edge);
            float eye = length((q - (fore ? float2(0.76, 0.42) : float2(0.55, -0.42))) * float2(1, 1.15));
            m.color = lerp(m.color, float3(0.62, 0.45, 0.16), smoothstep(0.200, 0.175, eye));
            m.color = lerp(m.color, dark, smoothstep(0.150, 0.130, eye));
            m.color = lerp(m.color, float3(0.10, 0.16, 0.48), smoothstep(0.100, 0.070, eye));
            if (fore) m.color = lerp(m.color, dark, smoothstep(0.03, 0.0, length((float2(q.x - 0.44, lead)) * float2(1, 0.45)) - 0.09));
        }
        else if (coat == 32) // small tortoiseshell: orange, black bars at the front edge, blue spots along the rim
        {
            m.color = float3(0.66, 0.17, 0.018);
            float bars = fore ? smoothstep(0.15, 0.55, sin(q.x * 21 - 1.6)) * smoothstep(0.34, 0.24, lead + 0.05 * sin(q.x * 21)) : smoothstep(0.42, 0.32, far);
            m.color = lerp(m.color, float3(0.68, 0.48, 0.12), fore ? smoothstep(0.40, 0.26, lead) * smoothstep(0.2, 0.35, q.x) * (1 - bars) * 0.8 : 0);
            m.color = lerp(m.color, dark, max(bars, edge));
            m.color = lerp(m.color, float3(0.10, 0.22, 0.60), edge * smoothstep(0.30, 0.12, abs(frac(angle * 5) - 0.5)) * smoothstep(1.02, 0.94, far * (fore ? 1 : 1.32)));
        }
        else // cabbage white: black tip and one or two spots
        {
            m.color = float3(0.74, 0.73, 0.64);
            float tip = fore ? smoothstep(0.78, 0.86, q.x + q.y * 0.45) : 0;
            m.color = lerp(m.color, dark * 2, max(tip, fore ? smoothstep(0.075, 0.055, length(q - float2(0.58, 0.18))) : 0));
        }
        float veins = smoothstep(0.42, 0.49, abs(frac(angle * 3.6 + 0.2) - 0.5)) * smoothstep(0.15, 0.4, far) * saturate(1.3 - pixel * 1500);
        m.color *= dust * (1 - 0.45 * veins);
        m.color = lerp(m.color, dark * 3, smoothstep(0.16, 0.05, far) * 0.6);
        m.through = m.color * 0.8;
        m.soft = 0.45;
        m.roughness = 0.75;
        thirst = 0;
    }
    float wet = max(Weather.x * 0.8 * (Here == 0), smoothstep(0.06, 0, i.data.x));
    m.color *= 1 - thirst * wet;
    m.roughness *= lerp(1, 0.6, wet);
    if (i.data.x < 0) m.roughness = 1; // under water nothing glistens
    if (height != 0) m.normal = Bump(n, i.position, height, 0.7);
    return m;
}

Drawn BeastFragment(BeastVaryings input, bool front : SV_IsFrontFace)
{
    float3 toCamera = CameraPosition.xyz - input.position;
    float distance = length(toCamera), cover;
    float3 n = normalize(input.normal) * (front ? 1 : -1);
    Here = RoomAt(input.position);
    Material m = Hide(input, n, distance, cover);
    clip(cover - 0.04);
    Drawn result = Lit(m, input.position, n, toCamera / distance, distance);
    result.color.a = cover;
    return result;
}
