// Groomed trail surface (Step 3.5), drawn on the ribbon mesh that TrailRibbon drapes over the terrain.
//
// Placeholder look in the art-direction palette (D24, D29): lit like Terrain Snow (warm sun, cool blue
// shade, same contrast) but with smooth normals, so the groomed run reads calmer than the faceted
// natural snow around it; faint lengthwise groomer-pass bands and corduroy (faded out where a pixel
// covers more than a stripe, so they never shimmer at distance); slightly darker soft edges.
// uv0 = (0..1 left to right, meters along the trail); uv1 = (meters from the left edge, trail width).
// The mesh floats 8 cm above the terrain; Offset pulls it a little further toward the
// camera in depth so it never fights the terrain (no flicker). _Tint colors the whole surface (the
// draft preview uses a cool tint).
Shader "ChairliftCo/Trail Ribbon"
{
    Properties
    {
        _GroomedColor ("Groomed snow color", Color) = (1.0, 1.0, 1.0, 1)
        _ShadeColor ("Shade color (blue shadows)", Color) = (0.56, 0.66, 0.88, 1)
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Contrast ("Light contrast", Range(1, 4)) = 1.6
        _PassWidth ("Groomer pass width (m)", Range(1, 10)) = 4.5
        _PassStrength ("Pass band strength", Range(0, 0.2)) = 0.035
        _CorduroySpacing ("Corduroy spacing (m)", Range(0.05, 2)) = 0.3
        _CorduroyStrength ("Corduroy strength", Range(0, 0.2)) = 0.04
        _EdgeWidth ("Soft edge width (m)", Range(0, 5)) = 1.2
        _EdgeDarkening ("Edge darkening", Range(0, 0.5)) = 0.12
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
            float _PassWidth;
            half _PassStrength;
            float _CorduroySpacing;
            half _CorduroyStrength;
            float _EdgeWidth;
            half _EdgeDarkening;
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
                float toEdge = max(0.0, min(across, input.across.y - across));

                half shade = 1.0h;
                shade += (Stripes(across, _PassWidth * 2.0) - 0.5h) * 2.0h * _PassStrength;
                shade += (Stripes(across, _CorduroySpacing) - 0.5h) * 2.0h * _CorduroyStrength;
                shade -= _EdgeDarkening * (half)(1.0 - smoothstep(0.0, max(_EdgeWidth, 1e-3), toEdge));
                half3 albedo = _GroomedColor.rgb * _Tint.rgb * shade;

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half lambert = pow(saturate(dot(normal, light.direction)), _Contrast);
                half sun = lambert * light.shadowAttenuation;
                half3 color = albedo * lerp(_ShadeColor.rgb, light.color, sun);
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
