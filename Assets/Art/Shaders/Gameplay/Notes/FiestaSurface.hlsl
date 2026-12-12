#ifndef YARG_FIESTA_SURFACE_INCLUDED
#define YARG_FIESTA_SURFACE_INCLUDED

float _YargFiestaSurface;

half3 FiestaSurfaceWithMode(float mode, half3 original, half3 dye, half2 uv, half3 normal, half3 view, half2 pulseAxes)
{
    if (mode < 0.5) return original;

    half2 centered = uv * 2.0h - 1.0h;
    half facing = saturate(dot(view, normal));
    if (mode < 1.5)
    {
        // An offset band seen through the shell suggests a tinted rear face.
        half2 refracted = centered + 0.22h * (normal.xz - view.xz);
        half band = 1.0h - smoothstep(0.06h, 0.46h, abs(dot(refracted, half2(0.64h, 0.77h)) + 0.18h));
        half rim = (1.0h - facing) * (1.0h - facing);
        half glint = smoothstep(0.88h, 0.98h, dot(reflect(-view, normal), normalize(half3(-0.32h, 0.86h, 0.40h))));
        return original * 0.75h + dye * (0.45h * band + 0.35h * rim)
            + lerp(dye, 1.0h, 0.65h) * (0.46h * glint + 0.12h * rim);
    }

    // The rolling highlight fades before the silhouette so the shell reads as stationary.
    half interior = saturate(1.2h - dot(centered, centered) * 0.70h);
    centered *= pulseAxes;
    float wave = sin(3.5 * centered.x + 2.2 * centered.y - _Time.y * 4.2
        + 0.7 * sin(3.1 * centered.y + _Time.y * 1.5));
    half crest = smoothstep(-0.55h, 0.95h, wave);
    return original * (1.0h - 0.35h * interior)
        + (0.90h * dye + 0.10h * max(dye.r, max(dye.g, dye.b))) * interior * crest;
}
half3 FiestaSurface(half3 original, half3 dye, half2 uv, half3 normal, half3 view, half2 pulseAxes)
{
    return FiestaSurfaceWithMode(_YargFiestaSurface, original, dye, uv, normal, view, pulseAxes);
}
#endif
