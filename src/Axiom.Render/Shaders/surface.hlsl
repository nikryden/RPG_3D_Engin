// Materials made from math, lit by the sky, one sun or moon, and one lamp.
struct Varyings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2;
    float4 data : TEXCOORD3;
    float4 more : TEXCOORD4;
};

/// Tilts a normal along a height field in meters, from how it changes between neighboring pixels.
float3 Bump(float3 n, float3 p, float height, float steepest)
{
    float3 px = ddx(p), py = ddy(p), a = cross(py, n), b = cross(n, px);
    float size = dot(px, a);
    float3 slope = sign(size) * (ddx(height) * a + ddy(height) * b);
    slope /= max(abs(size), 1e-12);
    // Where two layers meet, the height jumps. Without a limit that would look like a bright jagged line.
    return normalize(n - slope * min(1, steepest / max(length(slope), 1e-6)));
}

/// Mixes the layers of the ground. Strengths come from steepness and hand-made paint.
void MixGround(inout Material m, inout float height, inout float3 tilt, out float water, float3 p, float3 n, float distance, float pixel, float4 paint, float4 more, float3 v)
{
    float2 xz = p.xz;
    float mud = more.x, shore = more.y, cobble = more.z, field = more.w;
    float3 natural = NaturalGround(1 - n.y, xz);
    float total = dot(paint, 1) + mud + cobble + field, cover = total > 0 ? PaintCover(total, xz) : 0;
    float grass = natural.x * (1 - cover), earth = natural.y * (1 - cover), rock = natural.z * (1 - cover), sand = 0;
    if (cover > 0)
    {
        float share = cover / total;
        grass += paint.w * share; earth += paint.x * share; rock += paint.y * share; sand = paint.z * share; mud *= share; cobble *= share; field *= share;
    }
    else mud = cobble = field = 0;

    // Nothing loose stays on a wall.
    float hold = smoothstep(0.52, 0.70, n.y + (Noise2(xz * 1.3) - 0.5) * 0.12);
    grass *= hold; earth *= hold; sand *= hold; mud *= hold; cobble *= hold; field *= hold;
    rock = 1 - grass - earth - sand - mud - cobble - field;

    // Below the blades it is dark. Where they end, the ground takes over their color.
    float blades = 1 - smoothstep(16, 52, distance);
    float detail = exp(-distance / 22), thatch = Fbm2(xz * 13);
    Layer layers[7];
    layers[0].color = GrassTint(xz, smoothstep(0.02, 0.4, shore)) * lerp(1.12 * (0.55 + 0.45 * Fbm2(xz * 1.7) + 0.45 * Fbm2(xz * 0.17 + 33)), 0.72 * (0.5 + thatch), blades);
    layers[0].color = lerp(layers[0].color, float3(0.10, 0.075, 0.04), smoothstep(0.55, 0.75, thatch) * 0.5 * blades);
    layers[0].color = lerp(layers[0].color, dot(layers[0].color, float3(0.3, 0.55, 0.15)) * float3(1.15, 1.1, 0.7), 0.35 * (1 - blades));
    layers[0].height = 0.035 * thatch + 0.02;
    layers[0].roughness = 0.95;
    layers[0].tilt = 0;
    layers[1] = layers[2] = layers[3] = layers[4] = layers[5] = layers[6] = layers[0];
    [branch] if (earth > 0.01) 
    {
        // Gravel along water, and in patches elsewhere.
        float gravel = max(smoothstep(0.02, 0.35, shore + (Noise2(xz * 0.9) - 0.5) * 0.3) * lerp(0.30, 0.97, smoothstep(0.34, 0.56, Fbm2(xz * 0.45 + 70))), smoothstep(0.52, 0.72, Fbm2(xz * 0.33 + 44)) * 0.8);
        layers[1] = Earthy(xz, detail, gravel, pixel + 1 - smoothstep(0.62, 0.80, n.y)); // seen from above, so not on steep slopes
    }
    float3 rockTilt = 0;
    [branch] if (rock > 0.01)
    {
        // Loose stones and dirt gather on flat rock.
        Stone stone = NaturalStone(p, n, float3(0.215, 0.205, 0.185), 1, pixel);
        float damp = Weather.x * 0.5, moss = Moss(p, Tilt(n, stone.tilt * 0.6), damp, stone.hollow);
        layers[2].color = lerp(stone.color, MossColor(p, detail), moss);
        layers[2].height = stone.height * 0.5;
        layers[2].roughness = lerp(0.82, 0.95, moss);
        rockTilt = stone.tilt * lerp(1, 0.45, moss);
        layers[2].tilt = 0;
        Layer loose = Earthy(xz + 50, detail, 0.75, pixel);
        float gather = smoothstep(0.80, 0.97, n.y) * smoothstep(0.42, 0.62, Fbm2(xz * 0.8 + 20));
        layers[2].color = lerp(layers[2].color, loose.color * 1.2, gather);
        layers[2].height = lerp(layers[2].height, loose.height, gather);
        rockTilt = lerp(rockTilt, loose.tilt, gather);
    }
    [branch] if (sand > 0.01) layers[3] = Sandy(xz, detail, shore, pixel);
    [branch] if (mud > 0.01) layers[4] = Muddy(xz, detail);
    [branch] if (cobble > 0.01) layers[5] = Cobbled(xz, detail, pixel);
    float crest = 0;
    [branch] if (field > 0.01) layers[6] = Ploughed(xz, v, detail, pixel, crest);

    float weights[7] = { grass, earth, rock, sand, mud, cobble, field };
    float top = 0;
    for (int i = 0; i < 7; i++) if (weights[i] > 0.01) top = max(top, weights[i] + layers[i].height * 5);
    float sum = 0;
    m.color = 0; m.roughness = 0;
    for (int k = 0; k < 7; k++)
    {
        float w = weights[k] > 0.01 ? max(weights[k] + layers[k].height * 5 - top + 0.22, 0) : 0;
        m.color += layers[k].color * w; height += k == 2 || k == 1 || k == 5 ? 0 : layers[k].height * w; m.roughness += layers[k].roughness * w;
        tilt += (k == 2 ? rockTilt : layers[k].tilt) * w;
        sum += w;
    }
    m.color /= sum; height /= sum; tilt /= sum; m.roughness /= sum;
    m.open = lerp(1, 0.78, grass * blades);
    // Footprints: deep in what is soft, hardly any on hard earth. Fresh soil from below is darker.
    [branch] if (Prints.w > 0)
    {
        float4 print = Print(xz, distance);
        float takes = saturate(max(sand + mud + field + earth * 0.8, Weather.y * 1.5));
        tilt += float3(print.y, 0, print.z) * takes;
        float deep = saturate(-print.x / 0.035) * takes;
        m.color *= 1 - deep * (0.10 + 0.16 * sand);
        m.open *= (1 - 0.25 * deep) * (1 - 0.55 * print.w * takes);
    }
    // Along water moss covers what is damp and not washed over, and between it the soil is dark and muddy.
    [branch] if (shore > 0.02)
    {
        float over = 1 - shore * 2.008, loose = saturate(earth + rock * 0.6 + sand * 0.25);
        float damp = smoothstep(0.62, 0.20, over + (Fbm2(xz * 1.3 + 3) - 0.5) * 0.5);
        float moss = damp * smoothstep(0.03, 0.12, over) * smoothstep(0.50, 0.62, Fbm2(xz * 0.8 + 90) + (Fbm2(xz * 5) - 0.5) * 0.35) * loose;
        m.color *= lerp(1, float3(0.70, 0.66, 0.60), damp * (1 - grass) * 0.75);
        m.color = lerp(m.color, MossColor(p, detail) * 0.9, moss * 0.9);
        m.roughness = lerp(m.roughness, 0.95, moss);
        tilt *= 1 - 0.6 * moss;
    }
    height -= 0.066 * mud; // zero where the pools in it begin, so they have no steep rim
    water = Puddle(xz, n.y, Weather.x * (1 - 0.65 * grass) * (1 - 0.8 * sand), mud, detail);
    water *= lerp(1, smoothstep(0.45, 0.15, crest), saturate(field * 2)); // on a field it stands in the furrows
}

Material Evaluate(float3 p, float3 local, float3 n, float3 v, float distance, float4 data, float4 more)
{
    Here = RoomAt(p);
    float4 weather = Here > 0 ? 0 : Weather; // it does not rain in
    // Neither does it below the roof of a porch.
    float free = 1;
    [branch] if (weather.x + weather.y > 0) free = Open(p + n * 0.05, 0.25, 0.16);
    weather *= free;
    Material m;
    m.color = BaseColor.rgb;
    m.roughness = Look.y;
    m.metal = 0;
    m.glow = 0;
    m.soft = 0;
    m.normal = n;
    m.through = 0;
    m.open = 1;
    float3 tilt = 0; // the slope of rock, exact instead of from neighboring pixels
    float pixel = distance * 0.0012 / max(dot(n, v), 0.25);
    float height = 0, water = 0, thirst = 0.45; // thirst: how much darker it gets when wet
    float3 q = local * Look.z;
    int kind = (int)Look.x;
    // The ground is open above a well, and the light fades on its way down the shaft.
    float deep = 0;
    int shaft = -1;
    for (int i = 0; i < 4 && Pits[i].w > 0; i++)
        if (length(p.xz - Pits[i].xz) < Pits[i].w + 0.12) { shaft = i; deep = max(Pits[i].y + 0.55 - p.y, 0); }
    if (shaft >= 0 && (kind == 5 || kind == 10 || kind == 11) && length(p.xz - Pits[shaft].xz) < Pits[shaft].w + 0.05) discard;
    if (Here > 0 && (kind == 8 || kind == 11 || kind == 9 && Look.w != LeafStraw && Look.w != LeafLance)) discard; // branches of a tree close to a house stay outside, but herbs hang there to dry
    // Houses and furniture are turned; their patterns need the side of the model, not that of the world.
    float3 side = cross(ddx(local), ddy(local));
    side /= max(length(side), 1e-12);
    if (kind == 1) // metal: uneven polish with darker patches
    {
        float worn = Fbm(q);
        m.metal = 1;
        m.color *= lerp(0.65, 1.15, worn);
        m.roughness = saturate(m.roughness + (worn - 0.5) * 0.35);
    }
    else if (kind == 2) Timber(m, height, thirst, local, n, side, data, more.x, pixel);
    else if (kind == 23) Logged(m, height, thirst, local, side, data, (more.yz - 0.5) * 2.5, pixel);
    else if (kind == 3) Masonry(m, height, local, n, data, more.x, pixel);
    else if (kind == 22 && abs(abs(side.y) - 0.57) < 0.27) Tiled(m, height, local, side, pixel);
    else if (kind == 22) Bricked(m, height, local, side, pixel);
    else if (kind == 21) Floored(m, height, tilt, local, side, pixel);
    else if (kind == 4) // lit glass: brightest where we look past it at the lamp
    {
        float3 toLamp = LampPosition.xyz - p;
        float3 past = toLamp - dot(toLamp, v) * v;
        float core = exp(-dot(past, past) * 900);
        float streaks = lerp(0.75, 1.1, Fbm(q * float3(2, 0.4, 2)));
        m.glow = lerp(m.color, float3(1, 0.86, 0.6), core * 0.7) * Look.w * streaks * (0.35 + 1.6 * core);
        m.color *= 0.25;
    }
    else if (kind == 5)
    {
        MixGround(m, height, tilt, water, p, n, distance, pixel, data, more, v);
        thirst = 0.5;
    }
    else if (kind == 6) // leaves: clumps of lighter and darker green that let light through
    {
        float clump = Fbm(q * 2.2);
        m.color *= lerp(0.40, 1.5, clump) * lerp(0.7, 1.3, ValueNoise(q * 11));
        m.soft = 0.55;
        height = clump * 0.05;
    }
    else if (kind == 7) // cloth: a fine weave with soft folds
    {
        float weave = lerp(0.5, ValueNoise(q * float3(9, 2, 9)), exp(-distance / 5));
        m.color *= lerp(0.75, 1.15, Fbm(q * 0.25)) * (0.8 + 0.4 * weave);
        m.soft = 0.2;
    }
    else if (kind == 15) Tanned(m, height, local, pixel);
    else if (kind == 31 && (side.y > 0.97 || side.y < 0.02)) Timber(m, height, thirst, local, n, side, data, more.x, pixel); // below the eaves and at the gables
    else if (kind == 31) Shingled(m, height, local, side, pixel);
    else if (kind == 32) Baked(m, height, local, side, pixel);
    else if (kind == 33) Fleshy(m, height, local, n, pixel);
    else if (kind == 34) Fruity(m, height, local, n, pixel);
    else if (kind == 35) Creamy(m, height, local, side, pixel);
    else if (kind == 36) Woolen(m, height, local, n, v, pixel);
    else if (kind == 37) Flagged(m, height, data.xy, pixel);
    else if (kind == 38) Welled(m, tilt, p, v, shaft);
    else if (kind == 16) Thatched(m, height, thirst, local, side, distance);
    else if (kind == 8) // bark: deep cracks along the trunk, or dark dashes across it when it is pale
    {
        float pale = smoothstep(0.35, 0.5, dot(BaseColor.rgb, 1.0 / 3));
        float2 around = normalize(local.xz + 1e-4) * 0.35;
        float3 b = float3(around.x + local.x * 0.4, local.y, around.y + local.z * 0.4) * Look.z;
        float ridge = abs(Fbm(b * float3(7, 1.3, 7)) - 0.5) * 2, fine = Fbm(b * float3(22, 6, 22));
        float crack = smoothstep(0.02, 0.32, ridge);
        float3 rough = m.color * lerp(0.35, 1.1, crack) * (0.65 + 0.7 * fine);
        float dash = smoothstep(0.64, 0.72, ValueNoise(b * float3(2.6, 17, 2.6))) + smoothstep(0.66, 0.74, Fbm(b * float3(2, 1.6, 2) + 3)) * smoothstep(3, 0, local.y);
        float3 smoothBark = m.color * lerp(0.82, 1.05, fine) * lerp(1, 0.13, saturate(dash));
        m.color = lerp(rough, smoothBark, pale);
        // Moss climbs up the shaded side of the foot.
        float moss = smoothstep(0.45, 0.75, Fbm(p * 2.6) + n.z * -0.18 + 0.25 - local.y * 0.28) * (1 - pale * 0.6);
        m.color = lerp(m.color, float3(0.075, 0.105, 0.022) * (0.6 + fine), moss * 0.85);
        height = (crack * 0.018 + fine * 0.004) * (1 - pale * 0.85);
        m.open = 1 - data.x * 0.85;
        thirst = 0.55;
    }
    else if (kind == 9 && Look.w == LeafStraw) Straws(m, local, data, more, distance);
    else if (kind == 9) // leaves and needles that grew: lit from both sides
    {
        float hue = data.w;
        m.color *= lerp(0.70, 1.32, frac(hue * 7.3)) * lerp(float3(0.92, 1.02, 0.95), float3(1.16, 1.02, 0.72), hue);
        [branch] if (Autumn.w > 0) Turn(m.color, hue, more);
        m.color *= lerp(0.8, 1.12, more.x);
        float swell = 0, near = exp(-distance / 6), veins = near > 0.05 && Look.w < LeafNeedle ? LeafVeins(more.x, more.y * 2 - 1, Look.w, swell) * near : 0;
        if (near > 0.05) height = (swell * 0.0011 - veins * 0.0008) * near * saturate(1.4 - fwidth(more.x) * 26);
        m.color = lerp(m.color, m.color * 1.25 + 0.012, veins * 0.6);
        m.open = 1 - data.x * 0.92;
        m.soft = 0.35;
        // Light from behind shows them bright and yellowish, with dark veins.
        m.through = m.color * lerp(float3(1.30, 1.15, 0.80), float3(1.75, 1.65, 0.45), saturate((m.color.g - m.color.r) / m.color.g * 5)) * (0.35 + 0.65 * m.open) * (1 - 0.55 * veins);
        thirst = 0.25;
    }
    else if (kind == 30) // a forest from far away: crowns of many trees, dark in between
    {
        float own = Noise2(p.xz * 0.11 + 7), lumps = Noise2(p.xz * 0.45), pine = smoothstep(0.35, 0.65, data.x + (Noise2(p.xz * 0.03) - 0.5) * 0.9);
        float3 leafy = lerp(float3(0.050, 0.092, 0.018), float3(0.105, 0.130, 0.030), own * 0.7 + data.y * 0.3);
        [branch] if (Autumn.w > 0) Turn(leafy, own * 0.6 + data.y * 0.4, float4(0.5, 0.5, 0, 0));
        // In winter only twigs are left of them.
        leafy = lerp(leafy, float3(0.085, 0.070, 0.055), 1 - saturate(Plants.x));
        m.color = lerp(leafy, float3(0.022, 0.042, 0.016), pine) * lerp(0.55, 1.25, lumps) * lerp(0.45, 1.1, data.z);
        m.open = lerp(0.35, 1, data.z);
        m.soft = 0.5;
        thirst = 0.2;
    }
    else if (kind == 18) Plastered(m, height, thirst, local, side, distance, pixel);
    else if (kind == 19) // charred wood and coals: black and gray, with cracks that glow and breathe
    {
        float ash = Fbm(q * 1.3), lumps = Fbm(q * 2.6 + 9), crack = 1 - smoothstep(0, 0.10, abs(Fbm(q * 1.7 + 30) - 0.5));
        float breath = 0.65 + 0.35 * sin(Air.y * 1.7 + Noise2(p.xz * 6) * 9);
        m.color = lerp(BaseColor.rgb * (0.5 + lumps), float3(0.30, 0.28, 0.26), smoothstep(0.55, 0.75, ash) * saturate(n.y));
        m.glow = lerp(float3(1, 0.10, 0.01), float3(1, 0.36, 0.06), crack) * (crack * (0.4 + lumps) + 0.25 * smoothstep(0.45, 0.7, lumps)) * Look.w * breath;
        height = lumps * 0.012 - crack * 0.006;
    }
    else if (kind == 17) // petals: darker at the heart, and sunlight shines through
    {
        float own = frac(data.w * 7.3);
        m.color *= lerp(0.80, 1.20, own) * lerp(0.34, 1.12, smoothstep(0.1, 1, more.x));
        m.color = lerp(m.color, dot(m.color, 1.0 / 3), 0.22 * frac(data.w * 23.1));
        m.open = 1 - data.x * 0.8;
        m.soft = 0.5;
        m.through = m.color * 0.8 * m.open;
        thirst = 0.15;
    }
    else if (kind == 29) LilyPlant(m, height, thirst, local, data, more, pixel, distance);
    else if (kind == 10) // natural rock, with moss on top. Look.z is small for cliffs and large for small stones
    {
        // Loose stones each have a tone of their own, and are worn smoother than rock.
        bool loose = data.x > 0.5;
        Stone stone = NaturalStone(p, n, loose ? PebbleColor(data.y) * 1.45 : m.color, 1 / Look.z, pixel);
        if (loose) { stone.tilt *= 0.30; stone.hollow *= 0.5; }
        float moss = Moss(p + 31, Tilt(n, stone.tilt * 0.5), weather.x * 0.4 + (loose && more.x > 0 ? 0.24 : 0), stone.hollow) * (loose ? (more.x > 0 ? smoothstep(0.03, 0.14, more.y * 4 - 2) * 0.9 : 0) : 1 - smoothstep(2, 4, Look.z));
        m.color = lerp(stone.color, MossColor(p, exp(-distance / 12)), moss);
        m.roughness = lerp(m.roughness, 0.95, moss);
        tilt = stone.tilt * lerp(1, 0.4, moss);
        m.open = lerp(0.55, 1, saturate(n.y * 0.5 + 0.75)) * (1 - 0.45 * stone.hollow);
        thirst = 0.55;
    }
    else if (kind == 11) // grass blades: color and height come from the vertex shader
    {
        float t = more.x;
        m.color = data.rgb;
        m.roughness = 0.55;
        m.open = max(lerp(0.42, 1, smoothstep(0, 0.7, t)), Weather.y);
        m.soft = 0.4;
        m.through = data.rgb * float3(1.25, 1.2, 0.55) * m.open;
        thirst = 0.1;
    }

    [branch] if (deep > 0 && kind != 38)
    {
        // Every meter more stones have taken their part of the light. Near the water they are wet, green and black.
        float left = exp(-deep * 0.62), damp = smoothstep(1.5, 6.5, deep);
        m.color = lerp(m.color, m.color * float3(0.42, 0.55, 0.36), damp) * left;
        m.roughness = lerp(m.roughness, 0.30, damp);
        m.open *= left;
        thirst = 0;
    }

    // Rain darkens and polishes, puddles are mirrors, and snow lies on everything that faces up.
    float wet = weather.x * (kind == 4 ? 0 : 1), above = 1; // above: meters over the water of a lake or river
    if (kind == 5 && more.y > 0)
    {
        above = 1 - more.y * 2.008;
        wet = max(wet, smoothstep(0.17, 0.04, above + (Noise2(p.xz * 1.7) - 0.5) * 0.14));
        water *= smoothstep(0, 0.2, above);
    }
    else if (kind == 10 && more.x > 0)
    {
        above = more.z > 0 ? more.y * 4 - 2 : more.y; // loose stones carry it in a byte
        wet = max(wet, smoothstep(0.20, 0.05, above + (Noise2(p.xz * 2.7) - 0.5) * 0.16));
    }
    if (wet > 0)
    {
        m.color *= 1 - thirst * wet;
        m.roughness = lerp(m.roughness, m.roughness * (kind == 5 ? 0.62 : 0.45), wet);
    }
    float detail = exp(-distance / 30);
    float2 rings = 0;
    water *= free;
    if (water > 0)
    {
        height *= 1 - water;
        // Clear water darkens the ground below it. Water between clods of mud is brown.
        float stirred = kind == 5 ? smoothstep(0.3, 0.8, more.x) : 0;
        m.color = lerp(m.color, lerp(m.color * 0.35, float3(0.078, 0.055, 0.032), stirred), water);
        m.roughness = lerp(m.roughness, 0.03, water);
        m.metal = 0;
        [branch] if (weather.w > 0 && distance < 30)
        {
            float3 drops = Rings(p.xz, Air.y, 5) * weather.w * smoothstep(0.15, 0.6, water) * exp(-distance / 9);
            rings = drops.xy * 1.1;
            m.glow += drops.z * 0.5 * Ambient(float3(0, 1, 0));
        }
    }
    float lying = 0;
    if (weather.y > 0 && kind != 4 && kind != 11)
    {
        float uneven = lerp(Fbm(p * 0.16 + 5), Fbm(p * 1.4), exp(-distance / 40)) * 0.5 + lerp(0.07, Fbm(p * 7) * 0.14, exp(-distance / 9)), frozen = saturate(Cold.y * 50);
        // It melts first where the sun shines at noon, and stays longest in the shade of slopes.
        float sunny = clamp(n.z * 2.4, -0.6, 1) * (1 - weather.y * weather.y);
        lying = smoothstep(0.66, 0.38, uneven + (kind == 8 || kind == 9 ? 0.60 : 0.72) - weather.y * 0.62 - (n.y - 0.45) * 0.75 + sunny * 0.22) * saturate(n.y * 3) * (kind == 9 ? lerp(m.open, 1, 0.5) : 1) * smoothstep(-0.02 - 0.2 * frozen, 0.06 - 0.12 * frozen, above);
        m.color = lerp(m.color, float3(0.70, 0.745, 0.81), lying);
        m.roughness = lerp(m.roughness, 0.75, lying);
        m.through *= 1 - lying;
        height = lerp(height, uneven * 0.03, lying);
    }
    // On clear cold mornings white frost grows on everything that sees the sky.
    float rime = Here > 0 || kind == 4 ? 0 : Cold.w * free * (1 - lying) * (1 - water) * smoothstep(0, 0.1, above);
    [branch] if (rime > 0.01)
    {
        float grown = kind == 11 ? more.x * more.x * 0.85 : saturate(0.35 + 0.65 * n.y) * (kind == 9 ? 0.5 * m.open : kind == 5 ? 0.5 : 0.36);
        rime *= grown * smoothstep(0.25, 0.75, Noise2(p.xz * 3.1 + p.y * 2) * 0.55 + exp(-distance / 12) * Noise2(p.xz * 60 + p.y * 40) * 0.6 + 0.12);
        m.color = lerp(m.color, float3(0.62, 0.68, 0.75), saturate(rime));
        m.roughness = lerp(m.roughness, 0.6, saturate(rime));
        m.through *= 1 - 0.6 * saturate(rime);
    }
    if (above < 0) m.roughness = 1; // under water nothing glistens
    float3 even = Tilt(n, tilt * (1 - water));
    m.normal = Bump(even, p, height * detail, lerp(lerp(kind == 5 ? 0.6 : 0.9, 0.4, Weather.x), 0.12, saturate(water * 5)));
    m.normal = normalize(m.normal - float3(rings.x, 0, rings.y));
    // Steep little edges are only a pixel wide. If they were smooth, they would glitter.
    if (kind == 5) m.roughness = max(m.roughness, saturate(length(m.normal - even) * 2.2 - 0.25 - length(rings) * 9));
    return m;
}

struct Drawn { float4 color : SV_Target0; float nearness : SV_Target1; }; // nearness: 1 / distance, for water

/// Lights a material at a place, and adds fog. n is the surface without its fine bumps.
Drawn Lit(Material m, float3 p, float3 n, float3 v, float distance)
{
    float3 color = m.glow;
    // Leaves deep in a crown get less sun than the shadow map can show.
    color += Shade(m, v, LightDirection.xyz, LightColor.rgb * SunLight(p, n) * lerp(1, m.open, 0.6));

    float3 toLamp = LampPosition.xyz - p;
    float lamp2 = dot(toLamp, toLamp);
    if (LampPosition.w > 0 && lamp2 < 144)
    {
        float fade = saturate(1 - lamp2 / 144);
        // Walls and floors throw some of it back into the whole room.
        if (Here > 0 && (int)LampPosition.w == Here + 1) color += m.color * (1 - m.metal) * LampColor.rgb * 0.022 * fade * m.open / (1 + 0.25 * lamp2);
        color += Shade(m, v, toLamp * rsqrt(lamp2), LampColor.rgb * LampLight(p, n) * fade * fade / (lamp2 + 0.9));
    }

    for (int i = 0; i < (int)Air.w; i++)
    {
        float3 to = Others[i * 2].xyz - p;
        float far2 = dot(to, to), fade = saturate(1 - far2 / 144);
        if ((int)Others[i * 2].w != Here && far2 > 1.4) continue; // a hearth lies in the wall
        if (fade > 0) color += Shade(m, v, to * rsqrt(far2), Others[i * 2 + 1].rgb * fade * fade / (far2 + 0.9));
    }

    float3 f0 = lerp(0.04, m.color, m.metal);
    float rim = pow(1 - saturate(dot(m.normal, v)), 5) * (1 - m.roughness) * (1 - m.soft) * m.open * m.open;
    float sky = RoomLight(p, n);
    float3 around = Ambient(m.normal);
    // What comes through windows has already met the ground, walls and wood, and is no longer blue.
    if (Here > 0) around = lerp(around, dot(around, float3(0.3, 0.55, 0.15)) * float3(1.16, 1.0, 0.80), 0.75);
    color += around * sky * (m.color * (1 - m.metal) + m.through * 0.25) * m.open;
    // Smooth surfaces mirror the sky itself, rough ones only its average.
    float3 mirrored = reflect(-v, m.normal);
    float3 mirror = sky * lerp(SkyColor(float3(mirrored.x, max(mirrored.y, 0), mirrored.z)), Ambient(lerp(mirrored, m.normal, m.roughness * m.roughness)), smoothstep(0.05, 0.45, m.roughness));
    color += mirror * (f0 + (1 - f0) * rim) * (1 - m.soft) * m.open;

    if (Air.x > 0)
    {
        float fog = 1 - exp(-pow(distance / Air.x, 1.6));
        color = lerp(color, SkyColor(float3(-v.x, max(-v.y, 0), -v.z)), fog);
    }
    Drawn drawn;
    drawn.color = Finish(color);
    drawn.nearness = 1 / distance;
    return drawn;
}

Drawn SurfaceFragment(Varyings input)
{
    float3 p = input.position, n = normalize(input.normal), toCamera = CameraPosition.xyz - p;
    float distance = length(toCamera);
    float3 v = toCamera / distance;
    return Lit(Evaluate(p, input.local, n, v, distance, input.data, input.more), p, n, v, distance);
}

/// Leaves nearby. The part of the pixel that is covered goes out as alpha.
Drawn LeafFragment(Varyings input)
{
    float cover = LeafCover(input.more.x, input.more.y * 2 - 1, Look.w, input.data.w);
    if (cover < 0.02) discard; // no light is worked out for the holes
    Drawn drawn = SurfaceFragment(input);
    drawn.color.a = cover;
    return drawn;
}
