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
    float stray; // how far the fronts between segments wander here
    half4 view;     // color of the map view and its strength
};

float FinerThan(float footprint, float size) { return 1.0 - saturate(footprint / size * 3.0 - 0.35); }

// Where the table has a trail (`row`, from 1) at a segment coordinate / 256. Two segments meet in an uneven front some fifteen
// meters deep instead of on a line.
float2 SegmentAt(float row, float coordinate, float stray)
{
    float at = coordinate * 256.0 + stray - 0.5, whole = floor(at);
    return float2((whole + smoothstep(0.32, 0.68, at - whole) + 0.5) / _WinterTable.x, (4.0 * (row - 1.0) + 0.5) / _WinterTable.y);
}

void AddSegment(inout RunSnow s, float2 cell, float weight, float stray)
{
    float row = round(cell.x * 65535.0);
    if (row < 0.5 || weight <= 0.0) return; // off the trails
    float2 u = SegmentAt(row, cell.y, stray);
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
    s.stray = stray;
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
    float2 cell;         // that trail in the table, and the segment coordinate / 256
    float clear_;        // 0 on the seam to another trail and at the ends of this one, where rows have no direction
};

RunFrame RunFrameAt(float2 map, float meters)
{
    RunFrame r;
    float2 p = map / _WinterSnow.y * _WinterSnow.w - 0.5, fl = floor(p), f = p - fl;
    int last = (int)_WinterSnow.w - 1;
    int2 i = (int2)fl;
    float4 c[4];
    c[0] = LOAD_TEXTURE2D(_WinterTrails, clamp(i, 0, last));
    c[1] = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(1, 0), 0, last));
    c[2] = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(0, 1), 0, last));
    c[3] = LOAD_TEXTURE2D(_WinterTrails, clamp(i + int2(1, 1), 0, last));
    float w[4] = { (1.0 - f.x) * (1.0 - f.y), f.x * (1.0 - f.y), (1.0 - f.x) * f.y, f.x * f.y };
    float slot = c[(f.x > 0.5 ? 1 : 0) + (f.y > 0.5 ? 2 : 0)].x, share = 0.0;
    float3 sum = 0.0;
    for (int k = 0; k < 4; k++)
        if (c[k].x == slot) { sum += w[k] * c[k].yzw; share += w[k]; }
    sum /= max(share, 1e-4);
    r.cell = float2(slot, sum.x);
    r.along = sum.x * 256.0 * meters;
    r.across = (sum.y - 0.5) * 128.0;
    float2 right = float2(lerp(c[1].z - c[0].z, c[3].z - c[2].z, f.y), lerp(c[2].z - c[0].z, c[3].z - c[1].z, f.x));
    r.rightward = right / max(length(right), 1e-6);
    r.clear_ = smoothstep(0.5, 1.0, share) * smoothstep(1.0, 9.0, sum.z * 64.0);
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

// How much of the frame's own trail is under moguls here, and half its width. Where trails meet, the snow's border wanders and the
// frame's does not: with the numbers of the one in the rows of the other, mounds would break into shards.
float MogulsOn(RunFrame r, float stray, out float half_)
{
    half_ = 0.0;
    float row = round(r.cell.x * 65535.0), step_ = 1.0 / _WinterTable.y;
    if (row < 0.5) return 0.0;
    float2 u = SegmentAt(row, r.cell.y, stray);
    half_ = SAMPLE_TEXTURE2D_LOD(_WinterSegments, sampler_LinearClamp, u + float2(0.0, 3.0 * step_), 0).x;
    return SAMPLE_TEXTURE2D_LOD(_WinterSegments, sampler_LinearClamp, u + float2(0.0, step_), 0).w * smoothstep(0.4, 2.2, half_ - abs(r.across));
}

// Moguls: soft humps of packed snow in loose groups, no two alike, with smooth snow between them and a winding line down the run
// that stays free. A hump is whole or not there: none is cut off at the edge of the run (`half_`, half its width). MogulField (C#)
// lays its near meshes on the same humps.
static const float2 MogulCell = float2(5.0, 6.2); // meters across and along; at most one hump in each
float MogulHeight(float across, float along, float half_, out float2 slope)
{
    float2 at = float2(across, along), p = at / MogulCell;
    float row = floor(p.y), total = 0.0;
    slope = 0.0;
    for (int j = -1; j <= 1; j++)
    {
        float r = row + j, shift = frac(0.5 * r) > 0.25 ? 0.5 : 0.0;
        float column = floor(p.x - shift);
        for (int i = -1; i <= 1; i++)
        {
            int2 cell = int2((int)(column + i), (int)r);
            float2 center = (float2(column + i + 0.5 + shift, r + 0.5) + 0.60 * (Hash2(cell) - 0.5)) * MogulCell, d = at - center;
            if (dot(d, d) > 30.0) continue;
            float2 size = Hash2(cell + int2(57, 131)), form = Hash2(cell + int2(211, 17));

            // Turned a little, bent, and steeper on the side down the run.
            float wide = 0.70 + 0.55 * size.y, bend = 0.05 * (form.y - 0.15) / wide, co, si;
            sincos(form.x - 0.5, si, co);
            float2 q = float2(d.x * co + d.y * si, d.y * co - d.x * si), radius = wide * float2(3.1 * (1.12 - 0.30 * form.y), 0.0);
            float x = q.x;
            q.y -= bend * x * x;
            radius.y = wide * (q.y > 0.0 ? 2.7 : 3.6);
            q /= radius;
            float left = 1.0 - dot(q, q);
            if (left <= 0.0) continue;

            float group = Noised(center / float2(15.0, 27.0) + float2(3.3, 8.1)).x + 0.22 + 0.50 * (size.x - 0.5);
            float tall = (0.20 + 0.26 * size.y) * smoothstep(0.0, 0.25, group) * smoothstep(1.2, 2.6, half_ - abs(center.x));
            if (tall <= 0.0) continue;
            if (half_ > 8.0)
            {
                float free = abs(center.x - 0.9 * half_ * Noised(float2(center.y / 31.0 + 0.4, 0.5)).x);
                tall *= lerp(1.0, smoothstep(2.0, 3.4, free), smoothstep(8.0, 13.0, half_));
            }

            total += tall * left * left;
            float2 fall = -4.0 * tall * left * q / radius;
            fall.x -= 2.0 * bend * x * fall.y;
            slope += float2(fall.x * co - fall.y * si, fall.x * si + fall.y * co);
        }
    }
    return total;
}

#endif
