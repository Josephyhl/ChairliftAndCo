// Bakes the mountain's cosmetic relief once per terrain build (art pass 2, owner A7): what wind, sliding snow and
// melt carve into a slope between the 4 m terrain samples. TerrainRelief draws this pass (ReliefBake of
// TerrainSnow.shader) from _TerrainHeights into a mip-mapped texture over the whole map, which TerrainSnow samples,
// so the detail is filtered at any distance and costs one texture read per pixel.
//
// Output: RG = slope of the relief (meters per meter, east and north), B = hollows (-1) to crests (+1) including the
// terrain's own bowls and ridges, A = relief height (about -1 to 1).
//
// Gullies: every octave lays waves across the slope, so their valleys run down the fall line. Each wave is blended
// from randomly shifted neighbors in a jittered grid, and each finer octave follows the slope the coarser ones
// left, so side gullies branch into the main ones. Flat land gets low wind drifts instead.
#ifndef CHAIRLIFT_TERRAIN_RELIEF_BAKE_INCLUDED
#define CHAIRLIFT_TERRAIN_RELIEF_BAKE_INCLUDED

#include "SnowNoise.hlsl"

TEXTURE2D_FLOAT(_TerrainHeights);
float4 _BakeGrid; // spacing, last sample index, map size in meters, 0

struct BakeVaryings { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; };

BakeVaryings BakeVert(uint id : SV_VertexID)
{
    BakeVaryings o;
    o.uv = float2((id << 1) & 2, id & 2);
    o.positionHCS = float4(o.uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
    #if UNITY_UV_STARTS_AT_TOP
    o.positionHCS.y = -o.positionHCS.y;
    #endif
    return o;
}

float Load(int2 s) { return LOAD_TEXTURE2D(_TerrainHeights, clamp(s, 0, (int)_BakeGrid.y)).r; }

float Height(float2 map)
{
    float2 p = map / _BakeGrid.x;
    float2 fl = floor(p), f = p - fl;
    int2 i = (int2)fl;
    return lerp(lerp(Load(i), Load(i + int2(1, 0)), f.x), lerp(Load(i + int2(0, 1)), Load(i + int2(1, 1)), f.x), f.y);
}

float2 Slope(float2 map, float r)
{
    return float2(Height(map + float2(r, 0)) - Height(map - float2(r, 0)), Height(map + float2(0, r)) - Height(map - float2(0, r))) / (2.0 * r);
}

// Mean height of a ring minus the center, over the radius: positive in hollows, negative on crests.
float Hollow(float2 map, float r)
{
    float sum = 0.0;
    for (int k = 0; k < 8; k++)
    {
        float a = k * 0.78539816;
        sum += Height(map + r * float2(cos(a), sin(a)));
    }
    return (sum / 8.0 - Height(map)) / r;
}

// One octave of gullies at p (in wavelengths) with waves along `across`: height and gradient.
float3 Gullies(float2 p, float2 across)
{
    float2 fi = floor(p), f = p - fi;
    int2 cell = (int2)fi;
    float3 sum = 0.0;
    float weight = 0.0;
    for (int j = -1; j <= 2; j++)
    for (int i = -1; i <= 2; i++)
    {
        float2 h = Hash2(cell + int2(i, j));
        float2 d = f - float2(i, j) - (h - 0.5) * 0.9;
        float w = exp(-2.2 * dot(d, d));
        float phase = 6.2831853 * (dot(d, across) + h.x * 0.35);
        sum += w * float3(cos(phase), -sin(phase) * 6.2831853 * across);
        weight += w;
    }
    return sum / weight;
}

float4 BakeFrag(BakeVaryings input) : SV_Target
{
    float2 map = input.uv * _BakeGrid.z;
    float2 slope = Slope(map, 10.0);
    float grade = length(slope);

    float hollow = clamp(Hollow(map, 14.0) * 3.0, -1, 1) * 0.35 + clamp(Hollow(map, 40.0) * 4.0, -1, 1) * 0.40 + clamp(Hollow(map, 100.0) * 5.0, -1, 1) * 0.25;

    float height = 0.0;
    float2 gradient = 0.0;

    // Gullies: strong on steep ground, none on the flats.
    float steep = smoothstep(0.10, 0.50, grade);
    float2 warp = 9.0 * float2(Noised(map / 85.0).x, Noised(map / 85.0 + 37.0).x);
    float2 q = map + warp;
    float wavelength = 64.0, amplitude = 2.7;
    float2 flow = slope;
    for (int o = 0; o < 4; o++)
    {
        float2 dir = flow / max(length(flow), 1e-4);
        float2 across = float2(-dir.y, dir.x);
        float3 e = Gullies(q / wavelength + o * 11.7, across);
        // Broad ribs, narrow valley floors.
        height += steep * amplitude * e.x;
        gradient += steep * amplitude * e.yz / wavelength;
        flow = slope + gradient * 1.4;
        wavelength *= 0.52;
        amplitude *= 0.50;
    }

    // Wind drifts: rounded mounds with crests stretched across the wind, on all snow.
    float calm = lerp(1.0, 0.45, steep);
    AddDrift(map, 88.0, 5.0 * calm, 0.75, false, height, gradient);
    AddDrift(map, 37.0, 2.3 * calm, 0.60, true, height, gradient);
    AddDrift(map, 15.0, 0.75, 0.65, true, height, gradient);
    AddDrift(map, 6.5, 0.20, 0.80, false, height, gradient);

    float relief = clamp(height / 4.5, -1.0, 1.0);
    float crest = clamp(-hollow * 0.75 + relief * 0.78, -1.0, 1.0);
    return float4(gradient, crest, relief);
}

#endif
