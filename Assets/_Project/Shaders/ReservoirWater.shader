// Water of the snowmaking reservoirs (M10 art): calm facets that give back the sky of the hour, freezing over from the shore.
// Lit like everything else; no reflections are rendered.
Shader "ChairliftCo/Winter/Reservoir Water"
{
    Properties
    {
        _ShadeColor ("Shade color", Color) = (0.56, 0.66, 0.88, 1)
        _Deep ("Deep water", Color) = (0.10, 0.30, 0.40, 1)
        _Shallow ("Water at the shore", Color) = (0.20, 0.46, 0.52, 1)
        _Ice ("Ice", Color) = (0.70, 0.83, 0.92, 1)
        [PerRendererData] _Frozen ("Frozen", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _ShadeColor;
            half4 _Deep;
            half4 _Shallow;
            half4 _Ice;
            half _Frozen;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ReservoirWater"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "SnowNoise.hlsl"
            #include "Winter.hlsl"

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 shore : TEXCOORD1; // 0 in the middle, 1 at the shore; radius in meters
                half fogFactor : TEXCOORD2;
            };

            Varyings Vert(float4 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                output.shore = uv;
                output.fogFactor = ComputeFogFactor(output.positionHCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.positionWS.xz;
                float footprint = max(length(ddx(p)), length(ddy(p)));
                float fine = 1.0 - saturate(footprint / 2.2 * 2.0 - 0.3);
                float time = _WinterLook.w;
                float3 swell = Noised(p / 5.0 + float2(0.09, 0.05) * time), ripple = Noised(p / 1.7 - float2(0.12, 0.16) * time);
                float2 slope = 0.05 * swell.yz + 0.055 * fine * ripple.yz;

                float edge = (1.0 - input.shore.x) * input.shore.y; // meters to the shore
                float ice = saturate(_Frozen * 1.25 - edge / input.shore.y + 0.20 * Noised(p / 4.0 + 3.0).x);
                ice = smoothstep(0.10, 0.16, ice);
                slope *= 1.0 - 0.9 * ice;

                half3 normal = normalize(half3(-slope.x, 1.0, -slope.y));
                float3 toCamera = normalize(GetCameraPositionWS() - input.positionWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 sky = SkyLight(_ShadeColor.rgb);
                half sun = saturate(dot(normal, light.direction)) * light.shadowAttenuation;
                half3 lit = lerp(sky, SunLight(light.color, sky), sun);

                half3 body = lerp(_Shallow.rgb, _Deep.rgb, (half)saturate(edge / 4.5));
                half3 frozen = _Ice.rgb * (half)(0.92 + 0.14 * Crag(p / 2.6).z);
                half3 color = lerp(body, frozen, (half)ice) * lit;
                if (_LampCount > 0.0) color += lerp(body, frozen, (half)ice) * LampLight(input.positionWS, normal);
                float grazing = pow(1.0 - saturate(dot((float3)normal, toCamera)), 4.0);
                color = lerp(color, SkyLight(half3(0.62, 0.76, 0.95)), (half)((0.10 + 0.50 * grazing) * (1.0 - 0.75 * ice)));
                float mirror = pow(saturate(dot((float3)normal, normalize(toCamera + light.direction))), 220.0);
                color += light.color * (half)(0.55 * mirror * (1.0 - 0.6 * ice)) * light.shadowAttenuation;
                return half4(MixFog(color, input.fogFactor), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
