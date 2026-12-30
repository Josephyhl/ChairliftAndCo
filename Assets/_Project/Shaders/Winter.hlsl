// What a winter does to the look of the mountain (M10 art): the light of the hour, natural snow coming and going, the
// surface of every trail segment, fresh grooming, wet ground, lamps at night and the snow map views.
//
// Everything here is a global set by Runtime/Winter. A global that nobody sets is zero, and with all of them zero every
// function gives back what the shaders drew before M10: a clear day in deep winter. Nothing feeds the simulation.
#ifndef CHAIRLIFT_WINTER_INCLUDED
#define CHAIRLIFT_WINTER_INCLUDED

half4 _WinterSky;       // rgb: skylight against a clear day's, a: 1 = set
half4 _WinterLook;      // x: lamps lit 0-1, y: wet 0-1, z: light of the hour on self-lit faces, w: seconds for slow motion
float4 _WinterSnow;     // x: 1 = natural depth set, y: map size (m), z: 1 = trail segments set, w: texels of the trail map
float4 _WinterTable;    // x: segments a row holds, y: rows, z: strength of the depth view on open ground, w: 1 = grooming trace set
float4 _WinterDepthTop; // x: depth (cm) at the end of the ramp

TEXTURE2D(_WinterDepth);    // natural snow: r depth (cm), g how much of the ground it covers (0-1)
TEXTURE2D(_WinterTrails);   // r: row of the trail (0 none), g: segment coordinate / 256, b: meters right of its centerline / 128 + 0.5, a: meters to its nearer end / 64
TEXTURE2D(_WinterSegments); // four rows a trail: (depth cm, segment m, groomed, hardpack), (icy, slush, thin, moguls), map view color, (half its width m, 0, 0, 0)
TEXTURE2D(_WinterTrace);    // 1 where a groomer has just been
TEXTURE2D(_WinterRamp);     // colors of the depth view
Texture2D<float> _LampCells; // which lamps reach a cell of the ground, one bit each

// ---- Light ----

half3 SkyLight(half3 shade) { return shade * lerp(1.0h, _WinterSky.rgb, _WinterSky.a); }

// Sunlight never falls below the skylight: at dusk the sun keeps its color, fades into the shade and the moon comes up, without
// lit slopes going black in between.
half3 SunLight(half3 sun, half3 shade)
{
    if (_WinterSky.a <= 0.0h) return sun;
    const half3 weigh = half3(0.2126h, 0.7152h, 0.0722h);
    half ratio = dot(sun, weigh) / max(dot(shade, weigh), 1e-3h);
    return lerp(shade, sun * max(1.0h, 1.0h / max(ratio, 1e-2h)), smoothstep(0.10h, 0.85h, ratio));
}

#define WINTER_LAMPS 24
#define WINTER_LAMP_CELLS 64
float _LampCount;
float4 _LampGrid;                // xy: corner of the lit part of the world (m), z: cells per meter
float4 _LampPlace[WINTER_LAMPS]; // position, reach (m)
float4 _LampLight[WINTER_LAMPS]; // color, cosine of the cone's edge (-2: all round)
float4 _LampAim[WINTER_LAMPS];   // direction of the cone, cosine of its bright middle

half3 LampLight(float3 positionWS, half3 normalWS)
{
    half3 sum = 0.0h;
    float2 cell = (positionWS.xz - _LampGrid.xy) * _LampGrid.z;
    if (any(cell < 0.0) || any(cell >= WINTER_LAMP_CELLS)) return sum;
    // Most of the mountain has no lamp near it, and no spot has all of them.
    for (uint left = (uint)_LampCells.Load(int3((int2)cell, 0)); left != 0u; left &= left - 1u)
    {
        uint i = firstbitlow(left);
        float3 to = _LampPlace[i].xyz - positionWS;
        float reach = _LampPlace[i].w, squared = dot(to, to);
        float near = saturate(1.0 - squared / (reach * reach));
        if (near <= 0.0) continue;
        to *= rsqrt(max(squared, 1e-4));
        float light = near * near * saturate(0.45 + 0.55 * dot((float3)normalWS, to));
        if (_LampLight[i].w > -1.5) light *= smoothstep(_LampLight[i].w, _LampAim[i].w, dot(-to, _LampAim[i].xyz));
        sum += (half3)(_LampLight[i].rgb * light);
    }
    return sum;
}

// ---- Natural snow ----

float2 WinterMap(float3 positionWS) { return positionWS.xz + 0.5 * _WinterSnow.y; }

float2 NaturalSnow(float2 map) { return SAMPLE_TEXTURE2D_LOD(_WinterDepth, sampler_LinearClamp, map / _WinterSnow.y, 0).rg; }

// How much of the snow that lies on trees, rocks and roofs is there, for vertices marked as snow. Patchy from thing to thing.
half SnowOnThings(float3 positionWS)
{
    if (_WinterSnow.x < 0.5) return 1.0h;
    float2 map = WinterMap(positionWS);
    float2 cell = floor(map / 6.0);
    float uneven = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
    float2 snow = NaturalSnow(map);
    return (half)(smoothstep(1.0 + 5.0 * uneven, 9.0 + 9.0 * uneven, snow.x) * saturate(2.0 * snow.y));
}

#endif
