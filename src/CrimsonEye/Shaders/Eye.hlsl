cbuffer Frame : register(b0)
{
    float4 view;
    float4 eye;
    float4 pupilMotion;
    float4 ascii;
    float4 fx;
    float4 fxMore;
    float4 style;
    float4 grid;
    float4 eyeTint;
    float4 backgroundTint;
    float4 drops[6];
    float4 clockBounds;
    float4 clockMotion;
};

Texture2D<float4> scene : register(t0);
Texture2D<float> atlas : register(t1);
Texture2D<float4> glyphImage : register(t2);
Texture2D<float4> glyphCells : register(t3);
Texture2D<float4> clockImage : register(t4);
Texture2D<float4> previousClock : register(t5);

float4 Fullscreen(uint id : SV_VertexID) : SV_Position
{
    return float4(id == 1 ? 3 : -1, id == 2 ? -3 : 1, 0, 1);
}

float hash(float2 p)
{
    float3 q = frac(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
}

float2 world(float2 pixels)
{
    float scale = min(view.x / 2.18, view.y / 1.33);
    return (pixels - view.xy * 0.5) * float2(1, -1) / scale;
}

float2 lids(float x, float openness, float anger)
{
    float u = saturate((x + 0.96) / 1.88);
    float peak = pow(saturate(4 * u * (1 - u)), 0.85);
    float crease = -0.28 * (u - 0.5) - 0.023 * sin(u * 3.14159);
    float upper = crease + (0.448 - 0.078 * (u - 0.5)) * peak * openness;
    float lower = crease - (0.354 + 0.105 * (u - 0.5)) * peak * openness * (1.21 - 0.21 * openness);
    if (pupilMotion.z == 1)
    {
        float roundPeak = sqrt(saturate(4 * u * (1 - u)));
        upper = -0.04 * (u - 0.5) + 0.525 * roundPeak * openness;
        lower = -0.04 * (u - 0.5) - 0.478 * roundPeak * openness;
    }
    else if (pupilMotion.z == 2)
    {
        upper = crease + (0.30 - 0.06 * (u - 0.5)) * peak * openness;
        lower = crease - (0.22 + 0.06 * (u - 0.5)) * peak * openness;
    }
    else if (pupilMotion.z == 3)
    {
        float catCrease = 0.23 * (u - 0.5) - 0.06 * peak;
        upper = catCrease + (0.39 + 0.19 * (u - 0.5)) * peak * openness;
        lower = catCrease - (0.24 - 0.08 * (u - 0.5)) * peak * openness;
    }
    upper -= (0.20 + 0.27 * u) * anger * peak * openness;
    lower += 0.045 * anger * peak * openness;
    return float2(lower, upper);
}

float3 tearDrops(float2 p)
{
    float3 light = 0;
    [unroll]
    for (int index = 0; index < 6; ++index)
    {
        float4 drop = drops[index];
        if (drop.z <= 0 || abs(p.x - drop.x) > 0.13)
            continue;
        float origin = lids(drop.x, drop.w, 0).x - 0.018;
        float radius = lerp(0.010, 0.029, style.y);
        float2 q = p - float2(drop.x, origin - drop.y - radius);
        float stretch = 1.24 + 1.20 * saturate(drop.y * 4);
        float body = 1 - smoothstep(0.25, 1.12, length(q / float2(radius, radius * stretch)));
        float wet = exp(-abs(q.x - 0.012 * sin(q.y * 44)) * 92) *
                    smoothstep(0.010, 0.045, q.y) * exp(-max(q.y, 0) * 13) *
                    smoothstep(0, 0.030, origin - p.y);
        float glint = exp(-dot((q - float2(-0.005, 0.004)) * 34, (q - float2(-0.005, 0.004)) * 34) * 5);
        float3 fluid = lerp(float3(0.53, 0.77, 0.97), float3(0.95, 0.028, 0.11), style.z);
        light += fluid * drop.z * (body * (0.55 + 0.6 * glint) + wet * 0.27);
    }
    return light;
}

float3 applyTint(float3 color, float3 tint)
{
    float lightest = max(color.r, max(color.g, color.b));
    float darkest = min(color.r, min(color.g, color.b));
    return darkest + (lightest - darkest) * tint;
}

float3 paletteColor(float3 color)
{
    float brightness = max(color.r, max(color.g, color.b));
    float neutral = dot(color, float3(0.25, 0.65, 0.1));
    if (style.x == 2)
        return float3(0.16 * brightness, brightness, 0.20 * neutral);
    if (style.x == 3)
        return brightness * float3(0.94, 0.95, 0.97);
    if (style.x == 4)
        return float3(0.73 * brightness, 0.16 * neutral, 0.21 * neutral);
    if (style.x == 5)
        return float3(0.22 * neutral, 0.68 * brightness, brightness);
    return color;
}

float3 tone(float3 color)
{
    color = lerp(dot(color, float3(0.25, 0.65, 0.1)).xxx, color, 2 * ascii.w);
    color = pow(saturate(color), lerp(1.45, 0.62, ascii.z)) * lerp(0.37, 1.55, ascii.y);
    return saturate(color);
}

uint backgroundMode() { return (uint)backgroundTint.w >> 1; }
bool hasBackgroundTint() { return ((uint)backgroundTint.w & 1) != 0; }

float3 finishEye(float3 color, float3 tears, float3 backdrop)
{
    if (eyeTint.w <= 0.5 && !hasBackgroundTint())
        return tone(paletteColor(color + backdrop + tears));
    color = eyeTint.w > 0.5 ? applyTint(color, eyeTint.rgb) + tears : paletteColor(color + tears);
    backdrop = hasBackgroundTint() ? applyTint(backdrop, backgroundTint.rgb) : paletteColor(backdrop);
    return tone(color + backdrop);
}

float3 pattern(float2 p, uint mode)
{
    if (mode == 2)
    {
        float2 tiled = p * 19;
        float2 cell = floor(tiled);
        float seed = hash(cell + 31);
        float2 local = frac(tiled) - (0.22 + 0.56 * float2(hash(cell), hash(cell + 83)));
        float distance = length(local);
        float spark = 1 - smoothstep(0.07, 0.31, distance);
        float halo = 1 - smoothstep(0.15, 0.46, distance);
        return float3(0.73, 0.15, 0.22) * step(0.83, seed) * ((0.17 + 0.27 * seed) * spark + 0.055 * halo);
    }
    if (mode == 3)
    {
        float2 tiled = p * 8.0;
        float2 local = abs(frac(tiled + 0.5) - 0.5);
        float crossing = 1 - smoothstep(0.07, 0.24, max(local.x, local.y));
        float trace = (1 - smoothstep(0.02, 0.085, min(local.x, local.y))) *
                      smoothstep(0.22, 0.46, max(local.x, local.y));
        float seed = hash(floor(tiled + 0.5));
        return float3(0.66, 0.13, 0.2) * (0.32 * crossing + (0.08 + 0.10 * seed) * trace);
    }
    return 0;
}

float4 DrawEye(float4 pixel : SV_Position) : SV_Target
{
    float2 p = world(pixel.xy * view.xy / ceil(view.xy * 0.5));
    uint mode = backgroundMode();
    float3 backdrop = 0;
    [branch]
    if (mode >= 2)
        backdrop = pattern(p, mode);
    if (abs(p.x) >= 1.05)
        return float4(mode >= 2 ? finishEye(0, 0, backdrop) : 0, 1);
    float2 edges = lids(p.x, eye.z, pupilMotion.w);
    float xEdge = min(p.x + 0.96, 0.92 - p.x);
    float lidDistance = min(edges.y - p.y, p.y - edges.x);
    float opening = smoothstep(-0.003, 0.005, min(xEdge, lidDistance)) * smoothstep(0.01, 0.08, eye.z);
    float gx = smoothstep(1.05, 0.61, abs(p.x));
    float gy = exp(-3.0 * abs(p.y));
    float grain = 0.54 * noise(p * 93) + 0.46 * noise(p * 29 + 33.1);
    float upperFold = exp(-pow((p.y - edges.y - 0.082 - 0.019 * sin(p.x * 8)) / 0.028, 2.0));
    float lowerFold = exp(-pow((p.y - edges.x + 0.045) / 0.018, 2.0));
    float roots = noise(float2(p.x * 190, p.y * 13));
    float rim = exp(-abs(p.y - edges.y) * (58 + 47 * roots));
    rim += 0.84 * exp(-abs(p.y - edges.x) * 76);
    float upperLid = exp(-pow((p.y - edges.y - 0.033) / 0.044, 2.0));
    float lowerLid = exp(-pow((p.y - edges.x + 0.025) / 0.028, 2.0));
    float lashes = pow(roots, 5) * gx * exp(-abs(p.y - edges.y - 0.013) * 43)
                   * smoothstep(0.74, 0.22, abs(p.x + 0.12));
    float shadow = gx * gy * (1 - 0.76 * lashes);
    float skin = shadow * (0.088 * upperFold + 0.067 * lowerFold + 0.32 * rim + 0.12 * upperLid + 0.14 * lowerLid);
    float3 outer = float3(0.84, 0.28, 0.33) * skin;
    [branch]
    if (mode == 0)
    {
        float scattered = smoothstep(0.79, 0.99, noise(p * 52)) * 0.15;
        backdrop = float3(0.84, 0.28, 0.33) * shadow * (0.012 + grain * 0.14 + scattered);
    }
    outer += float3(0.58, 0.15, 0.12) * gx * 0.065 * lowerFold * grain;
    if (style.x <= 1 && mode == 0)
    {
        float cheek = noise(p * float2(8, 15) + float2(7, 11));
        float skinGrain = smoothstep(0.35, 0.9, cheek) * (0.4 + 0.6 * grain);
        backdrop += float3(0.50, 0.075, 0.095) * 0.19 * skinGrain * gx * gy;
    }
    if (style.x <= 1)
        outer += float3(0.50, 0.075, 0.095) * (0.12 * upperLid + 0.16 * lowerLid) * gx * gy;

    float3 tears = style.w > 0.5 ? tearDrops(p) * (1 - opening) : 0;
    [branch]
    if (opening <= 0)
        return float4(finishEye(outer, tears, backdrop), 1);

    float edgeShade = smoothstep(0.001, 0.09, lidDistance);
    float sph = 1 - saturate(dot(p * float2(0.74, 1.7), p * float2(0.74, 1.7)));
    float veinPhase = abs(sin(p.y * 49 + noise(p * 16) * 4 + p.x * 4));
    float veins = pow(1 - veinPhase, 14.0) * smoothstep(0.28, 0.98, abs(p.x));
    float3 white = lerp(float3(0.45, 0.28, 0.30), float3(0.98, 0.94, 0.89), 0.44 * edgeShade + 0.49 * sph);
    white *= 0.89 + grain * 0.21;
    white -= float3(0.04, 0.15, 0.13) * veins;
    if (style.x <= 1)
    {
        float streaks = noise(p * float2(14, 31) + 13.9) * 0.55 + 0.45 * noise(p * 6 + 31.3);
        float red = smoothstep(0.55, 0.85, streaks) * (0.41 + 0.44 * (1 - sph));
        white = lerp(white, float3(0.78, 0.13, 0.16), red);
    }
    float corner = exp(-dot((p - float2(-0.89, -0.035)) * float2(12.2, 24.0),
                            (p - float2(-0.89, -0.035)) * float2(12.2, 24.0)));
    white = lerp(white, float3(0.46, 0.09, 0.10) * (0.5 + grain), corner);

    float2 q = p - eye.xy;
    float2 irisScale = float2(0.477, 0.494);
    if (pupilMotion.z == 1)
        irisScale = float2(0.432, 0.432);
    float radius = length(q / irisScale);
    float3 inner = white;
    [branch]
    if (radius < 1.015)
    {
        float angle = atan2(q.y, q.x + 0.000001);
        float2 angular = float2(cos(angle), sin(angle));
        float fiber = 0.38 * noise(angular * (54 + radius * 5)) +
                      0.32 * noise(angular * (113 + radius * 11)) +
                      0.30 * noise(float2(angle * 20, radius * 18));
        float rings = 0.5 + 0.5 * sin(radius * 48 + fiber * 6);
        float collarette = exp(-pow((radius - 0.57 - 0.037 * sin(angle * 19)) * 23, 2.0));
        float irisLight = 0.91 * fiber + 0.19 * rings + 0.25 * collarette + 0.12 * saturate(-q.y * 4);
        float3 iris = lerp(float3(0.11, 0.003, 0.017), float3(1.0, 0.39, 0.32), saturate(irisLight));
        iris *= 0.20 + 0.80 * (1 - smoothstep(0.85, 1.02, radius));
        float pupil = lerp(0.30, 0.72, eye.w);
        float2 pupilPosition = (q - pupilMotion.xy) / irisScale;
        if (pupilMotion.z == 3 || pupilMotion.z == 4)
            pupilPosition /= lerp(float2(0.21, 2.05), float2(0.73, 1.24), eye.w);
        float pupilRadius = length(pupilPosition);
        if (style.x <= 1)
        {
            // Shape the veins in iris space, then fade them by distance from the moving pupil.
            float outward = saturate((pupilRadius - pupil) / (1 - pupil));
            float2 tangent = float2(-angular.y, angular.x);
            float warp = 0.24 * (noise(angular * 7.5 + float2(radius * 5.4, radius * 3.2)) - 0.5)
                         + 0.023 * sin(angle * 13 + radius * 17);
            float2 curved = angular + tangent * warp;
            float veins = smoothstep(0.37, 0.71, noise(curved * 16.5 + float2(14, 5)));
            float2 fork = curved + tangent * (0.039 * outward);
            float branches = smoothstep(0.49, 0.75, noise(fork * 36 + float2(6, 17)));
            float innerRidge = exp(-pow((outward - 0.105 - 0.037 * sin(angle * 17 + 2)) * 13, 2));
            float fade = (1 - smoothstep(0.30, 0.92, outward)) * (1 - smoothstep(0.82, 0.96, radius));
            float blood = saturate(0.10 + 0.83 * veins + 0.32 * branches + 0.14 * innerRidge) * fade;
            float pearly = saturate(0.73 + 0.24 * irisLight + 0.13 * saturate(-q.y * 3));
            float3 pearl = float3(0.99, 0.96, 0.93) * pearly;
            float3 red = lerp(float3(0.34, 0.012, 0.028), float3(0.84, 0.16, 0.15), fiber);
            float limbus = 1 - smoothstep(0.89, 0.975, radius);
            iris = lerp(pearl, red, blood) * (0.08 + 0.92 * limbus);
        }
        iris = lerp(float3(0.0006, 0.0002, 0.0004), iris, smoothstep(pupil - 0.012, pupil + 0.015, pupilRadius));
        float2 reflection = (p - (eye.xy * 0.58 + float2(-0.105, 0.119))) * float2(22, 37);
        float glint = exp(-dot(reflection, reflection) * 2.4) * 0.86;
        glint += 0.17 * exp(-dot(reflection - float2(1.6, -1.25), reflection - float2(1.6, -1.25)) * 1.6);
        iris += float3(1.0, 0.93, 0.87) * glint * 0.75;
        inner = lerp(white, iris, 1 - smoothstep(0.989, 1.015, radius));
    }
    inner *= 0.44 + 0.56 * smoothstep(-0.001, 0.07, edges.y - p.y);
    inner *= 0.68 + 0.32 * gx;
    return float4(finishEye(lerp(outer, inner, opening), tears, backdrop * (1 - opening)), 1);
}

float3 sampleScene(float2 pixel)
{
    return scene.Load(int3(clamp(int2(pixel * 0.5), int2(0, 0), int2(ceil(view.xy * 0.5)) - 1), 0)).rgb;
}

float4 DrawCells(float4 pixel : SV_Position) : SV_Target
{
    float2 index = floor(pixel.xy) - grid.xy;
    float2 center = (index + 0.5) * grid.zw + view.xy * 0.5;
    float2 inset = grid.zw * 0.24;
    float3 color = sampleScene(center) * 0.48;
    color += 0.13 * (sampleScene(center + inset) + sampleScene(center - inset) +
                     sampleScene(center + float2(inset.x, -inset.y)) +
                     sampleScene(center + float2(-inset.x, inset.y)));
    float2 p = world(center);
    float2 edges = lids(p.x, eye.z, pupilMotion.w);
    float outside = max(max(edges.x - p.y, p.y - edges.y), abs(p.x) - 0.94);
    bool classic = backgroundMode() == 0;
    if (classic && style.x <= 1 && fxMore.x > 0.001 && outside > 0.02)
    {
        float flakes = noise(p * float2(12, 16) + 17.8) * 0.66 + noise(p * float2(24, 23) + 5.2) * 0.34;
        float focus = smoothstep(0.025, 0.09, outside) * (1 - smoothstep(0.16, 0.49, outside));
        float patch = smoothstep(0.57, 0.84, flakes) * focus * min(1, fxMore.x * 3.5);
        float red = smoothstep(0.36, 0.68, noise(p * float2(7, 9) + 24.6));
        float3 ink = lerp(float3(0.85, 0.78, 0.77), float3(0.56, 0.07, 0.105), red);
        if (hasBackgroundTint())
            ink = applyTint(ink, backgroundTint.rgb);
        color = max(color, ink * patch * (0.64 + 0.36 * hash(index)));
    }
    float value = max(color.r, max(color.g, color.b));
    float density = saturate(pow(value, 0.63) * 0.94 + (hash(index) - 0.5) * value * 0.18);
    uint aw, ah;
    atlas.GetDimensions(aw, ah);
    uint glyphIndex = (uint)round(density * (aw / 12 - 1));
    float noiseSeed = hash(index * 0.37 + 73.14);
    if (classic && outside > 0.018 && value < 0.12 && noiseSeed > 0.953 - fxMore.x * 0.037 && fxMore.x > 0.001)
    {
        float field = saturate(1 - length((center - view.xy * 0.5) / view.xy * float2(1.8, 1.2)));
        float3 tint = style.x == 2 ? float3(0.15, 1, 0.31) :
                     style.x == 3 ? 0.82.xxx :
                     style.x == 5 ? float3(0.19, 0.66, 1) : float3(0.81, 0.24, 0.29);
        if (hasBackgroundTint())
            tint = applyTint(float3(0.81, 0.24, 0.29), backgroundTint.rgb);
        color += tint * fxMore.x * (0.07 + 0.17 * field);
        glyphIndex = 5 + (uint)(hash(index) * 12);
    }
    float3 ink = saturate(pow(color, 0.85) * (0.60 + 0.95 * pow(max(value, 0.0001), -0.18)));
    return float4(ink, glyphIndex / 255.0);
}

float4 DrawAscii(float4 pixel : SV_Position) : SV_Target
{
    if (ascii.x <= 0.5)
        return float4(sampleScene(pixel.xy), 1);
    float2 gridPixel = pixel.xy - view.xy * 0.5 + grid.xy * grid.zw;
    // Pixel centers are spaced in half-pixel steps relative to the grid. Keep exact boundaries in the next cell.
    float2 cell = floor((gridPixel + 0.125) / grid.zw);
    float2 localPixel = gridPixel - cell * grid.zw;
    float4 ink = glyphCells.Load(int3(int2(cell), 0));
    // Divide the local position so atlas sampling does not depend on the position of the whole cell.
    int2 texel = int2(localPixel * float2(12, 20) / grid.zw + 0.001);
    float mask = atlas.Load(int3(texel + int2((int)round(ink.a * 255) * 12, 0), 0));
    return float4(ink.rgb * mask, 1);
}
float3 sampleGlyph(float2 pixel)
{
    if (any(pixel < 0) || any(pixel >= view.xy))
        return 0;
    return glyphImage.Load(int3(int2(pixel), 0)).rgb;
}

float4 DrawEffects(float4 pixel : SV_Position) : SV_Target
{
    float2 p = pixel.xy;
    float2 centered = p / view.xy * 2 - 1;
    p += centered * dot(centered, centered) * fxMore.w * 0.033 * view.xy;
    if (fx.z > 0)
    {
        float band = floor(p.y / max(5, round(view.y / 55)));
        float seed = hash(float2(band, floor(view.z * 20)));
        if (seed > 0.74)
            p.x += (seed - 0.84) * fx.z * view.x * 0.40;
    }

    float offset = fx.w * 2.1 + fx.z * 6.2;
    float3 color = sampleGlyph(p);
    if (offset > 0.16)
    {
        float3 fringe = float3(sampleGlyph(p - float2(offset, 0)).r, color.g,
                              sampleGlyph(p + float2(offset, 0)).b);
        color = lerp(color, fringe, saturate(fx.w + fx.z * 0.75) * 0.74);
    }
    if (fx.y > 0.001)
    {
        float radius = max(1, floor(view.y / 450));
        float3 halo = sampleGlyph(p + float2(radius, 0)) + sampleGlyph(p - float2(radius, 0)) +
                      sampleGlyph(p + float2(0, radius)) + sampleGlyph(p - float2(0, radius));
        color += halo * (fx.y * 0.135);
    }

    float scan = 1 - fx.x * (0.16 + 0.20 * (floor(p.y) % 3 == 0));
    float fade = 1 - fxMore.y * 0.51 * dot(centered * float2(0.8, 0.7), centered * float2(0.8, 0.7));
    float flicker = 1 - fxMore.z * 0.09 * (0.5 + 0.5 * sin(view.z * 13 + p.y / view.y * 12));
    color = saturate(color * scan * fade * flicker);
    float2 local = pixel.xy - clockBounds.xy;
    [branch]
    if (all(local >= 0) && all(local < clockBounds.zw))
    {
        int2 at = int2(local);
        float4 ink = clockImage.Load(int3(at, 0));
        float limit = clockBounds.w * clockMotion.w;
        if (clockMotion.x > 0 && local.x >= clockMotion.z && local.y < limit)
        {
            float t = clockMotion.y;
            int shift = clockMotion.x == 2 ? int(round(limit * 0.26)) : 0;
            int2 oldPos = at - int2(0, round(t * shift));
            int2 newPos = at + int2(0, round((1 - t) * shift));
            float4 before = previousClock.Load(int3(oldPos, 0));
            float4 after = newPos.y < limit ? clockImage.Load(int3(newPos, 0)) : 0;
            ink = lerp(before, after, t);
        }
        color = ink.rgb + color * (1 - ink.a);
    }
    return float4(color, 1);
}
