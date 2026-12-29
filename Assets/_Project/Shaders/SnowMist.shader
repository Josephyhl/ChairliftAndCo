// Snowmaking mist and groomer spray (M10 art, Runtime/Winter/SnowMist): soft puffs flying out of a list of sources, computed
// from the vertex number alone. Lit by the hour's light and the nearest lamps, faded where they touch the ground.
Shader "ChairliftCo/Winter/Snow Mist"
{
    Properties
    {
        _ShadeColor ("Shade color", Color) = (0.56, 0.66, 0.88, 1)
        _Thickness ("Thickness of a puff", Range(0, 1)) = 0.40
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "SnowMist"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "SnowNoise.hlsl"
            #include "Winter.hlsl"

            #define MIST_SOURCES 128
            #define MIST_PUFFS 36

            CBUFFER_START(UnityPerMaterial)
                half4 _ShadeColor;
                half _Thickness;
            CBUFFER_END

            float4 _MistPlace[MIST_SOURCES]; // position, strength
            float4 _MistAim[MIST_SOURCES];   // direction, reach
            float4 _MistForm[MIST_SOURCES];  // puff size, fall, life, phase
            float4 _MistWind;                // wind (m/s), seconds

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                half4 color : TEXCOORD1; // premultiplied later
                float eyeDepth : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                float soft : TEXCOORD4;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                uint vertex_ = id % 6, puff = (id / 6) % MIST_PUFFS, source = id / (6 * MIST_PUFFS);
                float2 corner = float2(vertex_ == 1 || vertex_ == 2 || vertex_ == 4, vertex_ == 2 || vertex_ == 4 || vertex_ == 5) * 2.0 - 1.0;
                float4 place = _MistPlace[source], aim = _MistAim[source], form = _MistForm[source];

                float turns = _MistWind.w / form.z + (puff + 0.5) / MIST_PUFFS + form.w;
                float t = pow(frac(turns), 1.3); // closer together near the nozzle, where the cloud is dense
                int round_ = (int)floor(turns);
                float2 a = Hash2(int2(puff + 31 * source, round_)), b = Hash2(int2(puff + 31 * source + 7919, round_));

                // Thrown out fast, slowed by the air, spreading, sinking and carried off by the wind.
                float out_ = 1.0 - (1.0 - t) * (1.0 - t);
                float3 side = normalize(cross(aim.xyz, float3(0, 1, 0)) + 1e-4), up = cross(side, aim.xyz);
                float angle = 6.2831853 * a.x, wide = 0.17 * aim.w * out_ * sqrt(a.y);
                float3 center = place.xyz + aim.xyz * (aim.w * out_ * (0.82 + 0.28 * b.x)) + (side * cos(angle) + 0.7 * up * sin(angle)) * wide;
                center.y -= form.y * t * t;
                center += _MistWind.xyz * (form.z * t * t * 0.55);
                float size = form.x * (0.09 + 0.91 * pow(t, 0.62)) * (0.7 + 0.6 * b.y);

                float3 view = GetCameraPositionWS() - center;
                float away = length(view);
                view /= max(away, 1e-3);
                float far_ = saturate((away - 120.0) / 500.0); // from the home view a working gun still shows
                size *= 1.0 + 0.7 * far_;
                float3 right = normalize(cross(float3(0, 1, 0), view) + 1e-4), above = cross(view, right);
                float spin = 6.2831853 * b.x + (b.y - 0.5) * 2.0 * t;
                float2 turned = float2(corner.x * cos(spin) - corner.y * sin(spin), corner.x * sin(spin) + corner.y * cos(spin));
                float3 positionWS = center + (right * turned.x + above * turned.y) * size;

                Varyings output;
                output.positionHCS = TransformWorldToHClip(positionWS);
                output.corner = corner;
                output.eyeDepth = output.positionHCS.w;
                output.soft = 1.0 / max(0.4, 0.6 * size);
                Light light = GetMainLight();
                half3 sky = SkyLight(_ShadeColor.rgb);
                half3 lit = lerp(sky, SunLight(light.color, sky), 0.62h) * half3(0.96h, 0.98h, 1.0h);
                if (_LampCount > 0.0) lit += 0.6h * LampLight(center, half3(0, 1, 0));
                half alpha = (half)(place.w * _Thickness * smoothstep(0.0, 0.015, t) * (1.0 - t) * (1.0 - 0.35 * t) * (1.0 + 0.7 * far_));
                alpha *= (half)smoothstep(2.0, 9.0, away); // never a white screen when the camera is inside
                output.color = half4(lit, alpha);
                output.fogFactor = ComputeFogFactor(output.positionHCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float r = dot(input.corner, input.corner);
                half disc = (half)saturate(1.0 - r);
                disc = disc * (0.45h + 0.55h * disc);
                float scene = LinearEyeDepth(SampleSceneDepth(input.positionHCS.xy / _ScaledScreenParams.xy), _ZBufferParams);
                half alpha = input.color.a * disc * (half)saturate((scene - input.eyeDepth) * input.soft);
                half3 color = MixFog(input.color.rgb, input.fogFactor);
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
