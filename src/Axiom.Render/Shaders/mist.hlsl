// Mist and spray where waterfalls land, and smoke from chimneys.
#ifdef VERTEX
cbuffer Mist : register(b1, space1)
{
    float4 Feet[32]; // where water lands: x, height, z, and how far it fell. For smoke: the top of the chimney
    float4 Ways[32]; // the direction it came from: x and z. Then 1 for smoke (Feet.w is how hot its fire is, Ways.x a number of its own), 2 for vapor over cold streams, and from 3 on breath: see WaterLayer.DrawMist
};
#endif

struct MistVaryings
{
    float4 clip : SV_Position;
    float3 uv : TEXCOORD0; // z: meters above the water it rises from
    float4 look : TEXCOORD1; // strength, 1 for a drop and -1 for smoke, a number of its own, distance
    float3 eye : TEXCOORD3; // from a puff of smoke to the camera
    float4 side : TEXCOORD2; // for smoke: where this corner is, seen from the middle of the puff in the world, and its age from 0 to 1
};

#ifdef VERTEX
MistVaryings Puff(float3 p, float size, float strength, float own, float2 corner)
{
    float distance = length(p - Eye.xyz);
    p += (normalize(RayRight.xyz) * corner.x + normalize(RayUp.xyz) * corner.y) * size;
    MistVaryings o;
    o.uv = float3(corner, 9);
    o.look = float4(strength, 0, own, distance);
    o.side = 0;
    o.eye = 0;
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}

/// Smoke of a fire, puff after puff. Hot gas rises because it is light; the cold air that it takes in makes it wide, slow
/// and part of the wind. So every puff is followed on its way, through gusts and eddies, from the chimney to where it is.
MistVaryings SmokeVertex(uint instance, float2 corner)
{
    static const int Parts = 110, Steps = 7;
    float4 top = Feet[instance / Parts], way = Ways[instance / Parts];
    float life = 15, turn = Eye.w / life + (instance % Parts) / float(Parts) + way.x, age = frac(turn), seconds = age * life, born = Eye.w - seconds;
    uint state = Scramble((uint)(way.x * 65536) * 7919u + (instance % Parts) * 104729u + (uint)(int)floor(turn) * 31u);
    float own = Roll(state), a = Roll(state) - 0.5, b = Roll(state) - 0.5, hot = top.w;
    // It does not burn evenly: now and then somebody puts a log on, and for a while there is more.
    float puffs = lerp(0.45, 1.25, smoothstep(0.25, 0.75, Noise2(float2(born * 0.45, way.x * 91)))) * lerp(0.7, 1.2, Noise2(float2(born * 0.05, way.x * 47)));
    float3 p = top.xyz + float3(a, 0, b) * 0.10, along = 0;
    float pace = seconds / Steps, wide = 0.17 + 0.07 * own;
    for (int i = 0; i < Steps; i++)
    {
        float since = (i + 0.5) * pace, mixed = 1 - exp(-since / 0.9);
        float3 air = AirAt(p, born + since);
        float rise = (0.9 + 1.3 * hot) * (0.85 + 0.3 * own) * exp(-since / 2.4) + 0.10;
        float3 eddy = Eddies(float3(p.xz - Wind.xy * (born + since) * 1.2, p.y).xzy * 0.55 + way.x * 40) * (0.10 + 0.20 * length(air.xz)) * mixed;
        along = float3(air.x * mixed, rise + air.y * mixed, air.z * mixed) + eddy;
        p += along * pace;
    }
    wide += 0.19 * pow(seconds, 0.80) * (0.8 + 0.5 * own) + 0.06 * min(length(along), 6) * (1 - exp(-seconds / 2));
    float strength = (0.10 + 0.34 * hot) * puffs * saturate(seconds * 3) * exp(-seconds / 4.5) * saturate((1 - age) * 3);
    float distance = length(p - Eye.xyz), turned = own * 6.28 + seconds * (own - 0.5) * 0.9;
    float3 right = normalize(RayRight.xyz), up = normalize(RayUp.xyz), side = right * corner.x + up * corner.y;
    MistVaryings o;
    float s, c;
    sincos(turned, s, c);
    o.uv = float3(corner.x * c - corner.y * s, corner.x * s + corner.y * c, 9);
    o.look = float4(strength * saturate(distance - 0.5), -1, own, distance);
    o.side = float4(side, age);
    o.eye = Eye.xyz - p;
    o.clip = mul(float4(p + side * wide, 1), ViewProjection);
    return o;
}

/// In freezing air water that still flows is the warmest thing around, and steams. Each place has 12 low, flat clouds.
MistVaryings VaporVertex(uint instance, float2 corner)
{
    float4 place = Feet[instance / 12];
    uint state = Scramble((uint)(int)(place.x * 16) * 73856093u ^ (uint)(int)(place.z * 16) * 19349663u ^ instance % 12);
    float life = 5 + 3 * Roll(state), turn = Eye.w / life + Roll(state), age = frac(turn);
    state = Scramble(state + (uint)floor(turn) * 31u);
    float own = Roll(state);
    float3 p = place.xyz + float3(Roll(state) - 0.5, 0, Roll(state) - 0.5) * float3(3.4, 0, 3.4);
    p.y += 0.10 + age * (0.35 + 0.55 * own);
    p.xz += Ways[instance / 12].xy * age * 0.8 + (Wind.xy * 0.05 + AirAt(place.xyz, Eye.w).xz * 0.22) * age * life * 0.5 + 0.25 * float2(sin(Eye.w * 0.5 + own * 30), cos(Eye.w * 0.4 + own * 50));
    float away = length(p - Eye.xyz);
    float size = 0.45 + 0.8 * age;
    MistVaryings o = Puff(p, size, place.w * 0.30 * saturate(age * 4) * (1 - age) * saturate(away * 0.7 - 0.6), own, corner);
    // It gets thin towards the water, or that would cut it off in a straight line.
    o.uv.z = p.y + (normalize(RayRight.xyz).y * corner.x + normalize(RayUp.xyz).y * corner.y) * size - place.y;
    return o;
}

/// Breath that can be seen: a short cloud from the mouth that slows down, rises and is gone.
MistVaryings BreathVertex(uint instance, float2 corner)
{
    float4 mouth = Feet[instance / 10], way = Ways[instance / 10];
    float period = (way.z - 3) * 10, k = (instance % 10) / 10.0, turn = Eye.w / period + mouth.w - k * 0.22, seconds = frac(turn) * period, life = 1.7, age = seconds / life;
    // By the owner and not by the place in the list, which changes when somebody else goes indoors.
    uint state = Scramble((instance % 10 + (uint)(mouth.w * 65536) * 10) * 7919u + (uint)(int)floor(turn) * 31u);
    float own = Roll(state), a = Roll(state) - 0.5, b = Roll(state) - 0.5, far = 0.34 * (1 - exp(-seconds * 3.2));
    float3 p = mouth.xyz + float3(way.x, 0, way.y) * far * (1 - 0.4 * k);
    // Whoever walks leaves it behind.
    p -= float3(way.x, 0, way.y) * way.w * seconds;
    p.y += -0.02 * saturate(seconds * 4) + 0.10 * age * age;
    p += float3(a, b, a * b * 4) * 0.10 * age;
    p.xz += AirAt(mouth.xyz, Eye.w).xz * 0.10 * seconds * age;
    float away = length(p - Eye.xyz), cold = smoothstep(5, -4, Cold.x);
    MistVaryings o = Puff(p, 0.018 + 0.11 * sqrt(saturate(age)), age < 1 ? cold * 0.30 * saturate(age * 9) * pow(1 - age, 1.6) * smoothstep(26, 16, away) * saturate(away * 2 - 0.4) : 0, own, corner);
    o.look.y = -0.25; // small, so it may come close to a face
    return o;
}

/// Every fall has 40 of these: puffs that rise and spread, and drops that jump up and fall back. Each lives shortly
/// and then starts again somewhere else.
MistVaryings MistVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    static const float2 Corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };
    if (Ways[0].z > 2.5) return BreathVertex(instance, Corners[id]);
    if (Ways[0].z > 1.5) return VaporVertex(instance, Corners[id]);
    if (Ways[0].z > 0.5) return SmokeVertex(instance, Corners[id]);
    float4 foot = Feet[instance / 40];
    float2 way = Ways[instance / 40].xy, side = float2(-way.y, way.x);
    uint state = Scramble(instance * 7919u + 13u);
    bool drop = instance % 40 >= 14;
    float high = min(foot.w, 14), life = drop ? 0.55 + 0.06 * high : 2.4 + 1.6 * Roll(state);
    float turn = Eye.w / life + Roll(state), age = frac(turn);
    state = Scramble(state + (uint)floor(turn) * 31u);

    float a = Roll(state) - 0.5, b = Roll(state), c = Roll(state), own = Roll(state);
    float3 p = foot.xyz + float3(side.x, 0, side.y) * a * 1.3 + float3(way.x, 0, way.y) * (0.6 * sqrt(foot.w) - 0.4 + 0.7 * c); // where the curtain lands
    float size, strength;
    if (drop)
    {
        float t = age * life;
        float3 speed = float3(way.x, 0, way.y) * (0.2 + 1.3 * b) + float3(side.x, 0, side.y) * a * 2.2;
        speed.y = (1.1 + 0.32 * high) * (0.35 + 0.65 * c);
        p += speed * t;
        p.y -= 4.9 * t * t;
        size = 0.008 + 0.014 * own * own;
        strength = 0.6 * step(foot.y - 0.05, p.y) * saturate((1 - age) * 5);
    }
    else
    {
        p += float3(way.x, 0, way.y) * age * (0.3 + 0.35 * high) * b;
        p.y += 0.1 + age * (0.25 + 0.30 * high) * (0.4 + 0.6 * c);
        p.xz += Wind.xy * Wind.z * age * age * 2.5;
        size = lerp(0.25, 0.7 + 0.20 * high, sqrt(age));
        strength = 0.62 * saturate(high / 3) * saturate(age * 6) * (1 - age) * (1 - age * 0.4);
    }

    float distance = length(p - Eye.xyz);
    if (drop) size = max(size, distance * 0.0009);
    float2 corner = Corners[id];
    p += (normalize(RayRight.xyz) * corner.x + normalize(RayUp.xyz) * corner.y) * size;
    MistVaryings o;
    o.uv = float3(corner, 9);
    o.look = float4(strength * saturate(distance - 0.5) * (1 - smoothstep(drop ? 25 : 90, drop ? 35 : 120, distance)), drop, own, distance);
    o.side = 0;
    o.eye = 0;
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}
#else

Texture2D Nearness : register(t3, space2); // 1 / distance from the camera
SamplerState NearnessSampler : register(s3, space2);

float4 MistFragment(MistVaryings input) : SV_Target0
{
    float r = length(input.uv.xy), soft = saturate(1 - r);
    [branch] if (input.look.y < 0.5)
    {
        // Ragged, and fading where it touches something, so no edges show.
        soft *= soft * (3 - 2 * soft) * smoothstep(0.15, input.look.y < -0.5 ? 0.55 : 0.75, Fbm2(input.uv.xy * 1.3 + input.look.z * 90));
        soft *= smoothstep(0.02, 0.45, input.uv.z);
        uint2 size;
        Nearness.GetDimensions(size.x, size.y);
        float behind = 1 / max(Nearness.SampleLevel(NearnessSampler, input.clip.xy / size, 0).r, 1e-5);
        soft *= saturate((behind - input.look.w) / (input.look.y < -0.1 && input.look.y > -0.5 ? 0.08 : 0.6));
    }
    float3 light = Ambient(float3(0, 1, 0)) * 0.95 + LightColor.rgb * (0.05 + 0.12 * saturate(LightDirection.y));
    [branch] if (input.look.y < -0.5)
    {
        // A puff is round: the side to the sun is bright, and the other one dark. Thin smoke before the sun glows.
        float3 eye = normalize(input.eye);
        float3 n = normalize(input.side.xyz + eye * sqrt(saturate(1 - r * r)) + 1e-4);
        float sun = saturate(dot(n, LightDirection.xyz) * 0.6 + 0.4), through = pow(saturate(dot(-eye, LightDirection.xyz)), 6);
        light = Ambient(n * float3(0.6, 1, 0.6)) * 1.05 + LightColor.rgb * (0.16 * sun + 0.30 * through * (1 - soft));
        light *= lerp(float3(0.78, 0.81, 0.88), float3(0.95, 0.95, 0.97), smoothstep(0, 0.35, input.side.w));
    }
    return float4(Finish(light).rgb, saturate(soft * input.look.x * 1.6));
}
#endif
