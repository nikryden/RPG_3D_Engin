// People: skin, eyes, hair, cloth and leather. Pictures give the color of skin, eyes and hair; the rest is math.
Texture2D Picture : register(t3, space2);
SamplerState PictureSampler : register(s3, space2);

struct PersonVaryings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2; // where it is while standing, so patterns move along
    float4 data : TEXCOORD3;  // height above water nearby
    float4 more : TEXCOORD4;  // how red, how dark, how much of the sky reaches it
    float2 place : TEXCOORD5; // on the picture
};

Material Dress(PersonVaryings i, float3 n, float distance, float4 drawn)
{
    Material m;
    m.color = BaseColor.rgb;
    m.roughness = Look.y;
    m.metal = 0;
    m.glow = 0;
    m.soft = 0;
    m.through = 0;
    m.open = i.more.z;
    int kind = (int)Look.x;
    float3 at = i.local;
    float pixel = distance * 0.0012, close = exp(-distance / 1.8), height = 0, thirst = 0.45;
    if (kind == 7) // cloth: threads up close, faded where it rubs, dusty near the ground
    {
        float2 thread = float2(at.x + at.z * 0.7, at.y + at.z * 0.3) * 2100;
        float over = (sin(thread.x) * sin(thread.y) > 0 ? 1 : 0), threads = 0.5 + 0.5 * abs(over ? sin(thread.x) : sin(thread.y));
        float seen = close * smoothstep(1.0, 0.3, pixel * 670);
        m.color *= lerp(1, 0.62 + 0.5 * threads, seen) * lerp(0.82, 1.14, Fbm(at * 11)) * lerp(1, 0.90 + 0.2 * ValueNoise(at * float3(160, 45, 160)), exp(-distance / 6));
        m.color = lerp(m.color, float3(0.15, 0.115, 0.08), 0.20 * smoothstep(0.45, 0.02, at.y) * Fbm(at * 9));
        m.soft = 0.25;
        // Embroidery along the edges: two cords with a row of small lozenges between them. X is 1 at the edge, 0 from 7 cm on.
        [branch] if (i.more.x > 0.4)
        {
            float from = (1 - i.more.x) * 0.07, wide = max(pixel, 0.0006), along = abs(n.y) > 0.8 ? at.x + at.z : atan2(at.x, at.z) * 0.24 + (abs(at.x) > 0.24 ? at.y : 0);
            float cords = max(1 - smoothstep(0.0030, 0.0030 + wide, abs(from - 0.0045)), 1 - smoothstep(0.0020, 0.0020 + wide, abs(from - 0.0320)));
            float2 cell = float2(abs(frac(along / 0.022) - 0.5) * 0.022, abs(from - 0.0185));
            float gems = 1 - smoothstep(0.0085, 0.0085 + wide, cell.x + cell.y), heart = 1 - smoothstep(0.0030, 0.0030 + wide, cell.x + cell.y);
            float gold = saturate(max(cords, gems - heart * 0.8)), band = 1 - smoothstep(0.0345, 0.0345 + wide, from);
            float strands = 0.72 + 0.28 * sin((along + from) * 4200) * smoothstep(1.0, 0.3, pixel * 1300);
            m.color = lerp(m.color, m.color * 0.50, band);
            m.color = lerp(m.color, float3(0.52, 0.33, 0.095) * strands, gold);
            m.roughness = lerp(m.roughness, 0.42, gold);
            m.metal = 0.45 * gold;
            m.soft *= 1 - gold;
            height += gold * 0.0011 * exp(-distance / 4);
        }
        height = (Fbm(at * 55) * 0.0011 + threads * 0.00012 * seen) * exp(-distance / 5);
    }
    else if (kind == 12) // skin
    {
        m.color = drawn.rgb * BaseColor.rgb;
        // Some pictures of dark skin are redder than any skin.
        m.color.gb = max(m.color.gb, m.color.r * float2(0.37, 0.19));
        m.color = lerp(m.color, m.color * float3(1.0, 0.55, 0.52), i.more.x);
        float hairs = lerp(0.8, 0.45 + 1.1 * ValueNoise(at * float3(2300, 1100, 2300)), close);
        m.color = lerp(m.color, m.color * float3(0.30, 0.27, 0.27), saturate(i.more.y * hairs));
        float pores = ValueNoise(at * 1300) * smoothstep(0.0012, 0.0004, pixel);
        m.roughness = 0.50 + 0.14 * Fbm(at * 60);
        m.soft = 0.40;
        m.through = m.color * float3(0.22, 0.05, 0.03) * m.open; // light in thin parts such as ears
        height = dot(drawn.rgb, 0.0007) * close + pores * 0.00005;
        thirst = 0.12;
    }
    else if (kind == 13) // hair: the picture has the strands, the material the color
    {
        m.open = max(m.open, 0.45); // light comes through between the strands, also where a lock turns inwards
        // Pictures of hair on the head hold the strands in red, and in green and blue the way they run. They have a roughness of 0.6, or 0.9 when it is curly: then no glint runs along.
        bool combed = abs(Look.y - 0.75) > 0.1;
        float strands = combed ? drawn.r : dot(drawn.rgb, float3(0.3, 0.55, 0.15));
        m.color *= strands + 0.01;
        // Where the strands run in the world follows from how the picture lies on the card. Without a direction they run down.
        float2 twice = combed ? pow(max(drawn.gb, 0), 1 / 2.2) * 2 - 1 : float2(-1, 0), run;
        sincos(atan2(twice.y, twice.x) * 0.5, run.y, run.x);
        float3 px = ddx(i.position), py = ddy(i.position);
        float2 ux = ddx(i.place), uy = ddy(i.place);
        float3 way = ((px * uy.y - py * ux.y) * run.x + (py * ux.x - px * uy.x) * run.y) * (ux.x * uy.y - ux.y * uy.x > 0 ? 1 : -1);
        if (way.y > 0) way = -way; // from the root to the tip
        way -= n * dot(way, n);
        float tone = ValueNoise(at * float3(75, 9, 75));
        // Hair near the head is in the shade of the hair above it, and roots are a little darker than tips.
        m.color *= lerp(0.82, 1.12, tone) * lerp(0.72, 1, smoothstep(0.15, 0.9, m.open)) * lerp(0.90, 1.10, i.more.x);
        if (dot(way, way) > 1e-14 && Look.y < 0.85)
        {
            Strand = normalize(way);
            StrandShift = float2((strands - 0.25) * 0.55 + (tone - 0.5) * 0.20, saturate(0.15 + 3.2 * strands));
        }
        m.soft = 0.35;
        m.through = m.color * 0.45 * m.open;
        thirst = 0.4;
    }
    else if (kind == 14) // eyes
    {
        m.color = drawn.rgb * 0.85;
        m.roughness = 0.08;
        m.open *= 0.75; // mostly the ground is mirrored
        thirst = 0;
    }
    else if (kind == 1) // metal, scratched and worn
    {
        float worn = Fbm(at * 60);
        m.metal = 0.9;
        m.color *= lerp(0.55, 1.15, worn);
        m.roughness = lerp(0.55, 0.26, worn);
        thirst = 0;
    }
    else if (kind == 15) // leather
    {
        float grain = Fbm(at * 210), wear = Fbm(at * 24);
        m.color *= lerp(0.60, 1.35, wear) * lerp(0.84, 1.16, grain);
        m.color = lerp(m.color, float3(0.15, 0.115, 0.08), 0.5 * smoothstep(0.10, 0.0, at.y) * wear);
        m.roughness = lerp(0.40, 0.72, wear);
        height = grain * 0.0010 * exp(-distance / 3);
    }
    float wet = max(Weather.x * 0.8 * (Here == 0), smoothstep(0.10, 0, i.data.x));
    m.color *= 1 - thirst * wet;
    m.roughness *= lerp(1, 0.55, wet);
    StrandShift.y *= 1 + 1.2 * wet * (Here == 0);
    // Snow settles on shoulders and heads.
    float snow = (Here == 0) * Weather.y * smoothstep(0.55, 0.95, n.y + (Fbm(at * 30) - 0.5) * 0.5) * (kind == 12 || kind == 14 ? 0 : 0.75);
    m.color = lerp(m.color, float3(0.78, 0.82, 0.88), snow);
    m.normal = Bump(n, i.position, height, 0.6);
    return m;
}

Drawn PersonFragment(PersonVaryings input, bool front : SV_IsFrontFace)
{
    float4 drawn = Picture.Sample(PictureSampler, input.place);
    if ((int)Look.x == 13)
    {
        // Thin strands stay visible at a distance.
        drawn.a = saturate((drawn.a - 0.45) / max(fwidth(drawn.a), 0.55) + 0.5);
        clip(drawn.a - 0.02);
    }
    else if ((int)Look.x == 14) // the clear front of the eye is left out, so the iris behind it shows
    {
        clip(drawn.a - 0.5);
        drawn.a = 1;
    }
    else drawn.a = 1;
    float3 n = normalize(input.normal) * (front ? 1 : -1), toCamera = CameraPosition.xyz - input.position;
    float distance = length(toCamera);
    Here = RoomAt(input.position);
    Drawn result = Lit(Dress(input, n, distance, drawn), input.position, n, toCamera / distance, distance);
    result.color.a = drawn.a;
    return result;
}
