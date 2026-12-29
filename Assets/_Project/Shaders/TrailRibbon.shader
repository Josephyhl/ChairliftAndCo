// Groomed trail surface (Step 3.5), drawn on the ribbon mesh that TrailRibbon drapes over the terrain.
//
// Placeholder look in the art-direction palette (D24, D29): lit like Terrain Snow (warm sun, cool blue
// shade, same contrast) but with smooth normals, so the groomed run reads calmer than the faceted
// natural snow around it; faint lengthwise groomer-pass bands and corduroy (faded out where a pixel
// covers more than a stripe, so they never shimmer at distance); slightly darker soft edges.
// uv0 = (0..1 left to right, meters along the trail); uv1 = (meters from the left edge, trail width).
// Step 5.2 art pass (owner A6): corduroy is now relief in the lighting — fine ridges along the run whose
// slope tilts the normal across the trail (the across direction comes from screen derivatives of the
// across coordinate), so the stripes catch the low sun like real groomed snow; they fade to a slightly
// matte average where a stripe is under a pixel. The groomed surface is smooth and a touch brighter than
// the wind-sculpted snow around it.
// Clear boundary (owner A6, second reference): along both edges a groomer berm — a rounded lip
// _BermWidth wide that tilts the normal, so one edge catches the sun and the other falls in shade — and a
// thin edge line, at least about one and a half pixels wide at any distance, so the run's outline reads at every zoom.
// The mesh floats 8 cm above the terrain; Offset pulls it a little further toward the
// camera in depth so it never fights the terrain (no flicker). _Tint colors the whole surface (the
// draft preview uses a cool tint).
Shader "ChairliftCo/Trail Ribbon"
{
    Properties
    {
        _GroomedColor ("Groomed snow color", Color) = (1.0, 1.0, 1.0, 1)
        _ShadeColor ("Shade color (blue shadows)", Color) = (0.50, 0.59, 0.84, 1)
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Contrast ("Light contrast", Range(1, 4)) = 1.5
        _Wrap ("Soft light wrap", Range(0, 1)) = 0.12
        _PassWidth ("Groomer pass width (m)", Range(1, 10)) = 4.5
        _PassStrength ("Pass band strength", Range(0, 0.2)) = 0.04
        _CorduroySpacing ("Corduroy spacing (m)", Range(0.05, 2)) = 0.35
        _CorduroyStrength ("Corduroy strength", Range(0, 0.2)) = 0.05
        _CorduroyRelief ("Corduroy ridge slope", Range(0, 1.5)) = 0.45
        _EdgeWidth ("Soft edge width (m)", Range(0, 5)) = 1.5
        _EdgeDarkening ("Edge darkening", Range(0, 0.5)) = 0.06
        _BermWidth ("Groomer berm width (m)", Range(0, 4)) = 1.4
        _BermRelief ("Groomer berm slope", Range(0, 2)) = 0.9
        _EdgeLineWidth ("Edge line width (m, at least ~1 px)", Range(0, 2)) = 0.35
        _EdgeLine ("Edge line darkening", Range(0, 0.6)) = 0.25
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _GroomedColor;
            half4 _ShadeColor;
            half4 _Tint;
            half _Contrast;
            half _Wrap;
            half _CorduroyRelief;
            float _PassWidth;
            half _PassStrength;
            float _CorduroySpacing;
            half _CorduroyStrength;
            float _EdgeWidth;
            half _EdgeDarkening;
            float _BermWidth;
            half _BermRelief;
            float _EdgeLineWidth;
            half _EdgeLine;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "TrailRibbon"
            Tags { "LightMode" = "UniversalForward" }
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Winter.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 across : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 across : TEXCOORD2; // meters from the left edge, trail width
                half fogFactor : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.across = input.across;
                output.fogFactor = ComputeFogFactor(output.positionHCS.z);
                return output;
            }

            // Soft stripes of the given period in meters, faded to their mean when a pixel spans a period.
            half Stripes(float meters, float period)
            {
                float x = meters / period;
                float footprint = fwidth(x);
                half wave = (half)(0.5 + 0.5 * cos(6.2831853 * x));
                return lerp(wave, 0.5h, (half)saturate(footprint * 2.0 - 0.5));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normal = NormalizeNormalPerPixel(input.normalWS);
                float across = input.across.x;

                // Corduroy relief: ridges h = A cos(2π across / spacing). Surface gradient of `across` from
                // screen derivatives gives the across direction in world space.
                float3 dpx = ddx(input.positionWS), dpy = ddy(input.positionWS);
                float dax = ddx(across), day = ddy(across);
                float3 r1 = cross(dpy, (float3)normal), r2 = cross((float3)normal, dpx);
                float det = dot(dpx, r1);
                float3 gradAcross = abs(det) > 1e-12 ? (dax * r1 + day * r2) / det : 0.0;
                float x = across / _CorduroySpacing;
                float cordFade = 1.0 - saturate(fwidth(x) * 2.0 - 0.4);
                float slope = -_CorduroyRelief * sin(6.2831853 * x) * cordFade;
                float toEdge = max(0.0, min(across, input.across.y - across));

                // Groomer berm: h = sin(π d / W) over the outer W meters (d = distance to the nearer edge),
                // as a slope along `across` (+1 at the left edge where d = across, −1 at the right).
                float acrossFootprint = fwidth(across);
                if (_BermWidth > 0.0 && toEdge < _BermWidth)
                {
                    float bermFade = 1.0 - saturate(acrossFootprint / _BermWidth * 2.0 - 0.5);
                    float dSide = across < 0.5 * input.across.y ? 1.0 : -1.0;
                    slope += _BermRelief * cos(3.14159265 * toEdge / _BermWidth) * dSide * bermFade;
                }

                float3 tilt = -slope * gradAcross; // across is in meters, so gradAcross is a unit vector across the trail
                normal = normalize(normal + (half3)(tilt - dot(tilt, (float3)normal) * (float3)normal));

                half shade = 1.0h;
                shade += (Stripes(across, _PassWidth * 2.0) - 0.5h) * 2.0h * _PassStrength;
                shade += (Stripes(across, _CorduroySpacing) - 0.5h) * 2.0h * _CorduroyStrength;
                shade -= _EdgeDarkening * (half)(1.0 - smoothstep(0.0, max(_EdgeWidth, 1e-3), toEdge));
                // Edge line: never thinner than about one pixel, so the outline stays at a distance.
                float lineWidth = max(_EdgeLineWidth, 1.6 * acrossFootprint);
                shade -= _EdgeLine * (half)(1.0 - smoothstep(0.5 * lineWidth, lineWidth, toEdge));
                half3 albedo = _GroomedColor.rgb * _Tint.rgb * shade;

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half ndl = (half)((dot(normal, light.direction) + _Wrap) / (1.0 + _Wrap));
                half lambert = pow(saturate(ndl), _Contrast);
                half sun = lambert * light.shadowAttenuation;
                half3 sky = SkyLight(_ShadeColor.rgb);
                half3 color = albedo * lerp(sky, SunLight(light.color, sky), sun);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            float4 DepthVert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half DepthFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
