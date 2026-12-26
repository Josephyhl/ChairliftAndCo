using System;
using System.Linq;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 2.3. Acceptance: "inspect silhouettes at three zoom levels" — each variation rendered from
    /// the side through URP with the real shader at close (40 m: whole tree fills the frame), mid
    /// (120 m: station scale) and far (300 m: a stand of trees) range.
    /// </summary>
    public class ConiferSilhouetteTests
    {
        const int ImageSize = 256;
        const float FieldOfView = 30f;
        static readonly float[] Distances = { 40f, 120f, 300f };
        static readonly Color Background = new Color(1f, 0f, 1f); // nothing on a tree is magenta

        GameObject _tree, _camera, _light;
        Material _material;
        Mesh _mesh;
        bool _asyncCompilation;

        [SetUp]
        public void SetUp()
        {
            _asyncCompilation = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;

            _light = new GameObject("Sun");
            var light = _light.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.95f, 0.85f);
            light.shadows = LightShadows.None;
            _light.transform.rotation = Quaternion.Euler(40f, 20f, 0f);
            RenderSettings.sun = light;

            var shader = Shader.Find(ConiferMeshFactory.ShaderName);
            Assert.IsNotNull(shader);
            _material = new Material(shader);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_tree);
            Object.DestroyImmediate(_camera);
            Object.DestroyImmediate(_light);
            Object.DestroyImmediate(_material);
            Object.DestroyImmediate(_mesh);
            ShaderUtil.allowAsyncCompilation = _asyncCompilation;
        }

        [Test]
        public void Shader_CompilesWithLightingShadowAndDepthPasses()
        {
            Assert.IsFalse(ShaderUtil.ShaderHasError(_material.shader));
            foreach (var pass in new[] { "FacetedVertexColor", "ShadowCaster", "DepthOnly" })
            {
                Assert.That(_material.FindPass(pass), Is.GreaterThanOrEqualTo(0), pass);
            }
            Assert.IsTrue(_material.enableInstancing || _material.shader.isSupported);
        }

        [Test]
        public void MeshFactory_CopiesTheConiferData()
        {
            var data = ConiferGenerator.Generate(0);
            _mesh = ConiferMeshFactory.CreateMesh(data);
            Assert.AreEqual(data.VertexCount, _mesh.vertexCount);
            CollectionAssert.AreEqual(data.Triangles, _mesh.triangles);
            Assert.AreEqual(data.HeightMeters, _mesh.bounds.max.y, 1e-4);
            Assert.AreEqual(0.0, _mesh.bounds.min.y, 1e-6);
            Assert.AreEqual(new Color(data.Colors[0], data.Colors[1], data.Colors[2], 1f), _mesh.colors[0]);
        }

        [Test]
        public void Silhouettes_ReadAtAllThreeZoomLevels([NUnit.Framework.Range(0, ConiferGenerator.StandardVariationCount - 1)] int variant)
        {
            var data = ConiferGenerator.Generate(variant);
            PlaceTree(data);

            var aspects = new double[Distances.Length];
            for (int z = 0; z < Distances.Length; z++)
            {
                var mask = Silhouette(RenderSide(data, Distances[z]));
                var s = Measure(mask);
                aspects[z] = s.CanopyRows / (double)s.MaxWidth;
                double pixelsPerMeter = ImageSize / (2.0 * Distances[z] * Math.Tan(FieldOfView * 0.5 * Math.PI / 180.0));
                double expectedHeight = data.HeightMeters * pixelsPerMeter;
                double expectedTipRow = ImageSize / 2.0 + 0.5 * data.HeightMeters * pixelsPerMeter; // the tip is on the axis
                TestContext.WriteLine($"variant {variant} at {Distances[z]} m: {s.Height} x {s.MaxWidth} px (full tree {expectedHeight:0.0} px), " +
                    $"tip row {s.Top} (expected {expectedTipRow:0.0}), top-quarter width {s.TopQuarterWidth}, canopy rows {s.CanopyRows}");

                Assert.That(s.Height, Is.GreaterThanOrEqualTo(8), $"{Distances[z]} m: tall enough to read");
                // A sharp apex narrows below a pixel, so the last row or two drop out: the tip may read low, never high.
                Assert.That(s.Top, Is.InRange(expectedTipRow - 3.5, expectedTipRow + 1.0), $"{Distances[z]} m: the tip sits where the camera predicts");
                Assert.That(s.Height, Is.InRange(0.55 * expectedHeight - 1.0, 1.1 * expectedHeight + 2.0), $"{Distances[z]} m: size follows distance");
                Assert.That(s.TopQuarterWidth, Is.LessThan(0.7 * s.MaxWidth), $"{Distances[z]} m: pointed top");
                if (Distances[z] <= 120f)
                {
                    Assert.That(s.Gaps, Is.EqualTo(0), $"{Distances[z]} m: one connected outline from tip to base");
                    Assert.AreEqual(expectedHeight, s.Height, expectedHeight * 0.15 + 2.0, $"{Distances[z]} m: trunk to tip visible");
                }
            }

            Assert.AreEqual(aspects[0], aspects[1], 0.3 * aspects[0], "the canopy keeps its proportions from close to mid");
            Assert.AreEqual(aspects[0], aspects[2], 0.35 * aspects[0], "and from close to far");
        }

        [Test]
        public void Silhouettes_TellTheFormsApartAndNoTwoVariationsMatch()
        {
            var masks = new bool[ConiferGenerator.StandardVariationCount][];
            var aspect = new double[masks.Length];
            for (int v = 0; v < masks.Length; v++)
            {
                var data = ConiferGenerator.Generate(v);
                PlaceTree(data);
                masks[v] = Silhouette(RenderSide(data, Distances[1], aimHeight: 7f));
                var s = Measure(masks[v]);
                aspect[v] = s.CanopyRows / (double)s.MaxWidth;
                Object.DestroyImmediate(_tree);
                Object.DestroyImmediate(_camera);
                Object.DestroyImmediate(_mesh);
            }

            for (int i = 0; i < masks.Length; i++)
            for (int j = i + 1; j < masks.Length; j++)
            {
                double iou = IntersectionOverUnion(masks[i], masks[j]);
                TestContext.WriteLine($"variants {i}/{j}: silhouette overlap {iou:P0}");
                Assert.That(iou, Is.LessThan(0.9), $"variants {i} and {j} look different from the side");
            }

            double slender = new[] { 0, 3 }.Min(v => aspect[v]);
            double broad = new[] { 1, 4 }.Max(v => aspect[v]);
            Assert.That(slender, Is.GreaterThan(1.2 * broad), "slender trees read narrower than broad ones");
        }

        [Test]
        public void Foliage_ReadsAsDarkEvergreen()
        {
            var data = ConiferGenerator.Generate(1);
            PlaceTree(data);
            var image = RenderSide(data, Distances[0]);
            var pixels = image.GetPixels().Where(p => !IsBackground(p)).ToArray();
            Object.DestroyImmediate(image);

            int greenDark = pixels.Count(p => p.g > p.r && p.g >= p.b * 0.9f && p.grayscale < 0.45f);
            int snow = pixels.Count(p => p.grayscale > 0.75f);
            TestContext.WriteLine($"{pixels.Length} tree pixels: {greenDark} dark green, {snow} snow");
            Assert.That(greenDark, Is.GreaterThan(pixels.Length / 3), "mostly dark green");
            Assert.That(snow, Is.GreaterThan(0), "snow on the tiers");
        }

        // Fixture

        struct Shape
        {
            public int Height, Top, MaxWidth, TopQuarterWidth, Gaps, CanopyRows;
        }

        void PlaceTree(ConiferMesh data)
        {
            _mesh = ConiferMeshFactory.CreateMesh(data);
            _tree = new GameObject("Conifer");
            _tree.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _tree.AddComponent<MeshRenderer>().sharedMaterial = _material;
        }

        /// <summary>Camera due south of the tree, level, aimed at <paramref name="aimHeight"/> (default: mid-height).</summary>
        Texture2D RenderSide(ConiferMesh data, float distance, float aimHeight = -1f)
        {
            float y = aimHeight >= 0f ? aimHeight : (float)data.HeightMeters * 0.5f;
            Object.DestroyImmediate(_camera);
            _camera = new GameObject("SideCamera");
            var camera = _camera.AddComponent<Camera>();
            camera.fieldOfView = FieldOfView;
            camera.nearClipPlane = 0.5f;
            camera.farClipPlane = 1000f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.allowMSAA = false;
            _camera.transform.SetPositionAndRotation(new Vector3(0f, y, -distance), Quaternion.identity);

            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null),
                "rendering checks need a graphics device (run without -nographics)");
            var target = new RenderTexture(ImageSize, ImageSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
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

        static bool IsBackground(Color c) => Math.Abs(c.r - 1f) + c.g + Math.Abs(c.b - 1f) < 0.3f;

        static bool[] Silhouette(Texture2D image)
        {
            var pixels = image.GetPixels();
            Object.DestroyImmediate(image);
            return pixels.Select(p => !IsBackground(p)).ToArray();
        }

        static Shape Measure(bool[] mask)
        {
            int top = -1, bottom = -1;
            var widths = new int[ImageSize];
            for (int y = 0; y < ImageSize; y++)
            {
                int min = int.MaxValue, max = -1;
                for (int x = 0; x < ImageSize; x++)
                {
                    if (!mask[y * ImageSize + x]) continue;
                    min = Math.Min(min, x);
                    max = Math.Max(max, x);
                }

                if (max < 0) continue;
                widths[y] = max - min + 1;
                if (bottom < 0) bottom = y;
                top = y;
            }

            Assert.That(top, Is.GreaterThanOrEqualTo(0), "tree is visible");
            int height = top - bottom + 1;
            int gaps = Enumerable.Range(bottom, height).Count(y => widths[y] == 0);
            int quarter = Math.Max(1, height / 4);
            int topQuarterWidth = Enumerable.Range(top - quarter + 1, quarter).Max(y => widths[y]);
            int maxWidth = widths.Max();
            int canopyRows = widths.Count(w => w >= 0.15 * maxWidth); // rows wider than trunk and tip
            return new Shape { Height = height, Top = top, MaxWidth = maxWidth, TopQuarterWidth = topQuarterWidth, Gaps = gaps, CanopyRows = canopyRows };
        }

        static double IntersectionOverUnion(bool[] a, bool[] b)
        {
            int both = 0, either = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] && b[i]) both++;
                if (a[i] || b[i]) either++;
            }
            return (double)both / either;
        }
    }
}
