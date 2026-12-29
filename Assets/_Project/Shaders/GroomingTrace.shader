// Marks where a groomer has been in the map-wide trace the terrain shader reads (M10 art, SnowCoverView). Drawn into that
// texture only: its points are places on the map from -1 to 1.
Shader "ChairliftCo/Winter/Grooming Trace"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _Mark;

            float4 Vert(float4 position : POSITION) : SV_POSITION
            {
                // Row 0 of the map is the south, texel row 0 of the texture: flip where the device draws upside down.
                return float4(position.x, position.y * _ProjectionParams.x, 0.5, 1.0);
            }

            half4 Frag() : SV_Target { return _Mark; }
            ENDHLSL
        }
    }
}
