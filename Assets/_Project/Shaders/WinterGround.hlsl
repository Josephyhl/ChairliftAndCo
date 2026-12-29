// The mountain's surface through the winter, for the terrain shader (M10 art): ground under breaking snow, and the seven
// conditions of the trails. Needs Winter.hlsl and SnowNoise.hlsl.
#ifndef CHAIRLIFT_WINTER_GROUND_INCLUDED
#define CHAIRLIFT_WINTER_GROUND_INCLUDED

// Shares of the seven conditions on a spot of a run; they add up to 1.
struct RunSnow
{
    float own;      // 1 on a trail that has segments, 0 off them
    float depth;    // cm
    float meters;   // length of a segment
    float powder, groomed, hardpack, icy, slush, thin, moguls;
    half4 view;     // color of the map view and its strength
};

float FinerThan(float footprint, float size) { return 1.0 - saturate(footprint / size * 3.0 - 0.35); }

void AddSegment(inout RunSnow s, float2 cell, float weight, float stray)
{
    float row = round(cell.x * 65535.0);
    if (row < 0.5 || weight <= 0.0) return; // off the trails
    // Two segments meet in an uneven front some fifteen meters deep instead of on a line.
    float at = cell.y * 256.0 + stray - 0.5, whole = floor(at);
    float2 u = float2((whole + smoothstep(0.32, 0.68, at - whole) + 0.5) / _WinterTable.x, (3.0 * (row - 1.0) + 0.5) / _WinterTable.y);
    float step_ = 1.0 / _WinterTable.y;
    float4 a = SAMPLE_TEXTURE2D_LOD(_WinterSegments, sampler_LinearClamp, u, 0);
    float4 b = SAMPLE_TEXTURE2D_LOD(_WinterSegments, sampler_LinearClamp, u + float2(0, step_), 0);
    half4 c = (half4)SAMPLE_TEXTURE2D_LOD(_WinterSegments, sampler_LinearClamp, u + float2(0, 2.0 * step_), 0);
    s.own += weight;
    s.depth += weight * a.x;
    s.meters += weight * a.y;
    s.groomed += weight * a.z;
    s.hardpack += weight * a.w;
    s.icy += weight * b.x;
    s.slush += weight * b.y;
    s.thin += weight * b.z;
    s.moguls += weight * b.w;
    s.view += (half)weight * c;
}

RunSnow RunSnowAt(float2 map)
{
    RunSnow s = (RunSnow)0;
    s.groomed = 1.0;
    if (_WinterSnow.z < 0.5) return s;
    s.groomed = 0.0;
    // Where one trail's snow meets another's, the border wanders instead of following the texels of the map.
    float2 wander = map + 2.4 * Noised(map / 9.0 + 2.3).yz + 0.9 * Noised(map / 3.1 + 8.8).yz;
    float2 p = wander / _WinterSnow.y * _WinterSnow.w - 0.5, fl = floor(p), f = p - fl;
    int last = (int)_WinterSnow.w - 1;
    int2 i = (int2)fl;
    float2 a = LOAD_TEXTURE2D(_WinterTrails, clamp(i, 0, last)).rg, b = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(1, 0), 0, last)).rg;
    float2 c = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(0, 1), 0, last)).rg, d = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(1, 1), 0, last)).rg;
    if (a.x + b.x + c.x + d.x <= 0.0) { s.groomed = 1.0; return s; }
    float stray = 0.42 * Noised(map / 21.0 + 1.7).x + 0.20 * Noised(map / 7.0 + 6.1).x;
    float4 w = float4((1.0 - f.x) * (1.0 - f.y), f.x * (1.0 - f.y), (1.0 - f.x) * f.y, f.x * f.y);
    if (a.x == b.x && a.x == c.x && a.x == d.x) AddSegment(s, float2(a.x, dot(w, float4(a.y, b.y, c.y, d.y))), 1.0, stray);
    else
    {
        AddSegment(s, a, w.x, stray);
        AddSegment(s, b, w.y, stray);
        AddSegment(s, c, w.z, stray);
        AddSegment(s, d, w.w, stray);
        float share = 1.0 / max(s.own, 1e-3);
        s.depth *= share; s.meters *= share; s.groomed *= share; s.hardpack *= share; s.icy *= share;
        s.slush *= share; s.thin *= share; s.moguls *= share; s.view *= (half)share;
        s.own = saturate(2.0 * s.own);
    }

    // Behind a groomer the corduroy is there before the segment is done.
    if (_WinterTable.w > 0.5)
    {
        float fresh = SAMPLE_TEXTURE2D_LOD(_WinterTrace, sampler_LinearClamp, map / _WinterSnow.y, 0).r;
        fresh = smoothstep(0.3, 0.7, fresh) * (1.0 - 0.8 * s.thin);
        float left = 1.0 - fresh;
        s.groomed = s.groomed * left + fresh;
        s.hardpack *= left; s.icy *= left; s.slush *= left; s.thin *= left; s.moguls *= left;
    }

    s.powder = saturate(1.0 - s.groomed - s.hardpack - s.icy - s.slush - s.thin - s.moguls);
    return s;
}

// The frame of the trail that has a spot, for what lies in rows on it; the mounds of MogulField stand in the same one.
struct RunFrame
{
    float across, along; // meters to the right of the centerline and down it
    float2 rightward;    // the way to the right on the map
    float clear_;        // 0 on the seam to another trail
};

RunFrame RunFrameAt(float2 map, float meters)
{
    RunFrame r;
    float2 p = map / _WinterSnow.y * _WinterSnow.w - 0.5, fl = floor(p), f = p - fl;
    int last = (int)_WinterSnow.w - 1;
    int2 i = (int2)fl;
    float3 c[4];
    c[0] = LOAD_TEXTURE2D(_WinterTrails, clamp(i, 0, last)).rgb;
    c[1] = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(1, 0), 0, last)).rgb;
    c[2] = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(0, 1), 0, last)).rgb;
    c[3] = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(1, 1), 0, last)).rgb;
    float w[4] = { (1.0 - f.x) * (1.0 - f.y), f.x * (1.0 - f.y), (1.0 - f.x) * f.y, f.x * f.y };
    float slot = c[(f.x > 0.5 ? 1 : 0) + (f.y > 0.5 ? 2 : 0)].x, share = 0.0;
    float2 sum = 0.0;
    for (int k = 0; k < 4; k++)
        if (c[k].x == slot) { sum += w[k] * c[k].yz; share += w[k]; }
    sum /= max(share, 1e-4);
    r.along = sum.x * 256.0 * meters;
    r.across = (sum.y - 0.5) * 128.0;
    float2 right = float2(lerp(c[1].z - c[0].z, c[3].z - c[2].z, f.y), lerp(c[2].z - c[0].z, c[3].z - c[1].z, f.x));
    r.rightward = right / max(length(right), 1e-6);
    r.clear_ = smoothstep(0.5, 1.0, share);
    return r;
}

// Share of the ground under `t` of a full cover (0 bare, 1 closed): hollows fill first, crests blow free, the rest breaks up unevenly.
float Covered(float t, float2 map, float crest, float footprint)
{
    if (t >= 1.0) return 1.0;
    if (t <= 0.0) return 0.0;
    float uneven = 0.55 * Noised(map / 41.0).x + 0.42 * Noised(map / 14.0 + 4.0).x;
    float fine = FinerThan(footprint, 4.6), finer = FinerThan(footprint, 1.5);
    if (fine > 0.0) uneven += 0.34 * Noised(map / 4.6 + 9.0).x * fine;
    if (finer > 0.0) uneven += 0.22 * Noised(map / 1.5 + 2.0).x * finer;
    float edge = clamp(0.5 + uneven + 0.30 * crest, 0.07, 0.93);
    return smoothstep(edge - 0.07, edge + 0.07, t);
}

// Grass, soil and stones in flat patches, like the facets of the trees and crags. `steep` 0 level to 1 steep, `worn` 1 on runs.
half3 Ground(float2 map, float steep, float worn, float footprint, inout float2 gradient)
{
    float4 field = Crag(map / 19.0), patch_ = Crag(map / 6.3 + 5.0);
    float near = FinerThan(footprint, 6.3);
    float dry = saturate(0.5 + 0.9 * Noised(map / 120.0 + 3.0).x + 0.35 * (field.z - 0.5));
    half3 grass = lerp(half3(0.108, 0.150, 0.052), half3(0.262, 0.222, 0.098), (half)dry);
    grass = lerp(grass, half3(0.215, 0.205, 0.092), (half)(0.55 * worn)); // mown
    half3 soil = lerp(half3(0.150, 0.098, 0.062), half3(0.215, 0.160, 0.112), (half)patch_.z);
    float bare = 0.62 * Noised(map / 17.0 + 8.0).x;
    if (near > 0.0) bare += 0.40 * Noised(map / 5.0).x * near;
    float earth = smoothstep(0.24, 0.40, bare + 0.62 * steep + 0.10 * worn);
    half3 color = lerp(grass, soil, (half)earth);
    float stones = FinerThan(footprint, 2.7);
    if (stones > 0.0) color = lerp(color, half3(0.205, 0.185, 0.175), (half)(stones * smoothstep(0.40, 0.47, Noised(map / 2.7 + 13.0).x + 0.18 * steep)));
    color *= (half)(0.86 + 0.20 * field.z + 0.20 * (patch_.z - 0.5) * near);
    gradient += 0.10 * field.xy + 0.16 * patch_.xy * near;
    return color * (half)(1.0 - 0.30 * _WinterLook.y);
}

// Moguls: mounds in staggered rows across the run, packed until they meet in narrow troughs, each its own size and a little
// out of line. MogulField (C#) lays its near meshes on the same mounds.
static const float2 MogulCell = float2(3.6, 4.4); // meters across and along
float MogulHeight(float across, float along, out float2 slope)
{
    float2 p = float2(across, along) / MogulCell;
    float row = floor(p.y);
    float best = 0.0;
    slope = 0.0;
    for (int j = -1; j <= 1; j++)
    {
        float r = row + j, shift = frac(0.5 * r) > 0.25 ? 0.5 : 0.0;
        float column = floor(p.x - shift);
        for (int i = -1; i <= 1; i++)
        {
            int2 cell = int2((int)(column + i), (int)r);
            float2 stray = Hash2(cell), size = Hash2(cell + int2(57, 131));
            float2 center = float2(column + i + 0.5 + shift + 0.50 * (stray.x - 0.5), r + 0.5 + 0.46 * (stray.y - 0.5));
            float2 d = (p - center) * MogulCell, radius = float2(2.35, 2.95) * (0.86 + 0.30 * size.x), q = d / radius;
            float tall = 0.46 + 0.26 * size.y, height = tall * (1.0 - dot(q, q));
            if (height <= best) continue;
            best = height;
            slope = -2.0 * tall * q / radius;
        }
    }
    return best;
}

#endif
