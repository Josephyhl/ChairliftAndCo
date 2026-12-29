// Clear-day sky (Step 2.6, art direction D24): a vertical gradient from a pale horizon to a deeper
// zenith blue, a soft glow and disc around the sun (the main light), and below the horizon the same pale
// haze color as the distance fog, so the edge of the map fades into the sky instead of a dark ground.
Shader "ChairliftCo/Sky Gradient"
{
    Properties
    {
        _ZenithColor ("Zenith color", Color) = (0.30, 0.52, 0.86, 1)
        _HorizonColor ("Horizon color", Color) = (0.78, 0.86, 0.96, 1)
        _GroundColor ("Below-horizon color", Color) = (0.80, 0.86, 0.94, 1)
        _GradientPower ("Gradient power (lower = blue reaches further down)", Range(0.1, 2)) = 0.55
        _SunColor ("Sun color", Color) = (1.0, 0.96, 0.86, 1)
        _SunSizeDegrees ("Sun disc radius (degrees)", Range(0.1, 5)) = 1.4
        _SunGlow ("Sun glow strength", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "SkyGradient"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Winter.hlsl"
            #include "WinterSky.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half _GradientPower;
                half4 _SunColor;
                half _SunSizeDegrees;
                half _SunGlow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.direction);
                if (_WinterSky.a > 0.0h) return half4(SkyOfTheHour(dir, _GradientPower), 1.0h);
                float up = dir.y;
                half3 color = up >= 0.0
                    ? lerp(_HorizonColor.rgb, _ZenithColor.rgb, (half)pow(saturate(up), _GradientPower))
                    : lerp(_HorizonColor.rgb, _GroundColor.rgb, (half)saturate(-up * 8.0));

                float sunLength = length(_MainLightPosition.xyz);
                if (sunLength > 1e-4) // no main light, no sun
                {
                    float d = dot(dir, _MainLightPosition.xyz / sunLength);
                    float cosSize = cos(radians(_SunSizeDegrees));
                    float disc = smoothstep(cosSize - 0.0004, cosSize + 0.0004, d);
                    float glow = pow(saturate(d), 48.0) * _SunGlow;
                    color = lerp(color, _SunColor.rgb, (half)saturate(glow + disc));
                }
                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }
}
