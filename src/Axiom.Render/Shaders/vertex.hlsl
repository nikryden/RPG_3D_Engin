// Vertex shaders. SDL_GPU puts vertex storage buffers in space0 and uniforms in space1.
static const float AboveRange = 120; // as in common.hlsl

cbuffer View : register(b0, space1)
{
    row_major float4x4 ViewProjection;
    float4 RayRight, RayUp, RayForward; // for the sky
    float4 Eye;                         // the player's camera; w is seconds
    float4 Wind;                        // direction x and z, strength
    float4 Falling;                     // rain, snowfall, snow on the ground
    float4 Above;                       // the picture from straight above, see common.hlsl
    float4 Plants, Cold, Strewn, Ripe;        // the season, see common.hlsl
    uint FirstInstance;
    float Give;                         // how far plants give way to people. Below 0 only twigs do
    float Fur;                          // of animals, in meters
    float Sheds;                        // 1 for leaves that fall in autumn, 2 for flowers, 3 for blossoms, 4 for fruit
};

/// People who walk here, and where they were a moment ago. Must match PushUniforms in Pushes.cs.
cbuffer Push : register(b1, space1)
{
    float4 Spots[32]; // the place of the feet, and how wide the body is. 0 ends the list
    float4 Moves[32]; // the way they went: x and z, then how strongly plants still lean, and the speed
};

struct Placement { row_major float4x4 world; }; // world[0].w: the level of water nearby, or 0
StructuredBuffer<Placement> Placements : register(t0, space0);

struct Varyings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0; // in the world
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2;    // in the model, so patterns move along with it
    float4 data : TEXCOORD3;     // ground: earth, rock, sand, meadow. Plants: shade, sway, phase, tint. Grass: color, height
    float4 more : TEXCOORD4;     // ground: mud, water nearby, cobble, field. Plants and grass: along, across, swing, flutter
};

/// How hard the wind blows at a place: gusts travel over the land. Must match Airflow.cs, as the next two.
float GustAt(float2 xz, float time)
{
    float2 travel = xz - Wind.xy * time * 7;
    return Wind.z * (0.35 + 1.0 * Noise2(travel * 0.055) * Noise2(travel * 0.19 + 5) * 2);
}
float Gust(float2 xz) { return GustAt(xz, Eye.w); }

/// Where it blows to. It swings to both sides of its usual direction.
float2 WayAt(float2 xz, float time)
{
    float2 travel = xz - Wind.xy * time * 7;
    float s, c;
    sincos((Noise2(travel * 0.021 + 40) - 0.5) * 1.7 + (Noise2(travel * 0.13 + 9) - 0.5) * 1.0, s, c);
    return float2(Wind.x * c - Wind.y * s, Wind.x * s + Wind.y * c);
}

/// The wind in meters per second.
float3 AirAt(float3 p, float time)
{
    float2 way = WayAt(p.xz, time), travel = p.xz - Wind.xy * time * 7;
    float gust = GustAt(p.xz, time), lift = (ValueNoise(float3(travel.x * 0.25, p.y * 0.3 + time * 0.4, travel.y * 0.25)) - 0.5) * gust * 0.5;
    return float3(way.x * gust, lift, way.y * gust) * 6;
}

/// Eddies: a flow that turns and never piles up anywhere, because it is the curl of a noise. About 1 in size.
float3 Eddies(float3 p)
{
    static const float e = 0.12;
    float3 here = float3(ValueNoise(p), ValueNoise(p + 31.4), ValueNoise(p + 67.7));
    float3 x = float3(ValueNoise(p + float3(e, 0, 0)), ValueNoise(p + 31.4 + float3(e, 0, 0)), ValueNoise(p + 67.7 + float3(e, 0, 0))) - here;
    float3 y = float3(ValueNoise(p + float3(0, e, 0)), ValueNoise(p + 31.4 + float3(0, e, 0)), ValueNoise(p + 67.7 + float3(0, e, 0))) - here;
    float3 z = float3(ValueNoise(p + float3(0, 0, e)), ValueNoise(p + 31.4 + float3(0, 0, e)), ValueNoise(p + 67.7 + float3(0, 0, e))) - here;
    return float3(y.z - z.y, z.x - x.z, x.y - y.x) / e;
}

/// Bends a plant: the whole tree sways slowly, its branches swing faster, and leaves flutter.
float3 Blow(float3 p, float3 foot, float4 data, float4 more, float scale)
{
    float time = Eye.w, gust = Gust(foot.xz), own = Hash(floor(foot * 3)) * 6.28;
    float sway = data.y * (0.30 + 0.22 * sin(time * 1.1 + own)) * gust * 0.55;
    float swing = more.z * (0.45 + 0.75 * sin(time * (1.9 + data.z * 1.4) + data.z * 40 + own)) * gust * 0.55;
    float2 way = WayAt(foot.xz, time);
    float3 move = float3(way.x, 0, way.y) * (sway + swing);
    move.y -= (sway * 0.12 + more.z * 0.30 * sin(time * 2.3 + data.z * 50) * gust * 0.5);
    move += float3(sin(time * 7 + data.w * 90), sin(time * 9 + data.w * 70), cos(time * 8 + data.w * 50)) * more.w * min(gust, 1.2) * 0.012;
    return p + move * scale;
}

/// Plants make way for a body: what is where it stands moves out around it. Stems hold at the root, so they bend.
float3 Yield(float3 p, float root, float give)
{
    float2 sum = 0;
    float weights = 1e-5, shake = 0;
    for (int i = 0; i < 32 && Spots[i].w > 0; i++)
    {
        float2 away = p.xz - Spots[i].xz;
        float wide = Spots[i].w, reach = wide * 2.7, far = length(away), high = p.y - Spots[i].y;
        if (far > reach || high < -0.6 || high > 2.1) continue;
        // The nearer, the further it has to go. At the reach nothing moves.
        float gap = wide * (1 - far / reach) * saturate((2.1 - high) * 3);
        float2 push = normalize(away + Moves[i].xy * wide * 0.9 + 1e-4) * gap * Moves[i].z;
        float weight = dot(push, push) + 1e-6;
        sum += push * weight;
        weights += weight;
        shake = max(shake, gap / wide * Moves[i].w);
    }
    float bend = pow(saturate((p.y - root) / 0.60), 1.35) * give;
    float2 push = sum / weights * bend;
    push += float2(sin(Eye.w * 19 + p.y * 9 + p.x * 23), cos(Eye.w * 17 + p.y * 11 + p.z * 21)) * 0.010 * min(shake, 2) * bend;
    p.xz += push;
    p.y -= min(dot(push, push) * 1.3, max(p.y - root, 0) * 0.75);
    return p;
}

/// Dough below two hands: it is turned, its far side is pulled up and over, and the hands press it flat. Must match Kneading.cs.
float3 Knead(float3 p, float press, float turn, float fold)
{
    float s, c;
    sincos(turn, s, c);
    p.xz = float2(p.x * c + p.z * s, p.z * c - p.x * s);
    float out_ = p.z + 0.03;
    if (out_ > 0)
    {
        // The far side rolls up around a line across the dough, more the further out it is.
        float roll = fold * 2.7 * smoothstep(0, 0.13, out_), high = p.y - 0.045;
        sincos(roll, s, c);
        p.yz = float2(0.045 + high * c + out_ * s, -0.03 + out_ * c - high * s);
    }
    float2 hand = float2((abs(p.x) - 0.060) / 0.052, (p.z - 0.075) / 0.065);
    float dent = exp(-dot(hand, hand)) * smoothstep(0.35, 1, press);
    p.y *= (1 - 0.42 * press) * (1 - 0.50 * dent);
    p.x *= 1 + 0.17 * press;
    p.z += press * (0.16 * p.z + 0.035 * smoothstep(-0.10, 0.12, p.z));
    p.y = max(p.y, 0.001);
    return p;
}

/// Where a point of a thing is in the world. Only dough has something in the last column.
float3 Placed(float3 position, float4x4 world, inout float3 normal)
{
    if (world[1].w > 0)
    {
        float press = world[1].w - 1, turn = world[2].w, fold = world[3].w;
        float3 side = normalize(cross(normal, abs(normal.y) < 0.8 ? float3(0, 1, 0) : float3(1, 0, 0))), up = cross(side, normal);
        float3 there = Knead(position, press, turn, fold);
        normal = normalize(cross(Knead(position + up * 0.004, press, turn, fold) - there, Knead(position + side * 0.004, press, turn, fold) - there) + 1e-9);
        position = there;
    }
    normal = mul(normal, (float3x3)world);
    return mul(float4(position, 1), world).xyz;
}

Varyings SurfaceVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3, uint instance : SV_InstanceID)
{
    float4x4 world = Placements[FirstInstance + instance].world;
    Varyings o;
    o.position = Placed(position, world, normal);
    o.normal = normal;
    o.local = position;
    o.data = world[1].w < 0 ? float4(-world[1].w - 1, data.yzw) : data; // some things have a number of their own
    o.more = world[0].w == 0 || data.x + data.y > 0 ? more : float4(1, o.position.y - world[0].w, 0, 0); // stones: near water, height above it
    o.clip = mul(float4(o.position, 1), ViewProjection);
    return o;
}

Varyings PlantVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3, uint instance : SV_InstanceID)
{
    Varyings o = SurfaceVertex(position, normal, data, more, instance);
    float4x4 world = Placements[FirstInstance + instance].world;
    o.position = Blow(o.position, world[3].xyz, data, more, length(world[0].xyz));
    if (Give != 0) o.position = Yield(o.position, world[3].y, Give > 0 ? Give : saturate(more.z * 9));
    o.clip = mul(float4(o.position, 1), ViewProjection);
    if (Sheds > 0)
    {
        // Every tree has its own time, and so has every leaf on it. What fell is not there any more.
        float tree = Hash(floor(world[3].xyz * 7) + 0.5), leaf = frac(data.w * 41.3 + data.z * 17.7), left = Sheds > 3.5 ? Ripe.y : Sheds > 2.5 ? Ripe.x : Sheds > 1.5 ? Strewn.y : Plants.x;
        left = saturate(left + (tree - 0.5) * 1.6 * left * (1 - left));
        if (leaf >= left) o.clip = asfloat(0x7fc00000);
        o.more.z = tree;
        o.more.w = left;
    }
    // Leaves right in front of the camera would hide everything. A point that is not a number removes its triangles.
    if (length(o.position - Eye.xyz) < 1.1) o.clip = asfloat(0x7fc00000);
    return o;
}

struct PersonVaryings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2;
    float4 data : TEXCOORD3;  // height above water nearby
    float4 more : TEXCOORD4;  // how red, how dark, how much of the sky reaches it
    float2 place : TEXCOORD5; // on the picture
};

/// People bend: every point follows up to three joints. The pose lies in the same buffer, from world[1].w on.
/// How many joints people have. Must match Skeleton.Count. After them comes how the hair swings.
static const uint Joints = 48;

PersonVaryings PersonVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3, float2 place : TEXCOORD4, uint instance : SV_InstanceID)
{
    float4x4 world = Placements[FirstInstance + instance].world;
    uint first = (uint)(world[1].w + 0.5);
    uint3 joints = (uint3)(data.xyz * 255 + 0.5);
    float4x4 pose = Placements[first + joints.x].world * (1 - data.w - more.x) + Placements[first + joints.y].world * data.w + Placements[first + joints.z].world * more.x;
    PersonVaryings o;
    float3 at = mul(float4(position, 1), pose).xyz;
    if (Fur > 0 && more.y > 0)
    {
        // Hair: more.y is how loose it is. It swings as a whole, and single locks a little on their own.
        float3 swing = Placements[first + Joints].world[0].xyz;
        float lock = frac(sin(floor(atan2(position.x, position.z) * 5) * 12.9898) * 43758.5), loose = more.y * more.y * (0.75 + 0.5 * lock);
        float3 off = swing * loose;
        // Never into the neck.
        if (at.z < 0.02 && off.z > 0) off.z *= 0.2;
        off += float3(sin(Eye.w * 2.3 + lock * 9 + position.y * 9), 0, cos(Eye.w * 1.9 + lock * 7)) * loose * (0.002 + 0.10 * dot(swing, swing) * 4);
        // It does not get longer.
        off.y += dot(off.xz, off.xz) * 1.8;
        at += off;
    }
    o.position = mul(float4(at, 1), world).xyz;
    o.normal = mul(mul(normal, (float3x3)pose), (float3x3)world);
    o.local = position;
    o.data = float4(world[0].w == 0 ? 10 : o.position.y - world[0].w, 0, 0, 0);
    o.more = float4(more.yzw, 0);
    o.place = place;
    o.clip = mul(float4(o.position, 1), ViewProjection);
    if (Fur > 0)
    {
        // Hair lies on the head, never in it: it counts as 5 mm nearer, so that no skin comes through.
        float4 nearer = mul(float4(o.position + normalize(Eye.xyz - o.position) * 0.005, 1), ViewProjection);
        o.clip.z = nearer.z / nearer.w * o.clip.w;
    }
    return o;
}

float4 PersonShadowVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3, float2 place : TEXCOORD4, uint instance : SV_InstanceID) : SV_Position
{
    return PersonVertex(position, normal, data, more, place, instance).clip;
}

struct BeastVaryings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2;                // where it was made, without its fur, so that patterns and hairs move along
    float4 data : TEXCOORD3;                 // height above water nearby, which layer of the fur, how long it is here, height above the feet
    nointerpolation float4 more : TEXCOORD4; // coat, a number of its own
};

/// Animals: every point follows up to three bones. Layers of fur lie around the skin, combed back and down.
BeastVaryings BeastVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3, uint instance : SV_InstanceID)
{
    float4x4 world = Placements[FirstInstance + instance].world;
    uint first = (uint)(world[1].w + 0.5);
    uint3 bones = (uint3)(data.xyz * 255 + 0.5);
    float4x4 pose = Placements[first + bones.x].world * (1 - data.w - more.x) + Placements[first + bones.y].world * data.w + Placements[first + bones.z].world * more.x;
    float layer = world[2].w, fur = more.y * 2;
    BeastVaryings o;
    o.local = position;
    if (layer > 0)
    {
        float3 comb = float3(0, -0.45, -0.9);
        comb -= normal * dot(comb, normal);
        position += (normal * layer * (1 - 0.35 * layer) + comb * layer * layer * 0.75) * Fur * fur;
    }
    o.position = mul(float4(mul(float4(position, 1), pose).xyz, 1), world).xyz;
    o.normal = mul(mul(normal, (float3x3)pose), (float3x3)world);
    o.data = float4(world[0].w == 0 ? 10 : o.position.y - world[0].w, layer, fur, o.position.y - world[3].y);
    o.more = float4(floor(world[3].w), frac(world[3].w), 0, 0);
    o.clip = mul(float4(o.position, 1), ViewProjection);
    if (layer > 0 && Fur * fur < 0.0005) o.clip = asfloat(0x7fc00000); // eyes, noses and paws have no fur
    return o;
}

float4 BeastShadowVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3, uint instance : SV_InstanceID) : SV_Position
{
    return BeastVertex(position, normal, data, more, instance).clip;
}

float4 ShadowVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, uint instance : SV_InstanceID) : SV_Position
{
    return mul(float4(Placed(position, Placements[FirstInstance + instance].world, normal), 1), ViewProjection);
}

float4 PlantShadowVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 data : TEXCOORD2, float4 more : TEXCOORD3, uint instance : SV_InstanceID) : SV_Position
{
    return PlantVertex(position, normal, data, more, instance).clip;
}

struct SkyVaryings { float4 clip : SV_Position; float3 ray : TEXCOORD0; };

SkyVaryings SkyVertex(uint id : SV_VertexID)
{
    float2 corner = float2(id == 1 ? 3 : -1, id == 2 ? 3 : -1); // one triangle that covers the screen
    SkyVaryings o;
    o.clip = float4(corner, 1, 1);
    o.ray = RayForward.xyz + corner.x * RayRight.xyz + corner.y * RayUp.xyz;
    return o;
}
