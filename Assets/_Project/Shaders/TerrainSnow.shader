// Faceted snow for terrain chunks (Step 2.1).
//
// Lighting uses flat facet planes on a coarse triangle lattice laid over the whole map: lattice vertex
// (I, J) sits on sample (I, J) x _FacetSamples, moved by a fixed per-vertex offset of whole samples
// (up to _FacetJitter x _FacetSamples) so the facets look irregular rather than like a grid; each
// coarse quad is split along its north-west/south-east diagonal like the mesh. Facet corners are
// samples, so each facet is the plane through three real terrain heights. With _FacetSamples = 1 and
// no jitter each mesh triangle is its own facet. Heights come from _TerrainHeights (set per chunk by
// TerrainView with _ChunkGrid = first column, first row, spacing, last sample index); the lattice is
// global, so adjacent chunks cannot disagree at their border. Geometry, shadows and TerrainQuery are
// unchanged; the offsets are cosmetic and use no simulation randomness.
// Exposed rock (Step 2.2): _TerrainHeights.g holds each sample's rock weight (RockCover: 0 below the
// slope threshold band, 1 above, 0.5 at the threshold). A facet takes the mean weight of its three
// corners and mixes _RockColor in by that amount, so rock follows the facets (part-rock facets read as
// snow-dusted rock). The threshold is set on TerrainView, not here.
// Sunlit snow takes the main light's warm color; faces turned from the sun and cast shadows fall to a
// cool blue shade color (art direction D24: bright snow, soft blue-violet shadows, moderate contrast;
// retuned in Step 2.6). _Faceting blends back
// to the smooth vertex normals (0 = smooth).
Shader "ChairliftCo/Terrain Snow"
{
    Properties
    {
        _SnowColor ("Snow color", Color) = (0.97, 0.98, 1.0, 1)
        _ShadeColor ("Shade color (blue shadows)", Color) = (0.56, 0.66, 0.88, 1)
        _RockColor ("Rock color", Color) = (0.37, 0.33, 0.30, 1)
        _Faceting ("Faceting (0 smooth, 1 flat facets)", Range(0, 1)) = 1
        [IntRange] _FacetSamples ("Facet size (sample cells)", Range(1, 16)) = 8
        _FacetJitter ("Facet irregularity", Range(0, 0.3)) = 0.25
        _Contrast ("Light contrast", Range(1, 4)) = 1.6
        [HideInInspector] _ChunkGrid ("Chunk grid (first column, first row, spacing, last index)", Vector) = (0, 0, 4, 500)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _SnowColor;
            half4 _ShadeColor;
            half4 _RockColor;
            half _Faceting;
            float _FacetSamples;
            float _FacetJitter;
            half _Contrast;
            float4 _ChunkGrid;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "TerrainSnow"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D_FLOAT(_TerrainHeights);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 positionOS : TEXCOORD1; // chunk-local east/north meters: small, so precise
                half3 normalWS : TEXCOORD2;
                half fogFactor : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.positionOS = input.positionOS.xz;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(output.positionHCS.z);
                return output;
            }

            float SampleHeight(int column, int row)
            {
                return LOAD_TEXTURE2D(_TerrainHeights, int2(column, row)).r;
            }

            uint FacetHash(uint x)
            {
                x ^= x >> 16; x *= 0x7feb352du;
                x ^= x >> 15; x *= 0x846ca68bu;
                x ^= x >> 16;
                return x;
            }

            // Lattice vertex (I, J) in sample coordinates: on the regular lattice, moved by up to
            // `reach` whole samples per axis; vertices near the map edge are not moved.
            int2 LatticeVertex(int2 ij, int k, int reach, int last)
            {
                int2 v = ij * k;
                if (reach > 0)
                {
                    uint h = FacetHash((uint)ij.x * 73856093u ^ FacetHash((uint)ij.y * 19349663u + 1u));
                    int2 offset = int2((int)(h % (uint)(2 * reach + 1)), (int)((h >> 16) % (uint)(2 * reach + 1))) - reach;
                    // Vertices within `reach` of the map edge stay put, so no cell can fold over.
                    v += (v > reach && v < last - reach) ? offset : int2(0, 0);
                }
                return clamp(v, 0, last);
            }

            float Cross2(float2 a, float2 b) { return a.x * b.y - a.y * b.x; }

            // True if p lies in triangle (a, b, c) (either winding), with a small tolerance.
            bool InTriangle(float2 p, float2 a, float2 b, float2 c)
            {
                float d1 = Cross2(b - a, p - a), d2 = Cross2(c - b, p - b), d3 = Cross2(a - c, p - c);
                const float e = 1e-4;
                return (d1 >= -e && d2 >= -e && d3 >= -e) || (d1 <= e && d2 <= e && d3 <= e);
            }

            float3 PlaneNormal(int2 a, int2 b, int2 c, float spacing)
            {
                float3 pa = float3(a.x * spacing, SampleHeight(a.x, a.y), a.y * spacing);
                float3 pb = float3(b.x * spacing, SampleHeight(b.x, b.y), b.y * spacing);
                float3 pc = float3(c.x * spacing, SampleHeight(c.x, c.y), c.y * spacing);
                float3 n = cross(pc - pa, pb - pa);
                return normalize(n.y < 0.0 ? -n : n);
            }

            struct Facet
            {
                float3 normal; // object space, pointing up
                float rock;    // mean rock weight of the three corners
            };

            float SampleRock(int2 s) { return LOAD_TEXTURE2D(_TerrainHeights, s).g; }

            Facet MakeFacet(int2 a, int2 b, int2 c, float spacing)
            {
                Facet f;
                f.normal = PlaneNormal(a, b, c, spacing);
                f.rock = (SampleRock(a) + SampleRock(b) + SampleRock(c)) / 3.0;
                return f;
            }

            // The coarse facet containing this fragment.
            Facet FacetAt(float2 positionOS)
            {
                float spacing = _ChunkGrid.z;
                int last = (int)_ChunkGrid.w;
                int k = clamp((int)round(_FacetSamples), 1, max(last, 1));
                int reach = (int)floor(k * saturate(_FacetJitter));
                float2 p = _ChunkGrid.xy + positionOS / spacing; // fractional sample coordinates
                int2 cells = max((int2)ceil(last / (float)k), 1);
                int2 home = clamp((int2)floor(p / k), 0, cells - 1);

                // Jitter is below half a cell, so the point lies in this cell's quad or a neighbor's.
                for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int2 ij = home + int2(di, dj);
                    if (any(ij < 0) || any(ij >= cells)) continue;
                    int2 sw = LatticeVertex(ij, k, reach, last);
                    int2 se = LatticeVertex(ij + int2(1, 0), k, reach, last);
                    int2 nw = LatticeVertex(ij + int2(0, 1), k, reach, last);
                    int2 ne = LatticeVertex(ij + int2(1, 1), k, reach, last);
                    if (InTriangle(p, sw, nw, se)) return MakeFacet(sw, nw, se, spacing);
                    if (InTriangle(p, nw, ne, se)) return MakeFacet(nw, ne, se, spacing);
                }

                Facet none; // not reached for points on the map
                none.normal = float3(0.0, 1.0, 0.0);
                none.rock = 0.0;
                return none;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 smooth = normalize(input.normalWS);
                Facet f = FacetAt(input.positionOS);
                half3 facet = (half3)normalize(TransformObjectToWorldNormal(f.normal));
                half3 normal = normalize(lerp(smooth, facet, _Faceting));

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                // Contrast > 1 spreads the gentle differences between neighboring facets over more of the
                // light-to-shade range, so facets read at mountain scale.
                half lambert = pow(saturate(dot(normal, light.direction)), _Contrast);
                half sun = lambert * light.shadowAttenuation;

                half3 albedo = lerp(_SnowColor.rgb, _RockColor.rgb, (half)saturate(f.rock));
                half3 color = albedo * lerp(_ShadeColor.rgb, light.color, sun);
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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            float4 ShadowVert(float4 positionOS : POSITION, float3 normalOS : NORMAL) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);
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

            float4 DepthVert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half DepthFrag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag

            struct DepthNormalsVaryings
            {
                float4 positionHCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
            };

            DepthNormalsVaryings DepthNormalsVert(float4 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                DepthNormalsVaryings output;
                output.positionHCS = TransformObjectToHClip(positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 DepthNormalsFrag(DepthNormalsVaryings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }
}
