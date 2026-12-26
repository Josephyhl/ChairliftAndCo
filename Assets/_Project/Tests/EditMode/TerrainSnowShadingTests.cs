using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 2.1: faceted snow shading. Acceptance: "inspect adjacent chunks in sunlight" — rendered
    /// with the real shader through URP, looking straight down at the corner where four chunks meet.
    /// Step 2.2: exposed rock on the same renders. Snow-only checks turn rock off (threshold 90°).
    /// </summary>
    public class TerrainSnowShadingTests
    {
        const int ImageSize = 256;
        const float HalfViewMeters = 40f;              // 80 m across: 3.2 px per meter, 12.8 px per cell
        const double ChunkCornerMeters = 1000.0;       // with 50-interval (200 m) chunks, four chunks meet here
        const double CrestNorthMeters = 1024.0;        // tent crest on sample row 256: a facet line for sizes 1, 2 and 4

        static readonly Color SunColor = new Color(1f, 0.95f, 0.85f);

        GameObject _terrain, _camera, _light;
        Material _material;
        bool _asyncCompilation;

        [SetUp]
        public void SetUp()
        {
            _asyncCompilation = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false; // never render with the cyan placeholder shader
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_terrain);
            Object.DestroyImmediate(_camera);
            Object.DestroyImmediate(_light);
            Object.DestroyImmediate(_material);
            ShaderUtil.allowAsyncCompilation = _asyncCompilation;
        }

        static Shader SnowShader => Shader.Find(BootstrapSceneSetup.TerrainShaderName);

        // Shader and material

        [Test]
        public void SnowShader_CompilesWithLightingShadowAndDepthPasses()
        {
            var shader = SnowShader;
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader), "shader has compile errors");
            Assert.IsTrue(shader.isSupported);

            _material = new Material(shader);
            foreach (var pass in new[] { "TerrainSnow", "ShadowCaster", "DepthOnly", "DepthNormals" })
            {
                Assert.That(_material.FindPass(pass), Is.GreaterThanOrEqualTo(0), pass);
            }
            Assert.AreEqual(1f, _material.GetFloat("_Faceting"), "facets are on by default");
            Assert.AreEqual(8f, _material.GetFloat("_FacetSamples"), "default facet: 8 sample cells (32 m)");
            Assert.That(_material.GetFloat("_FacetJitter"), Is.GreaterThan(0f), "irregular facets by default");
            var shade = _material.GetColor("_ShadeColor");
            Assert.That(shade.b, Is.GreaterThan(shade.r), "shade color is blue");
        }

        // Adjacent chunks in sunlight

        [Test]
        public void InclinedPlane_RendersSeamlesslyAcrossFourChunks()
        {
            var view = BuildTerrain(map => 200.0 + 0.3 * map.North); // default facets: 32 m, irregular
            AssertViewSpansFourChunks(view);

            var image = RenderTopDown();
            var reference = image.GetPixel(ImageSize / 2 + 20, ImageSize / 2 + 20);
            int worst = 0;
            for (int y = 0; y < ImageSize; y++)
            for (int x = 0; x < ImageSize; x++)
            {
                worst = Math.Max(worst, MaxChannelDifference(image.GetPixel(x, y), reference));
            }

            Object.DestroyImmediate(image);
            Assert.That(reference.maxColorComponent, Is.GreaterThan(0.3f), "terrain is lit, not background");
            Assert.That(Math.Min(reference.r, Math.Min(reference.g, reference.b)), Is.GreaterThan(0.5f),
                "snow is near white (Unity's magenta error shader would fail here)");
            Assert.That(worst, Is.LessThanOrEqualTo(2), "a plane has one facet normal everywhere: no chunk seam may show");
        }

        [Test]
        public void Ridge_HasASharpFacetEdgeWithWarmSunAndBlueShade()
        {
            var view = BuildTerrain(Tent, facetSamples: 4, jitter: 0f);
            AssertViewSpansFourChunks(view);
            var image = RenderTopDown();

            var sunny = RowColor(image, CrestNorthMeters - 10.0);  // south-facing side
            var shaded = RowColor(image, CrestNorthMeters + 10.0); // north-facing side
            int blended = CountBlendedRows(image, sunny, shaded);
            int seamDifference = WorstDifferenceAcrossColumns(image);
            TestContext.WriteLine($"sunny {(Color32)sunny} shaded {(Color32)shaded} blended {blended} seam {seamDifference}");
            Object.DestroyImmediate(image);

            Assert.That(MaxChannelDifference(sunny, shaded), Is.GreaterThan(20), "the two faces are lit differently");
            Assert.That(sunny.r, Is.GreaterThan(sunny.b), "sunlit snow is warm");
            Assert.That(shaded.b, Is.GreaterThan(shaded.r), "shade is blue");
            Assert.That(blended, Is.LessThanOrEqualTo(2), "the light changes at the crest edge, not across cells");
            Assert.That(seamDifference, Is.LessThanOrEqualTo(2), "rows are uniform: the east–west chunk border does not show");
        }

        [Test]
        public void Ridge_WithFacetingOff_BlendsAcrossTheCrest()
        {
            BuildTerrain(Tent, faceting: 0f, facetSamples: 4, jitter: 0f);
            var image = RenderTopDown();
            var sunny = RowColor(image, CrestNorthMeters - 10.0);
            var shaded = RowColor(image, CrestNorthMeters + 10.0);
            int blended = CountBlendedRows(image, sunny, shaded);
            Object.DestroyImmediate(image);

            TestContext.WriteLine($"blended rows with faceting off: {blended}");
            // Smooth vertex normals interpolate over one 4 m cell on each side of the crest (~25 px).
            Assert.That(blended, Is.GreaterThan(10), "faceting 0 falls back to smooth shading");
        }

        [Test]
        public void FacetSize_SetsHowOftenTheLightChanges()
        {
            // A trough curving only north–south: every facet row is flat, and the light changes at each facet line.
            int coarse = Transitions(4), fine = Transitions(1);
            TestContext.WriteLine($"light changes across 80 m: facet 4 -> {coarse}, facet 1 -> {fine}");

            Assert.That(coarse, Is.InRange(3, 5), "16 m facets: 4 facet lines in view");
            Assert.That(fine, Is.GreaterThanOrEqualTo(3 * coarse), "4 m facets change the light about four times as often");
        }

        [Test]
        public void IrregularFacets_AreFixedAndBreakUpTheGrid()
        {
            var view = BuildTerrain(Trough, facetSamples: 8, jitter: 0.25f);
            var first = RenderTopDown();
            Object.DestroyImmediate(_camera);
            var second = RenderTopDown();
            CollectionAssert.AreEqual(first.GetPixels32(), second.GetPixels32(), "same lattice every frame");

            Object.DestroyImmediate(_camera);
            _material.SetFloat("_FacetJitter", 0f);
            var regular = RenderTopDown();
            bool jitterVisible = CountRowsNotUniform(first) > 0;
            bool regularRowsUniform = CountRowsNotUniform(regular) == 0;
            Object.DestroyImmediate(first);
            Object.DestroyImmediate(second);
            Object.DestroyImmediate(regular);

            Assert.IsTrue(regularRowsUniform, "a regular lattice on a north–south trough lights each row evenly");
            Assert.IsTrue(jitterVisible, "jittered facet edges cross the rows");
            Assert.IsNotNull(view.HeightTexture);
        }

        [Test]
        public void HeightTexture_HoldsEverySampleAndChunksKnowTheirGridPosition()
        {
            var view = BuildTerrain(map => 400.0 + 0.01 * map.East + 0.02 * map.North + Math.Sin(map.East * 0.05) * 3.0);
            var texture = view.HeightTexture;
            var frame = MapFrame.Default;

            Assert.AreEqual(frame.SamplesPerSide, texture.width);
            Assert.AreEqual(frame.SamplesPerSide, texture.height);
            Assert.AreEqual(TextureFormat.RGFloat, texture.format);
            Assert.AreEqual(FilterMode.Point, texture.filterMode);
            var texels = texture.GetPixelData<float>(0);
            for (int i = 0; i < view.HeightField.SampleCount; i++)
            {
                if (texels[2 * i] != view.HeightField.GetAtIndex(i)) Assert.Fail($"texel {i}: height differs from its sample");
                if (texels[2 * i + 1] != view.Rock.WeightAtIndex(i)) Assert.Fail($"texel {i}: rock differs from the rock cover");
            }

            var properties = new MaterialPropertyBlock();
            int index = 0;
            foreach (var chunk in view.Layout.Chunks)
            {
                var renderer = view.ChunkObjects[index++].GetComponent<MeshRenderer>();
                renderer.GetPropertyBlock(properties);
                Assert.AreSame(texture, properties.GetTexture("_TerrainHeights"));
                Assert.AreEqual(new Vector4(chunk.FirstColumn, chunk.FirstRow, 4f, 500f), properties.GetVector("_ChunkGrid"));
            }

            view.Clear();
            Assert.IsNull(view.HeightTexture);
            Assert.IsTrue(texture == null, "the texture is destroyed with the chunks");
        }

        // Step 2.2 · rock

        [Test]
        public void SteepPlane_IsRockBelowItsSlopeAndSnowAbove()
        {
            var view = BuildTerrain(map => 200.0 + Math.Tan(35.0 * Math.PI / 180.0) * map.North, rockThreshold: 90.0);
            var snow = RenderTopDown();
            Object.DestroyImmediate(_camera);
            view.SetRockThreshold(30.0);
            var rock = RenderTopDown();
            Object.DestroyImmediate(_camera);
            view.SetRockThreshold(40.0);
            var snowAgain = RenderTopDown();

            int rockPixels = CountRockPixels(rock, snow), snowPixels = CountRockPixels(snowAgain, snow);
            CollectionAssert.AreEqual(snow.GetPixels32(), snowAgain.GetPixels32(), "above its slope the plane is plain snow");
            Object.DestroyImmediate(snow);
            Object.DestroyImmediate(rock);
            Object.DestroyImmediate(snowAgain);

            Assert.AreEqual(ImageSize * ImageSize, rockPixels, "a 35° plane is all rock at a 30° threshold");
            Assert.AreEqual(0, snowPixels);
        }

        [Test]
        public void RockEdge_MovesToWhereTheThresholdPredicts([Values(25.0, 30.0)] double threshold)
        {
            // Slope grows eastward: grade 0.18 at the west edge of the view to 0.84 at the east edge.
            var view = BuildTerrain(Ramp, facetSamples: 1, jitter: 0f, rockThreshold: 90.0);
            var snow = RenderTopDown();
            Object.DestroyImmediate(_camera);
            view.SetRockThreshold(threshold, 0.0);
            var image = RenderTopDown();

            double predictedEast = RampEastAtDegrees(threshold);
            int row = ImageSize / 2 + 9;
            int firstRock = -1;
            for (int x = 0; x < ImageSize; x++)
            {
                if (IsRock(image.GetPixel(x, row), snow.GetPixel(x, row))) { firstRock = x; break; }
            }
            int rockPixels = CountRockPixels(image, snow);
            Object.DestroyImmediate(snow);
            Object.DestroyImmediate(image);

            double foundEast = ChunkCornerMeters - HalfViewMeters + (firstRock + 0.5) * (2.0 * HalfViewMeters / ImageSize);
            TestContext.WriteLine($"{threshold}°: rock from east {foundEast:0.0} m, predicted {predictedEast:0.0} m, rock share of view {rockPixels / (double)(ImageSize * ImageSize):P1}");
            Assert.That(firstRock, Is.GreaterThan(0), "snow on the gentle west side");
            Assert.AreEqual(predictedEast, foundEast, MapFrame.Default.SampleSpacingMeters + 0.5, "edge within one sample of the prediction");

            double predictedShare = (ChunkCornerMeters + HalfViewMeters - predictedEast) / (2.0 * HalfViewMeters);
            Assert.AreEqual(predictedShare, rockPixels / (double)(ImageSize * ImageSize), 0.06, "rock share of the view");
            Assert.AreEqual(threshold, view.Rock.Settings.ThresholdDegrees);
        }

        static double Ramp(MapPoint map)
        {
            double d = map.East - (ChunkCornerMeters - HalfViewMeters);
            return 300.0 + 0.18 * d + 0.004125 * d * d; // grade 0.18 + 0.00825 d
        }

        static double RampEastAtDegrees(double degrees) =>
            ChunkCornerMeters - HalfViewMeters + (Math.Tan(degrees * Math.PI / 180.0) - 0.18) / 0.00825;

        /// <summary>Rock is dark: much less light than plain snow rendered at the same pixel.</summary>
        static bool IsRock(Color pixel, Color snow) => pixel.r + pixel.g + pixel.b < 0.75f * (snow.r + snow.g + snow.b);

        static int CountRockPixels(Texture2D image, Texture2D snow)
        {
            var a = image.GetPixels();
            var b = snow.GetPixels();
            int count = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (IsRock(a[i], b[i])) count++;
            }
            return count;
        }

        // Fixture

        static double Trough(MapPoint map)
        {
            double d = map.North - ChunkCornerMeters;
            return 500.0 + 0.0075 * d * d; // slope −0.6 … +0.6 across the view
        }

        int Transitions(int facetSamples)
        {
            Object.DestroyImmediate(_terrain);
            Object.DestroyImmediate(_camera);
            Object.DestroyImmediate(_light);
            Object.DestroyImmediate(_material);
            BuildTerrain(Trough, facetSamples: facetSamples, jitter: 0f);
            var image = RenderTopDown();
            int count = 0;
            for (int y = 1; y < ImageSize; y++)
            {
                if (MaxChannelDifference(image.GetPixel(ImageSize / 2 + 7, y), image.GetPixel(ImageSize / 2 + 7, y - 1)) >= 2) count++;
            }
            Object.DestroyImmediate(image);
            return count;
        }

        static int CountRowsNotUniform(Texture2D image)
        {
            int rows = 0;
            for (int y = 0; y < ImageSize; y++)
            {
                var first = image.GetPixel(0, y);
                for (int x = 1; x < ImageSize; x++)
                {
                    if (MaxChannelDifference(image.GetPixel(x, y), first) > 2) { rows++; break; }
                }
            }
            return rows;
        }

        static double Tent(MapPoint map) => 600.0 - 0.4 * Math.Abs(map.North - CrestNorthMeters);

        TerrainView BuildTerrain(Func<MapPoint, double> height, float faceting = 1f, int facetSamples = -1, float jitter = -1f,
            double rockThreshold = 90.0, double rockBlend = 0.0)
        {
            var frame = MapFrame.Default;
            var field = HeightField.Flat(frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
            {
                field.SetAtIndex(i, (float)height(frame.SampleToMap(frame.FromIndex(i))));
            }

            _material = new Material(SnowShader);
            _material.SetFloat("_Faceting", faceting);
            if (facetSamples > 0) _material.SetFloat("_FacetSamples", facetSamples);
            if (jitter >= 0f) _material.SetFloat("_FacetJitter", jitter);

            _terrain = new GameObject("SnowTerrain");
            var view = _terrain.AddComponent<TerrainView>();
            var serialized = new SerializedObject(view);
            serialized.FindProperty("material").objectReferenceValue = _material;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            view.Build(field);
            view.SetRockThreshold(rockThreshold, rockBlend);

            _light = new GameObject("Sun");
            var light = _light.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = SunColor;
            light.intensity = 1f;
            light.shadows = LightShadows.None;
            _light.transform.rotation = Quaternion.Euler(40f, 0f, 0f); // from the south, 40° up
            RenderSettings.sun = light;
            return view;
        }

        static void AssertViewSpansFourChunks(TerrainView view)
        {
            Assert.AreEqual(50, view.Layout.ChunkIntervals);
            Assert.AreEqual(0.0, ChunkCornerMeters % (view.Layout.ChunkIntervals * MapFrame.Default.SampleSpacingMeters), 1e-9);
        }

        Texture2D RenderTopDown()
        {
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null),
                "rendering checks need a graphics device (run without -nographics)");
            _camera = new GameObject("TopDownCamera");
            var camera = _camera.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = HalfViewMeters;
            camera.nearClipPlane = 1f;
            camera.farClipPlane = 3000f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowMSAA = false;
            // The chunk corner (map 1,000, 1,000) is the world origin; screen up is north.
            _camera.transform.SetPositionAndRotation(new Vector3(0f, 2000f, 0f), Quaternion.Euler(90f, 0f, 0f));

            var target = new RenderTexture(ImageSize, ImageSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = 1,
            };
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(ImageSize, ImageSize, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, ImageSize, ImageSize), 0, 0);
                image.Apply();
                return image;
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                Object.DestroyImmediate(target);
            }
        }

        /// <summary>Image row (bottom = south) whose center lies at <paramref name="northMeters"/>.</summary>
        static int RowAt(double northMeters) =>
            (int)Math.Floor((northMeters - ChunkCornerMeters + HalfViewMeters) / (2.0 * HalfViewMeters) * ImageSize);

        static Color RowColor(Texture2D image, double northMeters)
        {
            int row = RowAt(northMeters);
            Assert.That(row, Is.InRange(0, ImageSize - 1), "sample row inside the image");
            return image.GetPixel(ImageSize / 4, row);
        }

        /// <summary>Rows (sampled down the middle column) whose color matches neither face.</summary>
        static int CountBlendedRows(Texture2D image, Color a, Color b)
        {
            int count = 0;
            for (int y = 0; y < ImageSize; y++)
            {
                var c = image.GetPixel(ImageSize / 2 + 7, y);
                if (MaxChannelDifference(c, a) > 2 && MaxChannelDifference(c, b) > 2) count++;
            }
            return count;
        }

        /// <summary>Largest change along any row; the tent is constant east–west, so seams would show here.</summary>
        static int WorstDifferenceAcrossColumns(Texture2D image)
        {
            int crest = RowAt(CrestNorthMeters);
            int worst = 0;
            for (int y = 0; y < ImageSize; y++)
            {
                if (Math.Abs(y - crest) <= 1) continue; // the crest edge itself falls between pixel rows
                var first = image.GetPixel(0, y);
                for (int x = 1; x < ImageSize; x++)
                {
                    worst = Math.Max(worst, MaxChannelDifference(image.GetPixel(x, y), first));
                }
            }
            return worst;
        }

        static int MaxChannelDifference(Color a, Color b)
        {
            Color32 p = a, q = b;
            return Math.Max(Math.Abs(p.r - q.r), Math.Max(Math.Abs(p.g - q.g), Math.Abs(p.b - q.b)));
        }
    }
}
