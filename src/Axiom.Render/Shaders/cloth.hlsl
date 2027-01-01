// Flags and other cloth that moves. The place on the cloth comes with the vertices (Cloth.ToMesh), from 0 to 1 along it
// and down. The scale of the material chooses the pattern: 0 plain linen, 1 and 2 flags, 3 an awning's hem, 4 washing.

void Flagged(inout Material m, inout float height, float2 at, float pixel)
{
    float fine = saturate(1 - pixel * 300), threads = sin(at.x * 2100) * sin(at.y * 1500), worn = Fbm2(at * 7), stains = Fbm2(at * 2.3 + 9);
    float3 color = m.color, pale = float3(0.66, 0.58, 0.40);
    if (Look.z > 0.5 && Look.z < 2.5)
    {
        // A pale border, and in the middle a sun with eight rays or a tree.
        float2 q = (at - float2(0.46, 0.5)) * float2(1.85, 1);
        float edge = min(min(at.y, 1 - at.y), at.x * 1.85), far = length(q), turn = atan2(q.y, q.x);
        float drawn = smoothstep(0.050, 0.056, edge) * (1 - smoothstep(0.085, 0.091, edge));
        if (Look.z < 1.5) drawn = max(drawn, 1 - smoothstep(0.0, 0.012, min(far - 0.135, max(far - 0.33 + 0.10 * abs(frac(turn / 6.2832 * 8) - 0.5) * 2, max(0.165 - far, abs(frac(turn / 6.2832 * 8 + 0.5) - 0.5) * far * 0.785 - 0.030)))));
        else
        {
            float crown = far * 0 + length((q + float2(0, 0.08)) * float2(1, 1.1)) - 0.21 + 0.018 * sin(turn * 9), stem = max(abs(q.x) - 0.022 - 0.05 * smoothstep(0.22, 0.34, q.y), abs(q.y - 0.18) - 0.16);
            drawn = max(drawn, 1 - smoothstep(0, 0.012, min(crown, stem)));
        }
        color = lerp(color, pale, drawn);
    }
    else if (Look.z > 2.5 && Look.z < 3.5)
    {
        // Scallops: what hangs lowest is cut out in arcs.
        float arc = abs(frac(at.x * 8) - 0.5) * 2;
        if (at.y > 1 - 0.42 * arc * arc) discard;
        color = lerp(color, pale, step(0.5, frac(at.x * 4)));
    }
    color *= lerp(0.72, 1.12, worn) * lerp(0.85, 1.08, stains) * lerp(1, 0.88 + 0.2 * abs(threads), fine);
    // Frayed at the free end, where it beats in the wind.
    if (Look.z > 0.5 && Look.z < 2.5 && at.x > 0.985 - 0.03 * Noise2(float2(at.y * 46, 1)) * Noise2(float2(at.y * 9, 5))) discard;
    m.color = color;
    m.roughness = 0.92;
    m.soft = 0.45;
    m.through = color * float3(0.75, 0.68, 0.55); // thin enough for the sun
    height = threads * 0.0002 * fine;
}
