// Leaves seen from nearby: their outline is cut out here, with lobes or teeth, and they have veins.
cbuffer Surface : register(b1, space3)
{
    float4 BaseColor;
    float4 Look;   // kind, roughness, pattern scale, glow. For leaves the last is their shape
    float4 Autumn; // the color that leaves turn to, and 1 if they do
};

static const float LeafOak = 1, LeafLance = 2, LeafIvy = 3, LeafNeedle = 4, LeafStraw = 5; // 0 is oval with teeth, as on a beech. See LeafShape in Model.cs

/// Half the width of a leaf at a place along it, 0 to 1. Side is -1 or 1, because the halves of a real leaf differ.
float LeafWidth(float t, float across, float side, float kind, float own)
{
    float stalk = 0.035;
    if (kind == LeafLance) return 0.96 * pow(saturate(sin(PI * pow(saturate(t), 0.8))), 0.7) + 0.02;
    float s = saturate((t - 0.09) / 0.91); // from where the stalk ends
    if (s <= 0) return stalk;
    if (kind == LeafOak)
    {
        // Widest above the middle. Lobes point a little forward, and get smaller to the tip.
        float whole = 0.98 * pow(saturate(sin(PI * pow(s, 1.35))), 0.62) * smoothstep(0, 0.32, s + 0.05);
        float at = (s - 0.20 * abs(across)) * 4.1 + side * 0.16 + own * 0.5;
        float lobe = pow(abs(sin(PI * at)), 0.55);
        return max(stalk, whole * lerp(1, 0.50 + 0.50 * lobe, smoothstep(0.02, 0.22, s)));
    }
    if (kind == LeafIvy)
    {
        // Broad at the foot, with three points.
        float body = 0.62 * pow(saturate(1 - s), 0.75) * smoothstep(-0.02, 0.07, s);
        float wing = 0.95 * saturate(1 - abs(s - 0.26) / 0.24);
        return max(stalk, max(body, wing * 0.55 + body * 0.62));
    }
    float oval = 0.93 * pow(saturate(sin(PI * pow(s, 0.80))), 0.72);
    float teeth = frac(s * 11 + side * 0.25 + own);
    return max(stalk, oval * (1 - 0.075 * (1 - teeth) * smoothstep(0, 0.1, s)));
}

/// Leaves are bright in spring, dull in a dry summer, and turn in autumn: first some of them on some trees, in the end all.
/// More.z is a number of the tree, from 0 to 1.
void Turn(inout float3 color, float hue, float4 more)
{
    float own = frac(hue * 5.13), bright = dot(color, float3(0.3, 0.6, 0.1));
    color = lerp(color, color * float3(1.30, 1.18, 0.90) + float3(0.012, 0.012, 0.002), Plants.z);
    color = lerp(color, bright * float3(1.75, 1.35, 0.40), Plants.w * 0.42 * (0.4 + 0.6 * own));
    float ripe = saturate(Plants.y * 2.3 - 0.55 * own - 0.75 * more.z);
    if (ripe <= 0) return;
    // On the way from green to its color a leaf is yellow. Trees of one kind differ, from lighter to deeper and redder.
    float3 end = Autumn.rgb * lerp(float3(1.22, 1.30, 1.10), float3(0.92, 0.58, 0.75), smoothstep(0.35, 0.95, more.z * 0.75 + own * 0.35)) * lerp(0.72, 1.25, frac(hue * 11.7));
    float3 yellow = float3(0.42, 0.33, 0.045) * (0.7 + 0.6 * own);
    color = ripe < 0.5 ? lerp(color, yellow, ripe * 2) : lerp(yellow, end, ripe * 2 - 1);
    // The last ones are brown and dry.
    color = lerp(color, float3(0.155, 0.075, 0.030) * (0.7 + 0.7 * own), saturate(1.15 - more.w * 1.5) * ripe * 0.75);
}

/// A strip of straw holds nine stalks. Returns the number of the one here, 0 to 1, how far it is from its middle, and where it ends.
float3 Stalk(float t, float across, float own)
{
    float c = (across * 0.5 + 0.5) * 9 + sin(t * 2.3 + own * 40) * 0.35 * (1 - abs(across));
    float id = floor(c), number = frac(sin((id + 1) * 12.99 + own * 78.2) * 437.58);
    return float3(number, abs(c - id - 0.5), 0.35 + 0.65 * frac(number * 7.13 + own * 3));
}

/// How much of this pixel the leaf covers.
float LeafCover(float t, float across, float kind, float own)
{
    if (kind == LeafStraw)
    {
        float3 stalk = Stalk(t, across, own);
        float wide = 0.40 * smoothstep(-0.05, 0.10, stalk.z - t) * smoothstep(-0.02, 0.08, t - 0.25 * frac(stalk.x * 3.7));
        return wide <= 0.02 ? 0 : saturate((wide - stalk.y) / max(fwidth(across) * 4.5, 1e-4) + 0.5);
    }
    float a = abs(across), side = across < 0 ? -1 : 1;
    float inside = LeafWidth(t, a, side, kind, own) - a;
    return saturate(inside / max(fwidth(across) + fwidth(t) * 0.7, 1e-4) + 0.5);
}

/// The lines of the veins, 0 to 1, and how the leaf swells between them.
float LeafVeins(float t, float across, float kind, out float swell)
{
    float a = abs(across), side = across < 0 ? 0.5 : 0, slant = kind == LeafOak ? 0.26 : 0.34, count = kind == LeafOak ? 4.1 : 9;
    float at = (t - slant * a) * count + side * (kind == LeafOak ? 0.6 : 0.3), from = abs(frac(at) - 0.5), blur = fwidth(at);
    swell = sin(frac(at) * PI) * saturate(1.1 - a) * (kind == LeafOak ? 0.6 : 1);
    float thin = smoothstep(0.050 + blur, 0.012, 0.5 - from) * saturate(1.15 - a) / (1 + blur * 7);
    float middle = smoothstep(0.075 * (1.15 - t) + fwidth(across), 0.010, a);
    if (kind == LeafLance) { swell = 0; return middle * 0.6; }
    return max(middle, thin * 0.65);
}
