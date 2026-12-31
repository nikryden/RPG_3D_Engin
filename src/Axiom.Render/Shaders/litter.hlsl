// Fallen leaves. They lie below trees that shed, and in autumn some of them are still on their way down.

/// One leaf is folded along its middle: two halves of two triangles each.
Varyings LitterVertex(uint id : SV_VertexID, uint instance : SV_InstanceID)
{
    static const float2 Outline[12] = { float2(0, 0), float2(0.30, 1), float2(0.66, 0.82), float2(0, 0), float2(0.66, 0.82), float2(1, 0),
        float2(0, 0), float2(0.66, -0.82), float2(0.30, -1), float2(0, 0), float2(1, 0), float2(0.66, -0.82) };
    uint state = Scramble(instance * 53u + Scramble((uint)(int)Place.x * 73856093u ^ (uint)(int)Place.y * 19349663u ^ 11u));
    float2 xz = Place.xy + float2(Roll(state), Roll(state)) * Place.z;
    float own = Roll(state), hue = Roll(state), turn = Roll(state) * 6.28, time = Eye.w;

    // Some fall again and again, each time to another place.
    bool falls = instance % 16 == 0 && own < Strewn.w * 1.2;
    float high = 0, seconds = 0, period = 9 + 9 * hue;
    if (falls)
    {
        float turns = time / period + own * 40;
        state = Scramble(state + (uint)(int)floor(turns) * 7919u);
        xz = Place.xy + float2(Roll(state), Roll(state)) * Place.z;
        seconds = frac(turns) * period;
    }

    float2 at = xz - Field.xy, f = frac(at);
    int2 c = (int2)floor(at);
    uint4 g00 = GridAt(c), g10 = GridAt(c + int2(1, 0)), g01 = GridAt(c + int2(0, 1)), g11 = GridAt(c + 1);
    float4 w = float4((1 - f.x) * (1 - f.y), f.x * (1 - f.y), (1 - f.x) * f.y, f.x * f.y);
    float canopy = dot(w, float4(g00.z >> 8 & 255, g10.z >> 8 & 255, g01.z >> 8 & 255, g11.z >> 8 & 255)) / 255;
    // Wind gathers them in drifts.
    float drift = Fbm2(xz * 0.7 + 31), amount = canopy * lerp(0.35, 1.25, smoothstep(0.35, 0.65, drift)) * Strewn.x * (1 - Falling.z);
    if (canopy <= 0.02 || !falls && Roll(state) > amount || falls && Roll(state) > canopy * 1.4) return Nothing();

    float h00 = asfloat(g00.x), h10 = asfloat(g10.x), h01 = asfloat(g01.x), h11 = asfloat(g11.x);
    float2 slope = f.y > f.x ? float2(h11 - h01, h01 - h00) : float2(h10 - h00, h11 - h10);
    float3 root = float3(xz.x, h00 + dot(slope, f), xz.y), up = normalize(float3(-slope.x, 1, -slope.y));
    // On still water they float. A stream has carried them off.
    float shore = dot(w, float4(g00.y >> 16 & 255, g10.y >> 16 & 255, g01.y >> 16 & 255, g11.y >> 16 & 255)) / 255, above = shore > 0 ? 1 - shore * 2.008 : 1;
    if (above < 0)
    {
        if (above < -0.95 || g00.y >> 24 > 12) return Nothing();
        root.y += 0.012 - above;
        root.xz += 0.05 * sin(time * float2(0.31, 0.23) + own * 20);
        up = float3(0, 1, 0);
    }
    else if (!falls) root.y += 0.012 + 0.05 * hue * canopy; // caught in the grass

    if (falls)
    {
        // It sails to and fro on the way down, and the wind takes it along.
        float from = (g00.z >> 16 & 255) / 16.0 * (0.45 + 0.5 * frac(own * 91)), speed = 0.75 + 0.5 * frac(own * 37);
        high = max(from - seconds * speed, 0);
        float swing = time * (2.1 + own) + own * 60, loose = saturate(high * 1.5);
        root.y += high;
        root.xz += (float2(cos(turn), sin(turn)) * sin(swing) * 0.35 + float2(sin(swing * 0.37), cos(swing * 0.29)) * 0.4) * loose - Wind.xy * Wind.z * high * 0.8;
        up = normalize(lerp(up, float3(cos(turn) * cos(swing), 0.55 + 0.4 * sin(swing * 0.7), sin(turn) * cos(swing)), loose));
        turn += time * 1.7 * loose;
        if (seconds * speed < 0.05) return Nothing();
    }

    float distance = length(root - Eye.xyz), keep = 1 / (1 + distance * distance / 300), rank = (instance + 0.5) / Place.w;
    if (!falls && rank > keep) return Nothing();
    float size = lerp(0.045, 0.085, frac(own * 13.7)) * (1 - smoothstep(38, 47, distance)) * (falls ? 1 + distance * 0.02 : smoothstep(0, 0.2, 1 - rank / keep) * pow(1 / keep, 0.45));
    // Each lies a little crooked, and curls as it dries.
    float3 lean = normalize(up + float3(cos(own * 50), 0, sin(own * 50)) * 0.35 * hue);
    float3 along = normalize(cross(lean, float3(sin(turn), 0.01, -cos(turn)))), side = cross(lean, along);
    float2 o2 = Outline[id];
    float curl = lerp(0.10, 0.55, frac(own * 5.3));
    float3 p = root + (along * (o2.x - 0.5) + side * o2.y * 0.36 + lean * (abs(o2.y) * 0.36 * curl + (o2.x - 0.5) * (o2.x - 0.5) * curl * 0.8)) * size;

    // The trees around mix their colors. Later they are all brown.
    float kind = Noise2(xz * 0.11 + 5) * 0.7 + hue * 0.5;
    float3 color = kind < 0.52 ? float3(0.56, 0.35, 0.040) : kind < 0.80 ? float3(0.43, 0.165, 0.030) : float3(0.30, 0.045, 0.025);
    color = lerp(color, float3(0.150, 0.080, 0.036), falls ? 0 : saturate(0.35 * hue + Strewn.z * (0.35 + 0.6 * own))) * (0.65 + 0.7 * frac(hue * 7.7));
    color *= 1 - 0.25 * abs(o2.y) * (o2.x < 0.5);

    Varyings o;
    o.position = p;
    float3 toEye = normalize(Eye.xyz - p), normal = normalize(lean - side * sign(o2.y + 1e-4) * curl * 0.6);
    o.normal = dot(normal, toEye) < 0 ? -normal : normal;
    o.local = float3(1, 0, own);
    o.data = float4(color, 0);
    o.more = float4(0.55, 0.5, 0, 0);
    o.clip = mul(float4(p, 1), ViewProjection);
    return o;
}
