// Shared noise for the snow shaders. Integer hashing, so it is exact far from the origin and the same on every GPU.
#ifndef CHAIRLIFT_SNOW_NOISE_INCLUDED
#define CHAIRLIFT_SNOW_NOISE_INCLUDED

uint SnowHash(uint x)
{
    x ^= x >> 16; x *= 0x7feb352du;
    x ^= x >> 15; x *= 0x846ca68bu;
    x ^= x >> 16;
    return x;
}

uint SnowHash2(int2 c) { return SnowHash((uint)c.x * 1597334677u ^ SnowHash((uint)c.y * 3812015801u + 7u)); }

// Two values in [0, 1) for a cell.
float2 Hash2(int2 c)
{
    uint h = SnowHash2(c);
    return float2(h & 0xFFFFu, h >> 16) / 65536.0;
}

float2 NoiseGradient(int2 cell)
{
    float a = (SnowHash2(cell) & 0xFFFFu) * (6.2831853 / 65536.0);
    return float2(cos(a), sin(a));
}

// Gradient noise with its derivatives: (value in about [-0.7, 0.7], d/dx, d/dy).
float3 Noised(float2 p)
{
    float2 fi = floor(p);
    int2 i = (int2)fi;
    float2 f = p - fi;
    float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float2 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
    float2 ga = NoiseGradient(i), gb = NoiseGradient(i + int2(1, 0)), gc = NoiseGradient(i + int2(0, 1)), gd = NoiseGradient(i + int2(1, 1));
    float va = dot(ga, f), vb = dot(gb, f - float2(1, 0)), vc = dot(gc, f - float2(0, 1)), vd = dot(gd, f - float2(1, 1));
    float k = va - vb - vc + vd;
    float v = va + u.x * (vb - va) + u.y * (vc - va) + u.x * u.y * k;
    float2 d = ga + u.x * (gb - ga) + u.y * (gc - ga) + u.x * u.y * (ga - gb - gc + gd) + du * (u.yx * k + float2(vb, vc) - va);
    return float3(v, d);
}

// Adds a layer of drifts `scale` meters across and `amp` meters high; `stretch` below 1 lengthens them across the
// wind (which blows along map north-east); `ridged` gives them rounded crests.
void AddDrift(float2 map, float scale, float amp, float stretch, bool ridged, inout float height, inout float2 gradient)
{
    const float2 wind = float2(0.6, 0.8), cross = float2(-0.8, 0.6);
    float2 q = float2(dot(map, wind), dot(map, cross) * stretch) / scale + scale * 0.137;
    float3 n = Noised(q);
    float v = n.x;
    float2 d = (n.y * wind + n.z * stretch * cross) / scale;
    if (ridged)
    {
        const float e = 0.10;
        float soft = sqrt(v * v + e * e);
        d = -(v / soft) * d;
        v = 0.35 - soft;
    }
    height += amp * v;
    gradient += amp * d;
}

// A crag facet: the nearest of the jittered cell centers gives every fragment of a cell the same random tilt.
// Returns (tilt east, tilt north, random value of the cell, distance to the cell border 0..~1).
float4 Crag(float2 p)
{
    float2 fi = floor(p), f = p - fi;
    int2 cell = (int2)fi;
    float best = 1e9, second = 1e9;
    int2 owner = cell;
    for (int j = -1; j <= 1; j++)
    for (int i = -1; i <= 1; i++)
    {
        float2 d = f - float2(i, j) - Hash2(cell + int2(i, j));
        float s = dot(d, d);
        if (s < best) { second = best; best = s; owner = cell + int2(i, j); }
        else if (s < second) second = s;
    }
    float2 h = Hash2(owner + int2(913, 477));
    float2 g = Hash2(owner - int2(271, 659));
    return float4((h - 0.5) * 2.0, g.x, sqrt(second) - sqrt(best));
}

#endif
