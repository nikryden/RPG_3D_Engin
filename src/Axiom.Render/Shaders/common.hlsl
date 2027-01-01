// Shared by every fragment shader. SDL_GPU puts fragment textures in space2 and uniforms in space3.
// Must match FrameUniforms in Frame.cs.
cbuffer Frame : register(b0, space3)
{
    float4 CameraPosition;
    float4 SunDirection;     // where the sun is, also below the horizon
    float4 LightDirection;   // where the shadow-casting light is: sun or moon
    float4 LightColor;
    float4 Zenith;
    float4 Horizon;
    float4 Glow;
    float4 Ground;
    float4 LampPosition;     // w: 0 without a lamp, else 1 + the number of its room
    float4 LampColor;        // color times power
    float4 Air;              // fog distance (0 is none), seconds, stars, number of other lamps
    float4 Weather;          // wet ground, snow on the ground, clouds, falling rain. Each 0 to 1
    float4 ShadowTexel;      // size of one shadow texel in meters, for the 3 sun maps
    float4 Prints;           // where footprints are known: middle x and z, half the size, meters for a value of 1
    row_major float4x4 SunMaps[3];
    row_major float4x4 LampMaps[6];
    float4 Others[20];       // lamps without shadows: place and color of each. The place has the number of its room in w
    float4 Above;            // the picture from straight above: middle x and z, half its size (0 is none), height of its upper end
    float4 Rooms[8];         // houses nearby: middle x and z, sine and cosine of the turn, then half length, half width, height where the roof closes in, height of the ridge
    // The season, see Nature.cs
    float4 Plants;           // leaves on the trees, how far they turned, how fresh they are, how parched the grass is
    float4 Cold;             // degrees Celsius, thickness of ice in meters, how much it melts, white frost
    float4 Strewn;           // fallen leaves, open flowers, how dead the grass is, leaves in the air
    float4 Ripe;             // blossoms of fruit trees, their fruit
    float4 Pits[4];          // wells nearby: the middle at the height of the ground, and the radius. 0 ends the list
};

static const float AboveRange = 120; // meters from the upper to the lower end of the picture from above. As in FromAbove.cs

/// The house that the pixel is in, from 1, or 0 in the open. Lights only reach what is in the same house.
static int Here = 0;

float3 InRoom(int i, float3 p)
{
    float4 at = Rooms[i * 2];
    float2 d = p.xz - at.xy;
    return float3(d.x * at.w - d.y * at.z, p.y, d.x * at.z + d.y * at.w);
}

/// Must match Room.Holds.
int RoomAt(float3 p)
{
    for (int i = 0; i < 4; i++)
    {
        float4 size = Rooms[i * 2 + 1];
        if (size.x <= 0) break;
        float3 q = InRoom(i, p);
        if (abs(q.x) < size.x && abs(q.z) < size.y * min(1, (size.w - q.y) / (size.w - size.z))) return i + 1;
    }
    return 0;
}

/// How much of the sky's light gets through the windows to a point in a house. It is darker in the corners.
float RoomLight(float3 p, float3 n)
{
    if (Here == 0) return 1;
    float4 at = Rooms[Here * 2 - 2], size = Rooms[Here * 2 - 1];
    float3 q = InRoom(Here - 1, p);
    float2 side = abs(float2(n.x * at.w - n.z * at.z, n.x * at.z + n.z * at.w)), gap = max(size.xy - abs(q.xz) - 0.16, 0);
    float2 dark = 1 - 0.5 * exp(-gap * 2.6) * (1 - side);
    // Little finds its way out again under a roof, where light falls on slopes close by.
    return 0.60 * dark.x * dark.y * lerp(1, 1.9, smoothstep(size.z - 0.5, size.z + 0.3, q.y));
}

float3 SkyColor(float3 dir)
{
    float up = saturate(dir.y);
    float3 color = lerp(Horizon.rgb, Zenith.rgb, 1 - exp(-up * 3.5));
    // A low sun colors its side of the sky.
    float towards = saturate(dot(normalize(dir.xz + 1e-5), normalize(SunDirection.xz + 1e-5)) * 0.5 + 0.5);
    color += Glow.rgb * (0.12 + 0.88 * pow(towards, 5)) * exp(-up * 6) * 0.55;
    return color;
}

/// Clouds on a flat layer high above, drifting slowly.
float3 Clouds(float3 color, float3 dir)
{
    if (dir.y <= 0.02) return color;
    float sun = dot(dir, SunDirection.xyz);
    float3 sunColor = LightColor.rgb * step(0.999, dot(SunDirection.xyz, LightDirection.xyz) + 0.01);
    float2 at = dir.xz / (dir.y + 0.12) * 1.4 + Air.y * 0.004;
    float cover = Weather.z;
    float shape = Fbm(float3(at, Air.y * 0.006));
    float density = smoothstep(lerp(0.56, 0.10, cover), lerp(0.82, 0.42, cover), shape);
    float3 lit = Horizon.rgb * 0.95 + sunColor * (0.10 + 0.35 * pow(saturate(sun), 6)) + Glow.rgb * 0.28;
    // Thick clouds are dark below, with lighter gaps.
    lit = lerp(lit, Horizon.rgb * lerp(1.15, 0.62, Fbm(float3(at * 1.7 + 5, Air.y * 0.01))), cover * cover);
    return lerp(color, lit, density * smoothstep(0.02, 0.22, dir.y) * lerp(0.8, 0.97, cover));
}

float3 CloudySky(float3 dir) { return Clouds(SkyColor(dir), dir); }

/// Light that reaches a surface from the whole sky and the ground around it.
float3 Ambient(float3 n)
{
    float3 above = lerp(Horizon.rgb, Zenith.rgb, 0.5) + Glow.rgb * 0.11;
    return lerp(Ground.rgb, above, n.y * 0.5 + 0.5);
}

float3 ToneMap(float3 x) { return saturate(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14)); }
/// Light as it is stored until the last step (lens.hlsl): squeezed below 1, so that averages of edges look right.
float4 Finish(float3 color) { color = min(max(color, 0), 500); return float4(color / (1 + max(color.r, max(color.g, color.b))), 1); }
float3 Unfinish(float3 stored) { return stored / max(1 - max(stored.r, max(stored.g, stored.b)), 0.01); }
