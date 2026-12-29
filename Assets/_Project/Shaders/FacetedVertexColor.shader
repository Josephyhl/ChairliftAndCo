// Flat, vertex-colored props such as conifers (Step 2.3). Meshes carry one normal per face, so each
// face is lit evenly. Lighting matches the snow: sunlit faces take the main light's color, faces turned
// away and cast shadows fall to a cool blue shade (art direction: "blue shadows"). Vertex colors are
// linear; vertex alpha below 1 makes a face partly self-lit (sign panels, Step 3.9). Casts and receives main-light shadows.
Shader "ChairliftCo/Faceted Vertex Color"
{
    Properties
    {
        _ShadeColor ("Shade color (blue shadows)", Color) = (0.56, 0.66, 0.88, 1)
        _Tint ("Tint", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Winter.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ShadeColor;
            half4 _Tint;
        CBUFFER_END

        // Ropes and thin poles carry (radius in meters, least width in pixels) in a second UV set: where they would be
        // thinner on screen they are widened about their own axis, so they stay a line instead of breaking into dots.
        // Meshes without that UV set read zero and are drawn as they are.
        float3 KeepVisible(float3 positionWS, float3 normalWS, float2 thin)
        {
            if (thin.y <= 0.0) return positionWS;
            float metersPerPixel = 2.0 * abs(TransformWorldToHClip(positionWS).w) / (_ScreenParams.y * abs(UNITY_MATRIX_P._m11));
            return positionWS + normalWS * max(0.0, 0.5 * thin.y * metersPerPixel - thin.x);
        }

        // The share of its drawn width such a line really covers: 1 at its true width.
        half ThinCoverage(float3 positionWS, float2 thin)
        {
            if (thin.y <= 0.0) return 1.0h;
            float metersPerPixel = 2.0 * abs(TransformWorldToHClip(positionWS).w) / (_ScreenParams.y * abs(UNITY_MATRIX_P._m11));
            return (half)saturate(2.0 * thin.x / max(thin.y * metersPerPixel, 1e-4));
        }

        // Snow on tree boughs (marked with a negative y in the second UV set) turns to deep green where a bough is
        // smaller than a pixel: a far forest keeps its dark mass and does not flicker as the camera moves.
        half3 SinkFarSnow(half3 color, float3 positionWS, float2 mark)
        {
            if (mark.y >= 0.0 || mark.y < -1.5) return color;
            float metersPerPixel = 2.0 * abs(TransformWorldToHClip(positionWS).w) / (_ScreenParams.y * abs(UNITY_MATRIX_P._m11));
            return lerp(color, half3(0.045h, 0.100h, 0.082h), (half)(0.78 * smoothstep(0.35, 1.7, metersPerPixel)));
        }
        // Snow lying on things goes with the winter (M10): marked -1 on trees, -2 on rocks, -3 on roofs, -4 on the ground.
        half3 Thaw(half3 color, float3 positionWS, float mark)
        {
            if (mark >= 0.0 || _WinterSnow.x < 0.5) return color;
            half3 under = mark > -1.5 ? half3(0.050, 0.122, 0.066) : mark > -2.5 ? half3(0.200, 0.155, 0.135) : mark > -3.5 ? half3(0.120, 0.105, 0.105) : half3(0.200, 0.175, 0.095);
            return lerp(under, color, SnowOnThings(positionWS));
        }

        // The share a face is lit by itself (vertex alpha). By night signs dim with the sky, lamps and lit windows burn
        // brighter, and dark glass has the light on behind it.
        half3 WithOwnLight(half3 own, half share, half3 lit)
        {
            if (_WinterSky.a > 0.0h)
            {
                half lamp = own.r > 1.6h * own.b ? smoothstep(0.62h, 0.46h, share) : 0.0h;
                half window = share < 0.9h && share > 0.7h && own.b < 0.4h ? _WinterLook.x : 0.0h;
                own = lerp(own * lerp(_WinterLook.z, 1.0h + 0.9h * _WinterLook.x, lamp), half3(1.15h, 0.62h, 0.23h), 0.8h * window);
                share *= 1.0h - 0.75h * max(window, lamp * _WinterLook.x);
            }
            return lerp(own, lit, share);
        }
        ENDHLSL

        Pass
        {
            Name "FacetedVertexColor"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 thin : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half fogFactor : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 positionWS = KeepVisible(TransformObjectToWorld(input.positionOS.xyz), output.normalWS, input.thin);
                output.positionHCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.color = input.color;
                // A widened line lets the pale mountain behind it through, as a line thinner than a pixel would.
                output.color.rgb = lerp(half3(0.27h, 0.34h, 0.47h), output.color.rgb, 0.45h + 0.55h * ThinCoverage(positionWS, input.thin));
                output.color.rgb = SinkFarSnow(Thaw(output.color.rgb, positionWS, input.thin.y), positionWS, input.thin);
                output.fogFactor = ComputeFogFactor(output.positionHCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half sun = saturate(dot(normalize(input.normalWS), light.direction)) * light.shadowAttenuation;
                half3 sky = SkyLight(_ShadeColor.rgb);
                half3 light_ = lerp(sky, SunLight(light.color, sky), sun);
                if (_LampCount > 0.0) light_ += LampLight(input.positionWS, normalize(input.normalWS));
                half3 lit = input.color.rgb * _Tint.rgb * light_;
                // Vertex alpha = share of scene lighting; the rest is the face's own color. Trees use 1;
                // sign faces use less so their white and colors stay legible in shade (reflective signs).
                half3 color = WithOwnLight(input.color.rgb * _Tint.rgb, input.color.a, lit);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 ShadowVert(ShadowAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirection = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirection = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return positionCS;
            }

            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 thin : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 DepthVert(DepthAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformWorldToHClip(KeepVisible(TransformObjectToWorld(input.positionOS.xyz), TransformObjectToWorldNormal(input.normalOS), input.thin));
            }

            half DepthFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
