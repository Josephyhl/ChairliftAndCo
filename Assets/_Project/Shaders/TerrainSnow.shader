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
// Ski-area look (Step 5.2 art pass, owner A6/A7): by default the snow is smooth (_Faceting 0) and carries
// cosmetic relief that exists only in the lighting: world-space gradient noise in octaves from 120 m
// down to 1 m (rounded mounds, ridged wind drifts stretched across the wind, fine texture near the
// camera), each octave faded out before it is smaller than a few pixels. Hollows of that relief are a
// little darker. Rock is the bilinear rock weight broken up by the same noise, warm red-brown and dusted
// with snow where the relief faces up. _SnowDetail 0 and _Faceting 1 give back the Step 2.1 facets.
// Geometry, shadows and TerrainQuery are unchanged; nothing here feeds the simulation.
Shader "ChairliftCo/Terrain Snow"
{
    Properties
    {
        _SnowColor ("Snow color", Color) = (0.95, 0.96, 0.99, 1)
        _ShadeColor ("Shade color (blue shadows)", Color) = (0.50, 0.59, 0.84, 1)
        _RockColor ("Rock color", Color) = (0.46, 0.39, 0.38, 1)
        _Faceting ("Faceting (0 smooth, 1 flat facets)", Range(0, 1)) = 0
        _SnowDetail ("Snow relief detail (0 none)", Range(0, 2)) = 1
        _Wrap ("Soft light wrap", Range(0, 1)) = 0.12
        _Cavity ("Darkening in hollows", Range(0, 0.5)) = 0.18
        [IntRange] _FacetSamples ("Facet size (sample cells)", Range(1, 16)) = 8
        _FacetJitter ("Facet irregularity", Range(0, 0.3)) = 0.25
        _Contrast ("Light contrast", Range(1, 4)) = 1.5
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
            half _SnowDetail;
            half _Wrap;
            half _Cavity;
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

            // Gradient noise with its derivatives: (value in about [-0.7, 0.7], d/dx, d/dy). Integer hashing,
            // so it stays exact far from the origin.
            float2 Gradient(int2 cell)
            {
                uint h = FacetHash((uint)cell.x * 1597334677u ^ FacetHash((uint)cell.y * 3812015801u + 7u));
                float a = (h & 0xFFFFu) * (6.2831853 / 65536.0);
                return float2(cos(a), sin(a));
            }

            float3 Noised(float2 p)
            {
                float2 fi = floor(p);
                int2 i = (int2)fi;
                float2 f = p - fi;
                float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float2 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
                float2 ga = Gradient(i), gb = Gradient(i + int2(1, 0)), gc = Gradient(i + int2(0, 1)), gd = Gradient(i + int2(1, 1));
                float va = dot(ga, f), vb = dot(gb, f - float2(1, 0)), vc = dot(gc, f - float2(0, 1)), vd = dot(gd, f - float2(1, 1));
                float k = va - vb - vc + vd;
                float v = va + u.x * (vb - va) + u.y * (vc - va) + u.x * u.y * k;
                float2 d = ga + u.x * (gb - ga) + u.y * (gc - ga) + u.x * u.y * (ga - gb - gc + gd) + du * (u.yx * k + float2(vb, vc) - va);
                return float3(v, d);
            }

            // Adds one octave of relief (height and its gradient in meters per meter) at `scale` meters with
            // amplitude `amp`; `stretch` squeezes it across the wind; `ridged` folds it into sharp crests.
            // Faded out as a cycle approaches a few pixels.
            void Octave(float2 xz, float scale, float amp, float stretch, bool ridged, float footprint, inout float h, inout float2 g)
            {
                float fade = 1.0 - saturate(footprint / scale * 4.0 - 0.5);
                if (fade <= 0.0) return;
                float2 q = float2(xz.x * stretch, xz.y) / scale;
                float3 n = Noised(q + scale * 0.137);
                float v = n.x;
                float2 d = n.yz * float2(stretch, 1.0) / scale;
                if (ridged)
                {
                    // Rounded crest: |v| softened to sqrt(v² + e²), so the light turns over the crest instead of
                    // flipping along the noise's zero line (which would draw hard closed loops).
                    const float e = 0.12;
                    float soft = sqrt(v * v + e * e);
                    d = -(v / soft) * d;
                    v = 0.35 - soft;
                }
                h += amp * fade * v;
                g += amp * fade * d;
            }

            float SampleRockBilinear(float2 positionOS)
            {
                float2 p = _ChunkGrid.xy + positionOS / _ChunkGrid.z;
                int last = (int)_ChunkGrid.w;
                float2 fl = floor(p);
                int2 i = clamp((int2)fl, 0, last - 1);
                float2 f = saturate(p - fl);
                float a = SampleRock(i), b = SampleRock(i + int2(1, 0)), c = SampleRock(i + int2(0, 1)), d = SampleRock(i + int2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 smooth = normalize(input.normalWS);
                Facet f = FacetAt(input.positionOS);
                half3 facet = (half3)normalize(TransformObjectToWorldNormal(f.normal));
                half3 normal = normalize(lerp(smooth, facet, _Faceting));

                // Cosmetic snow relief (lighting only).
                float2 xz = input.positionWS.xz;
                float footprint = max(fwidth(xz.x), fwidth(xz.y));
                float h = 0.0;
                float2 g = 0.0;
                if (_SnowDetail > 0.0)
                {
                    Octave(xz, 150.0, 26.0, 1.0, false, footprint, h, g);
                    Octave(xz, 60.0, 12.0, 0.55, true, footprint, h, g);
                    Octave(xz, 26.0, 4.5, 0.6, true, footprint, h, g);
                    Octave(xz, 10.0, 1.2, 1.0, false, footprint, h, g);
                    Octave(xz, 3.5, 0.22, 0.7, false, footprint, h, g);
                    Octave(xz, 1.2, 0.05, 1.0, false, footprint, h, g);
                    h *= _SnowDetail;
                    g *= _SnowDetail;
                    // Tilt the surface by the relief's slope (the relief is a height added along world up).
                    float3 tilt = float3(-g.x, 0.0, -g.y);
                    normal = normalize(normal + (half3)(tilt - dot(tilt, normal) * normal));
                }

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                // Contrast > 1 spreads gentle differences over more of the light-to-shade range; wrap softens the
                // terminator like light scattered in snow.
                half ndl = (half)((dot(normal, light.direction) + _Wrap) / (1.0 + _Wrap));
                half lambert = pow(saturate(ndl), _Contrast);
                half sun = lambert * light.shadowAttenuation;

                // Rock: the facet's mean weight (faceted) or the bilinear weight, broken up by the relief and
                // dusted with snow where the relief faces up.
                float rockWeight = lerp(SampleRockBilinear(input.positionOS), f.rock, _Faceting);
                // Broken rock: crests of the relief and faces turned steeply show rock, hollows hold snow;
                // fine noise frays the edges into streaks.
                float3 fray = Noised(float2(xz.x * 0.5, xz.y) / 7.0);
                float rock = rockWeight + _SnowDetail * (0.035 * h + 0.35 * fray.x - 0.05);
                rock = saturate((rock - 0.5) * lerp(1.0, 3.0, saturate(_SnowDetail)) + 0.5);
                rock *= 1.0 - _SnowDetail * 0.75 * saturate((normal.y - 0.80) * 6.0);

                half3 albedo = lerp(_SnowColor.rgb, _RockColor.rgb, (half)saturate(rock));
                half cavity = 1.0h - _Cavity * (half)saturate(-h / 18.0);
                half3 color = albedo * lerp(_ShadeColor.rgb * cavity, light.color, sun);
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
