// The sky through day and night (M10 art, Runtime/Winter/SkyCycle): a gradient of the hour, the glow around a low sun, the
// sun's and the moon's disc, stars, and all of it drawn over by cloud.
#ifndef CHAIRLIFT_WINTER_SKY_INCLUDED
#define CHAIRLIFT_WINTER_SKY_INCLUDED

half4 _SkyZenith;   // color, a: how much cloud hides sun, moon and stars
half4 _SkyHorizon;  // color, a: stars
half4 _SkyGlow;     // color around the sun low in the sky, a: strength
float4 _SkySun;     // direction, disc 0-1
float4 _SkyMoon;    // direction, disc 0-1

half3 SkyOfTheHour(float3 dir, float power)
{
    float up = dir.y;
    half3 color = up >= 0.0 ? lerp(_SkyHorizon.rgb, _SkyZenith.rgb, (half)pow(saturate(up), power)) : _SkyHorizon.rgb;
    half clear_ = 1.0h - _SkyZenith.a;

    float side = dot(normalize(dir.xz + 1e-5), normalize(_SkySun.xz + 1e-5)) * 0.5 + 0.5;
    float band = side * side * side * exp(-abs(up) * 4.5) * _SkyGlow.a;
    color = lerp(color, _SkyGlow.rgb, (half)saturate(band));

    if (_SkyHorizon.a > 0.0h && up > 0.0)
    {
        float3 q = dir * 70.0, cell = floor(q);
        float3 h = frac(sin(float3(dot(cell, float3(127.1, 311.7, 74.7)), dot(cell, float3(269.5, 183.3, 246.1)), dot(cell, float3(113.5, 271.9, 124.6)))) * 43758.5453);
        float d = length(q - cell - 0.2 - 0.6 * h);
        float size = max(0.045 + 0.055 * h.x * h.x, length(fwidth(q)) * 0.55);
        color += (half)(smoothstep(size, 0.35 * size, d) * step(0.80, h.y) * (0.35 + 0.65 * h.z) * saturate(up * 5.0)) * _SkyHorizon.a * clear_;
    }

    float sun = dot(dir, _SkySun.xyz), moon = dot(dir, _SkyMoon.xyz);
    float disc = smoothstep(cos(radians(1.5)) - 0.0004, cos(radians(1.5)) + 0.0004, sun);
    color = lerp(color, max(_SkyGlow.rgb, half3(1.0, 0.93, 0.78)), (half)(saturate(disc + 0.30 * pow(saturate(sun), 48.0)) * _SkySun.w) * clear_);
    float full = smoothstep(cos(radians(1.25)) - 0.0003, cos(radians(1.25)) + 0.0003, moon);
    color = lerp(color, half3(0.86, 0.91, 1.0), (half)(saturate(full + 0.16 * pow(saturate(moon), 160.0)) * _SkyMoon.w) * clear_);
    return color;
}

#endif
