// Firewood: bark around it, rings at the ends, and long pale fibers where it was split.
// The model tells for every point how far it is from the heart of its log: 1 is the bark.
void Logged(inout Material m, inout float height, inout float thirst, float3 local, float3 face, float4 data, float2 heart, float pixel)
{
    float3 along = normalize(data.xyz * 2 - 1);
    float own = data.w, r = length(heart), up = dot(local, along) + own * 31;
    float2 round_ = heart / max(r, 1e-3);
    bool end = abs(dot(face, along)) > 0.7;
    float fine = saturate(1 - pixel * 110), coarse = saturate(1 - pixel * 25);
    float2 h = heart + own * 17;
    float3 fresh = m.color * lerp(0.82, 1.16, own);

    // Yearly rings, wider in good years, and cracks that open from the heart while it dries.
    float grown = r * 13 + Fbm(float3(h * 2.6, 1)) * 2.4, ring = frac(grown), blur = fwidth(grown);
    float late = smoothstep(0.35, 0.92, ring) * (1 - smoothstep(0.92, 1, ring)) * saturate(1.4 - blur * 2);
    float spread = ValueNoise(float3(round_ * 6.5 + own * 9, 2)), crack = 0.75 * smoothstep(0.84, 0.92, spread) * smoothstep(0.02, 0.2, r) * (1 - smoothstep(0.55, 0.95, r)) * coarse;
    float saw = Fbm(float3(heart.x * 3 + own, heart.y * 34, own * 5));
    float core = 1 - smoothstep(0.30, 0.62, r + (Fbm(float3(h * 1.7, 5)) - 0.5) * 0.25);
    float3 cut = fresh * lerp(1.10, 0.60, late) * lerp(1, float3(0.80, 0.62, 0.48), core * 0.75) * lerp(0.86, 1.10, saw);
    cut = lerp(cut, cut * float3(0.70, 0.68, 0.66), smoothstep(0.45, 0.75, Fbm(local * 3 + own * 7)) * 0.7) * (1 - 0.8 * crack);

    // Split along the fibers: long silky streaks, with splinters.
    float3 q = float3(heart * 0.09, up);
    float fibers = ValueNoise(float3(q.xy * 330, up * 7)), strands = Fbm(float3(q.xy * 90, up * 2.2)), wave = Fbm(float3(q.xy * 16, up * 3));
    float3 split = fresh * lerp(1, float3(0.86, 0.70, 0.55), core * 0.6) * lerp(0.70, 1.18, strands) * lerp(1, 0.80 + 0.4 * fibers, fine) * lerp(0.85, 1.1, wave);

    // Bark: ridges along the trunk, broken by cracks across it, gray and green where it was old.
    float3 b = float3(round_ * 1.1, up * 2.6) * 1.6 + own * 11;
    float ridge = abs(Fbm(float3(b.xy * 5.5, b.z * 1.1)) - 0.5) * 2, plates = abs(Fbm(float3(b.xy * 3.1, b.z * 3.4) + 4) - 0.5) * 2, dust = Fbm(float3(b.xy * 16, b.z * 9));
    float deep = smoothstep(0.03, 0.34, ridge) * smoothstep(0.0, 0.14, plates);
    float3 bark = lerp(float3(0.040, 0.029, 0.021), float3(0.200, 0.152, 0.112), deep) * (0.55 + 0.9 * dust) * lerp(0.75, 1.2, own);
    bark = lerp(bark, float3(0.20, 0.21, 0.17) * (0.5 + dust), smoothstep(0.56, 0.68, Fbm(b * 1.7 + 20)) * 0.45);

    float edge = (Fbm(float3(round_ * 4, up * 6 + 3)) - 0.5) * 0.06;
    float skin = smoothstep(0.90, 0.93, r + edge * (end ? 1 : 0.6));
    m.color = lerp(end ? cut : split, bark * (end ? 0.8 : 1), skin);
    // Between the bark and the wood there is a thin light line.
    m.color = lerp(m.color, fresh * 1.15, smoothstep(0.86, 0.885, r) * (1 - skin) * 0.5);
    m.roughness = lerp(end ? 0.85 : 0.68, 0.95, skin);
    height = lerp(end ? -late * 0.0006 * fine - crack * 0.004 : strands * 0.003 * coarse + fibers * 0.0008 * fine, deep * 0.007 * coarse + dust * 0.0015, skin);
    thirst = 0.45;
}
