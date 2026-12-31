// What the season does to grass, and how snow and frost lie. Used by vertex and fragment shaders: both know Plants, Cold and Strewn.

/// The color of grass at a place, from lush to dry. Blades and the ground below them use the same. Moist, 0 to 1, is
/// close to water, where it stays green in a hot summer.
float3 GrassTint(float2 xz, float moist)
{
    float dry = smoothstep(0.46, 0.80, Fbm2(xz * 0.045) + (Noise2(xz * 0.8) - 0.5) * 0.22);
    float3 tint = lerp(float3(0.066, 0.132, 0.018), float3(0.138, 0.150, 0.040), dry);
    tint = lerp(tint, tint * float3(1.02, 1.18, 0.95), Plants.z);
    // Heat burns it in patches, and most where it was dry before. In winter it is pale and dead, with some green left.
    float patch = Fbm2(xz * 0.13 + 60) + (Noise2(xz * 1.1 + 8) - 0.5) * 0.25;
    float burnt = Plants.w * (1 - moist) * smoothstep(0.75, 0.25, 0.75 - 0.5 * patch - 0.3 * dry + 0.35 * (1 - Plants.w));
    tint = lerp(tint, lerp(float3(0.255, 0.190, 0.066), float3(0.200, 0.128, 0.048), patch), burnt * 0.88);
    tint = lerp(tint, lerp(float3(0.170, 0.132, 0.058), float3(0.098, 0.092, 0.034), patch), Strewn.z * lerp(0.96, 0.78, patch) * (1 - 0.12 * moist));
    return tint * lerp(0.75, 1.2, Noise2(xz * 0.31 + 40));
}
