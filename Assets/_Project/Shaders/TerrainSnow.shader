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
// Ski-area look (Step 5.2, rebuilt in art pass 2, owner A6/A7): by default the snow is smooth (_Faceting 0) and
// carries cosmetic relief that exists only in the lighting:
// - _TerrainRelief, baked once per terrain (ReliefBake pass): gullies down the fall line, wind drifts, hollows;
// - close to the camera, lumps, wind-carved ripples and grain, each faded out before it is smaller than a pixel.
// Groomed snow (_GroomedSnow, see GroomedSurfaceMap) is painted here rather than drawn as strips on top, so a run is
// the same snow as the mountain around it: the relief calms down toward it, its edge is a soft blend that strays
// in slow bends with blown-in snow over the last stripes and a low bank that comes and goes (never an outline: owner
// A10), junctions round into each other, and inside it lie corduroy that follows the bends, groomer passes and ski tracks weaving down the run.
// Rock is the bilinear rock weight frayed by the relief, broken into tilted crag faces with strata, snow on ledges.
// Light: flat sunlit snow is bright; slopes turned away fall smoothly to blue. _SnowDetail 0 and _Faceting 1 give
// back the Step 2.1 facets. Geometry, shadows and TerrainQuery are unchanged; nothing here feeds the simulation.
// Winter (M10 art, WinterGround.hlsl): with the globals of Runtime/Winter set, natural snow thins out to grass and soil,
// runs show the seven snow conditions of their segments, and light and lamps follow the hour. Unset, nothing changes.
Shader "ChairliftCo/Terrain Snow"
{
    Properties
    {
        _SnowColor ("Snow color", Color) = (0.900, 0.932, 0.985, 1)
        _GroomedColor ("Groomed snow color", Color) = (0.975, 0.988, 1.0, 1)
        _ShadeColor ("Shade color (blue shadows)", Color) = (0.49, 0.625, 0.885, 1)
        _RockColor ("Rock color", Color) = (0.46, 0.385, 0.355, 1)
        _Faceting ("Faceting (0 smooth, 1 flat facets)", Range(0, 1)) = 0
        _SnowDetail ("Snow relief detail (0 none)", Range(0, 2)) = 1
        _Wrap ("Soft light wrap", Range(0, 1)) = 0.12
        _Cavity ("Darkening in hollows", Range(0, 0.5)) = 0.28
        _ReliefLight ("Light on snow relief", Range(0, 1)) = 0.75
        _GroomedStrength ("Corduroy strength", Range(0, 1)) = 0.21
        _TrackStrength ("Ski track strength", Range(0, 1)) = 0.35
        _EdgeSoftness ("Groomed edge: width of the blend (m)", Range(0, 12)) = 2.2
        _EdgeWander ("Groomed edge: how far it strays (m)", Range(0, 3)) = 0.8
        _WindrowHeight ("Groomed edge: bank height (m)", Range(0, 1)) = 0.16
        _WindrowWidth ("Groomed edge: bank width (m)", Range(1, 12)) = 5
        _Sparkle ("Sparkle close up", Range(0, 1)) = 0.35
        [IntRange] _FacetSamples ("Facet size (sample cells)", Range(1, 16)) = 8
        _FacetJitter ("Facet irregularity", Range(0, 0.3)) = 0.25
        _Contrast ("Light contrast", Range(1, 4)) = 1.5
        [HideInInspector] _ChunkGrid ("Chunk grid (first column, first row, spacing, last index)", Vector) = (0, 0, 4, 500)
        [HideInInspector] _TerrainReliefInfo ("Relief (1 if baked, map size, 0, 0)", Vector) = (0, 2000, 0, 0)
        [HideInInspector] _GroomedInfo ("Groomed map (1 if painted, texel size, last texel, 0)", Vector) = (0, 1, 0, 0)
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
            half _ReliefLight;
            half4 _GroomedColor;
            half _GroomedStrength;
            half _TrackStrength;
            float _WindrowHeight;
            float _WindrowWidth;
            float _EdgeSoftness;
            float _EdgeWander;
            half _Sparkle;
            float4 _TerrainReliefInfo;
            float4 _GroomedInfo;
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
            #include "SnowNoise.hlsl"
            #include "Winter.hlsl"
            #include "WinterGround.hlsl"

            TEXTURE2D_FLOAT(_TerrainHeights);
            TEXTURE2D(_TerrainRelief);
            SAMPLER(sampler_TerrainRelief);
            TEXTURE2D(_GroomedSnow);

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

            // Lattice vertex (I, J) in sample coordinates: on the regular lattice, moved by up to
            // `reach` whole samples per axis; vertices near the map edge are not moved.
            int2 LatticeVertex(int2 ij, int k, int reach, int last)
            {
                int2 v = ij * k;
                if (reach > 0)
                {
                    uint h = SnowHash((uint)ij.x * 73856093u ^ SnowHash((uint)ij.y * 19349663u + 1u));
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

            // Groomed snow around a map point, interpolated from the four texels around it with its own gradients.
            struct Groomed
            {
                float inside;      // meters inside the groomed edge (negative outside)
                float2 inward;     // direction toward the inside
                float across;      // meters right of the trail's centerline
                float2 rightward;  // direction across the trail
                float laid;        // 1 where the stripes run cleanly, 0 along seams between trails
                float2 wave;       // cos, sin of the distance along the trail
            };

            Groomed SampleGroomed(float2 map)
            {
                Groomed g;
                g.inside = -16.0;
                g.inward = 0.0;
                g.across = 0.0;
                g.rightward = 0.0;
                g.laid = 0.0;
                g.wave = float2(1.0, 0.0);
                if (_GroomedInfo.x < 0.5) return g;
                float2 p = map / _GroomedInfo.y - 0.5;
                float2 fl = floor(p), f = p - fl;
                int last = (int)_GroomedInfo.z;
                int2 i = (int2)fl;
                float4 a = LOAD_TEXTURE2D(_GroomedSnow, clamp(i, 0, last));
                float4 b = LOAD_TEXTURE2D(_GroomedSnow, clamp(i + int2(1, 0), 0, last));
                float4 c = LOAD_TEXTURE2D(_GroomedSnow, clamp(i + int2(0, 1), 0, last));
                float4 d = LOAD_TEXTURE2D(_GroomedSnow, clamp(i + int2(1, 1), 0, last));
                float4 v = lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
                float2 dx = lerp(b.xy - a.xy, d.xy - c.xy, f.y) / _GroomedInfo.y;
                float2 dy = lerp(c.xy - a.xy, d.xy - b.xy, f.x) / _GroomedInfo.y;
                g.inside = v.x * 16.0;
                float2 inward = float2(dx.x, dy.x) * 16.0;
                // Where two edges meet the direction flips from texel to texel and its length drops: no bank there.
                float clear_ = length(inward);
                g.inward = inward / max(clear_, 0.2) * smoothstep(0.35, 0.95, clear_);
                g.across = v.y * 64.0;
                float2 rightward = float2(dx.y, dy.y) * 64.0;
                float run = length(rightward);
                g.rightward = rightward / max(run, 0.2);
                // The wave's length says how clearly one trail owns this spot (GroomedSurfaceMap): stripes fade out at seams.
                float owned = length(v.zw);
                g.laid = saturate(1.0 - abs(run - 1.0) * 4.0) * smoothstep(0.0, 1.0, owned);
                g.wave = v.zw / max(owned, 0.05);
                return g;
            }

            // One cosmetic layer, faded out as its size approaches a few pixels.
            float LayerFade(float footprint, float size) { return 1.0 - saturate(footprint / size * 3.0 - 0.35); }

            // Close-up natural snow: lumps, wind-carved ripples, grain.
            void NearSnow(float2 map, float footprint, inout float2 gradient)
            {
                float unused = 0.0;
                float fade = LayerFade(footprint, 3.4);
                if (fade > 0.0) AddDrift(map, 3.4, 0.085 * fade, 0.8, false, unused, gradient);
                fade = LayerFade(footprint, 1.3);
                if (fade > 0.0) AddDrift(map, 1.3, 0.042 * fade, 0.35, true, unused, gradient);
                fade = LayerFade(footprint, 0.45);
                if (fade > 0.0) AddDrift(map, 0.45, 0.009 * fade, 0.8, false, unused, gradient);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 smooth = normalize(input.normalWS);
                half3 normal = smooth;
                float facetRock = 0.0;
                if (_Faceting > 0.0)
                {
                    Facet f = FacetAt(input.positionOS);
                    normal = normalize(lerp(smooth, (half3)normalize(TransformObjectToWorldNormal(f.normal)), _Faceting));
                    facetRock = f.rock;
                }

                float2 map = _ChunkGrid.xy * _ChunkGrid.z + input.positionOS;
                float footprint = max(length(ddx(input.positionOS)), length(ddy(input.positionOS)));
                float rockWeight = lerp(SampleRockBilinear(input.positionOS), facetRock, _Faceting);

                float2 gradient = 0.0; // slope of everything cosmetic, meters per meter
                float crest = 0.0, relief = 0.0;
                if (_SnowDetail > 0.0 && _TerrainReliefInfo.x > 0.5)
                {
                    float4 baked = SAMPLE_TEXTURE2D(_TerrainRelief, sampler_TerrainRelief, map / _TerrainReliefInfo.y);
                    gradient = baked.xy * _SnowDetail;
                    crest = baked.z * _SnowDetail;
                    relief = baked.w * _SnowDetail;
                }

                // Groomed snow. A run has no outline: its edge strays in long, slow bends, the packed surface thins out under
                // blown-in snow over _EdgeSoftness meters, and the mountain's relief comes back over the next ten.
                Groomed g = SampleGroomed(map);
                float groomed = 0.0, packed = 0.0, shade = 1.0;
                if (g.inside > -12.0)
                {
                    float bend = Noised(map / 27.0).x, drift = Noised(map / 6.5 + 5.3).x;
                    float inside = g.inside + _EdgeWander * (1.9 * bend + 0.9 * drift);
                    float soft = max(0.5 * _EdgeSoftness * (1.0 + 1.2 * drift), 0.22 + 0.6 * footprint);
                    float blown = 0.55 * Noised(map / 1.7).x * LayerFade(footprint, 1.7) + 0.35 * Noised(map / 0.55 + 3.1).x * LayerFade(footprint, 0.55);
                    groomed = smoothstep(-soft, soft, inside + 0.6 * blown);
                    packed = smoothstep(-0.1 * soft, 1.3 * soft, inside + 1.1 * blown); // stripes start further in, buried one by one
                    float calm = smoothstep(-11.5, 2.5, inside);
                    gradient *= lerp(1.0, 0.22, calm);
                    crest *= lerp(1.0, 0.30, calm);

                    // Bank: the snow pushed aside, a low rounded swell that comes and goes along the run.
                    float t = (inside + 0.75 * _WindrowWidth) / _WindrowWidth;
                    if (t > 0.0 && t < 1.0)
                    {
                        float swell = saturate(0.55 + 1.3 * Noised(map / 34.0 + 11.0).x);
                        gradient += _WindrowHeight * swell * 3.14159265 / _WindrowWidth * sin(6.2831853 * t) * LayerFade(footprint, _WindrowWidth) * g.inward;
                    }
                }

                // Winter: what lies on a run's segments (a freshly groomed run where there are none), how much of the ground is covered.
                RunSnow run = (RunSnow)0;
                run.groomed = 1.0;
                if (groomed > 0.0) run = RunSnowAt(map);
                float cover = 1.0;
                if (_WinterSnow.x > 0.5)
                {
                    // One break-up for both, so a white run through grass has a ragged rim instead of a blurred one.
                    float natural = NaturalSnow(map).y;
                    float onRun = lerp(natural, lerp(run.depth / 11.0, 0.74 * (1.0 - exp(-run.depth / 4.5)), run.thin), run.own);
                    cover = Covered(lerp(natural, min(onRun, 1.0), groomed), map, crest * (1.0 - groomed), footprint);
                }

                // Natural snow between the baked relief and the camera.
                float natural_ = 1.0 - groomed * (1.0 - run.powder);
                if (_SnowDetail > 0.0 && natural_ > 0.0)
                {
                    float2 near = 0.0;
                    NearSnow(map, footprint, near);
                    gradient += near * _SnowDetail * natural_;

                    // Tracks beside the runs: skiers dip into the soft snow and come back. They come and go along the
                    // edge and thin out away from it, so a run fades into the mountain instead of stopping at a line.
                    float trackFade = LayerFade(footprint, 0.9) * _TrackStrength * saturate(length(g.rightward) * 1.4 - 0.4);
                    if (g.inside > -12.0 && g.inside < -0.5 && trackFade > 0.0)
                    {
                        float width = max(0.20, footprint * 0.8);
                        float side = g.across < 0.0 ? 1.0 : 0.0;
                        float2 fast = float2(g.wave.x * g.wave.x - g.wave.y * g.wave.y, 2.0 * g.wave.x * g.wave.y);
                        for (int k = 0; k < 4; k++)
                        {
                            float a = 2.3 * k + 1.9 * side;
                            float2 rhythm = (k & 1) == 0 ? g.wave : fast;
                            float path = -2.4 - 2.0 * k + (rhythm.x * cos(a) + rhythm.y * sin(a)) * ((k & 1) == 0 ? 3.4 : 2.0);
                            float there = smoothstep(0.14, 0.34, Noised(map / 58.0 + 7.0 * k + 31.0 * side).x);
                            float d = (g.inside + 1.2 * Noised(map / 19.0 + k).x - path) / width;
                            gradient += 1.1 * trackFade * there * d * exp(-d * d) * g.inward * saturate(0.20 / width);
                        }
                    }
                }

                if (groomed > 0.0)
                {
                    float half_ = g.inside + abs(g.across); // half the trail's width here
                    float stripes = run.groomed + 0.16 * run.hardpack, skied = 1.0 - 0.75 * run.icy - 0.4 * run.moguls - 0.5 * run.slush;

                    // Corduroy: ridges along the run; where they are under a pixel only the passes remain.
                    const float spacing = 0.28;
                    float ridges = 1.0 - saturate(footprint / spacing * 2.2 - 0.35);
                    float phase = 6.2831853 * g.across / spacing;
                    float2 laid = -sin(phase) * _GroomedStrength * ridges * g.laid * stripes * g.rightward;

                    // Groomer passes 5.4 m wide: alternate faintly, with a low seam of snow between two passes.
                    const float passWidth = 5.4;
                    float x = g.across / passWidth + 0.5;
                    float seam = abs(frac(x) - 0.5) * passWidth; // meters from the pass's middle
                    float seamSide = passWidth * 0.5 - seam;     // meters from the seam
                    float bands = LayerFade(footprint, passWidth) * g.laid * stripes;
                    shade += (abs(frac(x * 0.5) - 0.5) < 0.25 ? 0.012 : -0.012) * bands;
                    float seamFade = LayerFade(footprint, 0.9) * g.laid * stripes;
                    laid += (frac(x) < 0.5 ? 1.0 : -1.0) * 0.22 * seamFade * smoothstep(0.42, 0.18, seamSide) * smoothstep(0.0, 0.12, seamSide) * g.rightward;

                    // Ski tracks: a few lines weaving down the run, two turn rhythms.
                    float trackFade = LayerFade(footprint, 0.8) * g.laid * smoothstep(1.0, 3.0, g.inside) * _TrackStrength * saturate(skied);
                    if (trackFade > 0.0)
                    {
                        float2 fast = float2(g.wave.x * g.wave.x - g.wave.y * g.wave.y, 2.0 * g.wave.x * g.wave.y);
                        float drift = 5.0 * Noised(map / 47.0).x;
                        float width = max(0.17, footprint * 0.8);
                        float worn = 0.0;
                        for (int k = 0; k < 4; k++)
                        {
                            float2 rhythm = (k & 1) == 0 ? g.wave : fast;
                            float a = 1.7 * k + 0.6;
                            float swing = (rhythm.x * cos(a) + rhythm.y * sin(a)) * ((k & 1) == 0 ? 0.26 : 0.13);
                            float line_ = (half_ - 1.5) * (-0.62 + 0.41 * k + swing) + drift * (0.5 + 0.2 * k);
                            float d = (g.across - line_) / width;
                            float groove = exp(-d * d);
                            worn += groove;
                            laid += 0.75 * trackFade * d * groove * g.rightward * saturate(0.17 / width);
                        }
                        laid *= 1.0 - 0.5 * trackFade * saturate(worn);
                        shade -= 0.035 * trackFade * saturate(worn);
                    }

                    if (run.own > 0.0)
                    {
                        gradient *= 1.0 - 0.8 * run.icy * groomed;
                        // Powder: soft pillows. Hardpack: scraped streaks down the run. Slush: lumps.
                        if (run.powder > 0.0) laid += 0.085 * run.powder * LayerFade(footprint, 7.0) * Noised(map / 7.0 + 2.0).yz;
                        RunFrame lane = (RunFrame)0;
                        if (run.hardpack + run.moguls > 0.0) lane = RunFrameAt(map, run.meters);
                        if (run.hardpack > 0.0)
                        {
                            float3 scrape = Noised(float2(lane.across / 1.1, lane.along / 13.0)) * lane.clear_;
                            laid += 0.075 * run.hardpack * LayerFade(footprint, 1.1) * scrape.y * lane.rightward;
                            shade -= run.hardpack * (0.045 * scrape.x * LayerFade(footprint, 1.1) + 0.05 * Noised(map / 9.0 + 4.0).x);
                        }
                        if (run.slush > 0.0) laid += 0.10 * run.slush * LayerFade(footprint, 1.6) * Noised(map / 1.6 + 7.0).yz;
                        if (run.moguls > 0.0)
                        {
                            float wide;
                            float2 slope;
                            float moguls = min(run.moguls, MogulsOn(lane, run.stray, wide)) * lane.clear_, height = MogulHeight(lane.across, lane.along, wide, slope);
                            float seen = moguls * (1.0 - saturate(footprint / 5.0 * 1.6 - 0.45));
                            laid += seen * (slope.x * lane.rightward + slope.y * float2(-lane.rightward.y, lane.rightward.x));
                            shade -= seen * (0.05 * height + 0.22 * length(slope)); // the sun on a hump is bright enough
                        }
                    }

                    gradient += laid * packed;
                }

                // Bare ground where the snow has gone.
                half3 ground = 0.0h;
                if (cover < 1.0)
                {
                    float2 facets = 0.0;
                    ground = Ground(map, smoothstep(0.94, 0.80, (float)normal.y), groomed, footprint, facets);
                    ground = lerp(ground, half3(0.36, 0.36, 0.31), 0.50h * _WinterLook.x); // eyes get used to the dark: bare ground stays readable by night
                    gradient = lerp(0.45 * gradient + facets, gradient, cover);
                }

                // Tilt the surface by the cosmetic slope (heights added along world up).
                half3 form = normal;
                float3 tilt = float3(-gradient.x, 0.0, -gradient.y);
                normal = normalize(normal + (half3)(tilt - dot(tilt, normal) * normal));

                half3 albedo = lerp(_SnowColor.rgb, _GroomedColor.rgb, (half)groomed) * (half)shade;
                float gloss = 0.0;
                if (run.own > 0.0)
                {
                    float puddles = saturate(0.5 + 1.3 * Noised(map / 3.4 + 3.0).x);
                    half3 lies = (half)run.powder * half3(0.985, 0.992, 1.0) + (half)run.groomed * _GroomedColor.rgb + (half)run.hardpack * half3(0.785, 0.830, 0.895)
                        + (half)run.icy * lerp(half3(0.55, 0.745, 0.905), half3(0.70, 0.835, 0.94), (half)puddles) + (half)run.slush * lerp(half3(0.485, 0.545, 0.60), half3(0.69, 0.725, 0.755), (half)puddles)
                        + (half)run.thin * half3(0.80, 0.815, 0.825) + (half)run.moguls * half3(0.94, 0.962, 1.0);
                    albedo = lerp(albedo, lies * (half)shade, (half)(groomed * run.own));
                    gloss = groomed * run.own * (0.85 * run.icy + 0.40 * run.slush * (1.0 - puddles));
                }

                albedo = lerp(ground, albedo * (half)(1.0 - 0.10 * _WinterLook.y), (half)cover);
                gloss = lerp(0.22 * _WinterLook.y, gloss, cover);

                // Rock.
                float rock = rockWeight;
                if (_SnowDetail > 0.0 && rockWeight > 0.0)
                {
                    float3 fray = Noised(map / 11.0), chip = Noised(map / 3.3);
                    float edge = rockWeight + _SnowDetail * (0.44 * relief + 0.22 * fray.x + 0.20 * chip.x * LayerFade(footprint, 3.3));
                    float w = 0.05 + 0.03 * footprint;
                    rock = smoothstep(0.5 - w, 0.5 + w, edge);
                    if (rock > 0.0)
                    {
                        // Tilted faces at three sizes, cracks between them, strata across them.
                        float4 big = Crag(map / 13.0), mid = Crag(map / 4.6 + 3.0), small = Crag(map / 1.6 + 9.0);
                        float midFade = LayerFade(footprint, 4.6), smallFade = LayerFade(footprint, 1.6);
                        float2 face = 0.50 * big.xy + 0.42 * mid.xy * midFade + 0.28 * small.xy * smallFade;
                        float3 lean = float3(face.x, 0.0, face.y);
                        half3 crag = normalize(smooth + (half3)(lean - dot(lean, smooth) * smooth));
                        float strata = Noised(float2(input.positionWS.y / 2.4 + 1.6 * Noised(map / 24.0).x, 3.7)).x;
                        half tone = (half)(0.78 + 0.34 * big.z + 0.20 * (mid.z - 0.5) * midFade + 0.45 * strata * LayerFade(footprint, 2.4));
                        tone *= (half)lerp(1.0, 0.62 + 0.38 * smoothstep(0.02, 0.14, mid.w), midFade);
                        half3 stone = _RockColor.rgb * tone * lerp(half3(1.03, 1.0, 0.96), half3(0.95, 0.99, 1.06), (half)big.z);
                        // Snow lies on the flatter faces and in the hollows.
                        float ledge = smoothstep(0.80, 0.90, crag.y + 0.10 * chip.x - 0.06 * relief);
                        rock *= 1.0 - _SnowDetail * 0.92 * ledge * lerp(0.4, 1.0, cover);
                        rock *= 1.0 - groomed;
                        normal = normalize(lerp(normal, crag, (half)rock));
                        albedo = lerp(albedo, stone, (half)rock);
                    }
                }
                else
                {
                    albedo = lerp(albedo, _RockColor.rgb, (half)saturate(rock));
                }

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                // Light relative to flat snow, wrapped (snow scatters light past the terminator), then a shoulder: flat
                // sunlit snow stays bright and slopes facing the sun do not burn out, while turning away darkens quickly.
                // The shoulder shapes the mountain's own form; drifts, gullies and tracks are added on top at one
                // strength, or they would vanish on every slope that faces the sun. Straight toward the sun a tilt hardly
                // changes the light at all; there the hollows, which see less of the sky, keep the relief readable.
                float flat_ = max((light.direction.y + _Wrap) / (1.0 + _Wrap), 0.05);
                float2 facing = saturate((float2(dot(form, light.direction), dot(normal, light.direction)) + _Wrap) / (1.0 + _Wrap)) / flat_;
                float2 lit = pow(facing, _Contrast);
                float2 tone_ = 1.27 * lit / (lit + 0.70);
                float bowl = _Cavity * (0.45 * saturate(crest) - 2.0 * saturate(-crest)) * saturate(2.0 * tone_.x);
                float carved = max(tone_.x + _ReliefLight * clamp(facing.y - facing.x, -0.9, 0.5) + bowl, 0.0);
                half sun = (half)min(lerp(carved, tone_.y, saturate(rock)), 1.06) * light.shadowAttenuation;

                half open = (half)(1.0 - _Cavity * saturate(-crest) + 0.10 * saturate(crest));
                half3 ambient = SkyLight(_ShadeColor.rgb) * open * (half)(0.90 + 0.14 * normal.y);
                half3 color = albedo * lerp(ambient, SunLight(light.color * lerp(1.0h, open, 0.35h), ambient), sun);
                if (_LampCount > 0.0) color += albedo * LampLight(input.positionWS, normal);

                // Ice, wet snow and wet ground give back a little of the sky and the sun, never enough to burn out.
                if (gloss > 0.01)
                {
                    float3 toCamera = normalize(GetCameraPositionWS() - input.positionWS);
                    float grazing = pow(1.0 - saturate(dot((float3)normal, toCamera)), 3.0);
                    float mirror = pow(saturate(dot((float3)normal, normalize(toCamera + light.direction))), 70.0);
                    half3 back = SkyLight(half3(0.60, 0.76, 0.98)) * (half)(0.10 + 0.45 * grazing) + light.color * (half)(0.42 * mirror * light.shadowAttenuation);
                    color = min(color + back * (half)(gloss * (1.0 - saturate(rock))) * 0.8h, max(color, 1.08h));
                }

                // Sparkle: a few ice crystals catch the sun close to the camera.
                float sparkleFade = _Sparkle * _SnowDetail * saturate(1.0 - footprint / 0.05) * (1.0 - saturate(rock)) * light.shadowAttenuation;
                if (sparkleFade > 0.0)
                {
                    int2 cell = (int2)floor(map / 0.055);
                    float2 r = Hash2(cell);
                    float3 view = normalize(GetCameraPositionWS() - input.positionWS);
                    float3 glint = normalize(normal + 0.8 * float3(r.x - 0.5, 0.0, r.y - 0.5));
                    color += (half)(sparkleFade * pow(saturate(dot(glint, normalize(view + light.direction))), 600.0)) * light.color;
                }

                // Map views: the color of a segment, or how deep the natural snow lies.
                half bright = dot(color, half3(0.30h, 0.50h, 0.20h));
                if (_WinterTable.z > 0.0)
                {
                    half3 ramp = SAMPLE_TEXTURE2D_LOD(_WinterRamp, sampler_LinearClamp, float2(NaturalSnow(map).x / _WinterDepthTop.x, 0.5), 0).rgb;
                    color = lerp(color, ramp * (0.40h + 0.65h * bright), (half)(_WinterTable.z * (1.0 - groomed * run.own)));
                }
                if (run.view.a > 0.0h) color = lerp(color, run.view.rgb * (0.45h + 0.65h * bright), run.view.a * (half)(groomed * run.own));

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

        // Drawn by TerrainRelief once per terrain, never by a camera.
        Pass
        {
            Name "ReliefBake"
            Tags { "LightMode" = "ChairliftReliefBake" }
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma vertex BakeVert
            #pragma fragment BakeFrag
            #include "TerrainReliefBake.hlsl"
            ENDHLSL
        }
    }
}
