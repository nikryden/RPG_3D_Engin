// Leaves seen from nearby: their outline is cut out here, with lobes or teeth, and they have veins.
static const float LeafOak = 1, LeafLance = 2, LeafIvy = 3, LeafNeedle = 4; // 0 is oval with teeth, as on a beech. See LeafShape in Model.cs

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

/// How much of this pixel the leaf covers.
float LeafCover(float t, float across, float kind, float own)
{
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
