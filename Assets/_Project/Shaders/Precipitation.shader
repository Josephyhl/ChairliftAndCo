// Snow and rain around the camera (M10 art, Runtime/Winter/Precipitation): every flake has a place in a box that wraps around
// the camera and is computed from its number. Never thinner than a pixel, only fainter; hidden by whatever stands before it.
Shader "ChairliftCo/Winter/Precipitation"
{
    Properties
    {
        _ShadeColor ("Shade color", Color) = (0.56, 0.66, 0.88, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+50" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Precipitation"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "SnowNoise.hlsl"
            #include "Winter.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShadeColor;
            CBUFFER_END

            float4 _FallBox;      // the way it has fallen so far, size of the box
            float4 _FallVelocity; // meters a second, seconds of the streak
            float4 _FallShape;    // half width, 1 = rain, number of the box, opacity

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                half4 color : TEXCOORD1;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                uint vertex_ = id % 6;
                int flake = (int)(id / 6), box = (int)_FallShape.z;
                float2 corner = float2(vertex_ == 1 || vertex_ == 2 || vertex_ == 4, vertex_ == 2 || vertex_ == 4 || vertex_ == 5) * 2.0 - 1.0;
                float2 a = Hash2(int2(flake, 11 + 3 * box)), b = Hash2(int2(flake, 12 + 3 * box));
                float size = _FallBox.w;
                float3 eye = GetCameraPositionWS();

                // Its own place, moved on, brought back into the box around the camera. Flakes swing a little as they fall.
                float3 place = float3(a.x, a.y, b.x) * size + _FallBox.xyz;
                if (_FallShape.y < 0.5) place.xz += 0.35 * float2(sin(1.3 * _WinterLook.w + 40.0 * b.y), cos(1.1 * _WinterLook.w + 60.0 * a.x));
                float3 local = (frac((place - eye) / size) - 0.5) * size;
                float3 center = eye + local;

                float away = length(local);
                float3 view = -local / max(away, 1e-3);
                float3 down = normalize(_FallVelocity.xyz);
                float pixel = 2.0 * abs(mul(UNITY_MATRIX_V, float4(center, 1.0)).z) / (_ScreenParams.y * abs(UNITY_MATRIX_P._m11));
                float width = _FallShape.x * (0.7 + 0.7 * b.y);
                if (_FallShape.y < 0.5) width = min(width, 3.4 * _ScreenParams.y / 1080.0 * pixel); // no flake ever hides a guest or a sign
                float seen = max(width, 0.62 * pixel);
                float faint = saturate(width / seen);
                float longer = 0.5 * _FallVelocity.w * length(_FallVelocity.xyz);
                if (_FallShape.y < 0.5) longer = min(longer, 4.2 * width);
                float3 along = longer > width ? down : normalize(cross(cross(view, float3(0, 1, 0)) + 1e-4, view));
                float3 across = normalize(cross(along, view) + 1e-5);
                float3 positionWS = center + across * corner.x * seen + along * corner.y * max(seen, longer);

                Varyings output;
                output.positionHCS = TransformWorldToHClip(positionWS);
                output.corner = corner;
                half3 sky = SkyLight(_ShadeColor.rgb);
                half3 lit = max(lerp(sky, GetMainLight().color, 0.45h), 0.16h);
                half bright = lerp(1.0h, max(0.42h, _WinterLook.z), _WinterSky.a);
                half edge = (half)(smoothstep(0.5 * size, 0.36 * size, away) * smoothstep(1.2, 4.5, away));
                half alpha = _FallShape.w * edge * (half)lerp(sqrt(faint), faint, _FallShape.y);
                // Seen against snow a flake must be lighter or darker than it: rain is gray, snow keeps its light.
                lit = _FallShape.y > 0.5 ? lit * half3(0.72h, 0.79h, 0.88h) : half3(0.97h, 0.985h, 1.0h) * bright;
                output.color = half4(lit, alpha);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half2 c = (half2)abs(input.corner);
                half shape = _FallShape.y > 0.5 ? (1.0h - c.x) * (1.0h - c.y * c.y) * 1.6h : saturate((1.0h - dot(c, c)) * 2.2h);
                half alpha = input.color.a * saturate(shape);
                return half4(input.color.rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
