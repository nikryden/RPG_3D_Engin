// Old leaded windows that can be looked through. What is behind them is already drawn; this lays dirt, color and
// mirrored light over it. The color that goes out is added, and alpha says how much of the view it covers.
float4 PaneFragment(Varyings input) : SV_Target0
{
    float3 p = input.position, local = input.local, n = normalize(input.normal), toCamera = CameraPosition.xyz - p;
    float distance = length(toCamera);
    float3 v = toCamera / distance, side = cross(ddx(local), ddy(local));
    side /= max(length(side), 1e-12);
    if (abs(side.y) > 0.6) discard; // the narrow edges are in the frame
    float pixel = distance * 0.0012 / max(dot(n, v), 0.25);

    float2 wall = OnWall(local, side);
    float2 grid = float2(wall.x * 1.45 + wall.y, wall.x * 1.45 - wall.y) * Look.z, pane = floor(grid), f = abs(frac(grid) - 0.5);
    float blur = pixel * Look.z * 1.8, edge = max(f.x, f.y), lead = smoothstep(0.440 - blur, 0.455 + blur, edge) / (1 + blur * 4);
    float own = Hash2(pane + 3.3), other = Hash2(pane + 19.1), wave = Fbm2(wall * 30);
    float3 tint = lerp(lerp(float3(0.62, 0.86, 0.70), float3(1, 0.93, 0.74), other), 1, 0.35);
    float colored = 1;
    if (own > 0.980) tint = float3(1.0, 0.30, 0.18); else if (own > 0.960) tint = float3(0.40, 0.80, 0.42); else if (own > 0.92) tint = float3(1.0, 0.66, 0.22); else colored = 0;

    // Painted glass, as in a church, has the color of its material. It is told by its roughness.
    if (Look.y > 0.25) { tint = BaseColor.rgb * lerp(0.45, 1.5, own) * lerp(1, float3(1.2, 1, 0.85), other); colored = 1.5; }

    // Dirt gathers along the lead and runs down in streaks. A few panes are blown so unevenly that they look frosted.
    float cloud = Fbm2(wall * 3.1 + 7), corners = smoothstep(0.20, 0.46, edge + (Fbm2(wall * 26) - 0.5) * 0.25);
    float streaks = smoothstep(0.50, 0.80, Fbm2(float2(wall.x * 24, wall.y * 1.7))) * smoothstep(0.35, 0.65, cloud);
    float dirt = 0.10 + 0.20 * smoothstep(0.35, 0.75, cloud) + 0.38 * corners + 0.18 * streaks;
    dirt = max(dirt, 0.52 * step(0.80, other) * (0.8 + 0.4 * wave));
    float cover = saturate(max(dirt, 0.46 * colored));

    float3 along = abs(n.z) > abs(n.x) ? float3(1, 0, 0) : float3(0, 0, 1);
    float3 bent = normalize(n + ((along * (own - 0.5) + float3(0, 1, 0) * (other - 0.5)) * 0.10 + (along + float3(0, 0.6, 0)) * (wave - 0.5) * 0.05) * (1 - lead));

    // Light falls on it from this side, and shines through it from the other.
    Here = RoomAt(p + n * 0.4);
    int beyond = RoomAt(p - n * 0.4);
    float front = Here > 0 ? 0.2 : 1, back = beyond > 0 ? 0.2 : 1, toSun = dot(n, LightDirection.xyz);
    float3 sun = LightColor.rgb * SunLight(p + n * (toSun > 0 ? 0.03 : -0.10), n) / PI;
    float3 light = Ambient(n) * front * 0.55 + Ambient(-n) * back * 0.50 + sun * (toSun > 0 ? toSun * 0.6 : -toSun * 0.8);
    for (int i = -1; i < (int)Air.w; i++)
    {
        float4 lamp = i < 0 ? float4(LampPosition.xyz, LampPosition.w - 1) : Others[i * 2];
        if (i < 0 && LampPosition.w <= 0 || (int)lamp.w != Here && (int)lamp.w != beyond) continue;
        float3 to = lamp.xyz - p;
        float far2 = dot(to, to), fade = saturate(1 - far2 / 144);
        light += (i < 0 ? LampColor.rgb : Others[i * 2 + 1].rgb) * abs(dot(to, n)) * rsqrt(far2 + 0.01) * fade * fade / (far2 + 0.9) * 0.12;
    }
    float3 color = lerp(float3(0.42, 0.40, 0.34), float3(1, 1, 1), 0.75 * colored) * tint * light * cover;

    // Glass mirrors more, the flatter it is looked at.
    float rim = 0.05 + 0.95 * pow(1 - saturate(dot(bent, v)), 5);
    float3 to = reflect(-v, bent), sky = to.y > 0 ? CloudySky(to) : Ground.rgb;
    color += (Here > 0 ? Ambient(to) * 0.12 : sky) * rim;
    float3 h = normalize(v + LightDirection.xyz);
    if (toSun > 0) color += sun * PI * pow(saturate(dot(bent, h)), 900) * 8;
    float alpha = 1 - (1 - cover) * (1 - rim);

    // After dark a window is seen from far away, long before the room behind it.
    float glow = Here == 0 && beyond > 0 ? smoothstep(0.55, 0.08, DayLight()) * lerp(0.22, 0.92, smoothstep(9, 26, distance)) : 0;
    color = color * (1 - glow) + BaseColor.rgb * tint * (0.25 + 0.95 * smoothstep(0.25, 0.75, Fbm2(wall * 2.1 + 5))) * Look.w * glow;
    alpha = 1 - (1 - alpha) * (1 - glow);

    float3 metal = float3(0.055, 0.055, 0.058) * (light * 1.6 + sky * 0.25 * front);
    color = lerp(color, metal, lead);
    alpha = lerp(alpha, 1, lead);
    if (Air.x > 0)
    {
        float fog = 1 - exp(-pow(distance / Air.x, 1.6));
        color = lerp(color, SkyColor(float3(-v.x, max(-v.y, 0), -v.z)) * alpha, fog);
    }
    return float4(Finish(color).rgb, alpha);
}
