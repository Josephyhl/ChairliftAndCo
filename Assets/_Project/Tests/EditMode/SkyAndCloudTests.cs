using System;
using System.Linq;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Runtime.Sky;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 2.6: gradient sky, fair-weather clouds and long-range sun shadows.</summary>
    public class SkyAndCloudTests
    {
        // Cloud shapes

        [Test]
        public void CloudVariations_AreReproducibleLowPolyAndFlatBottomed()
        {
            var first = CloudGenerator.StandardVariations();
            var second = CloudGenerator.StandardVariations();
            Assert.AreEqual(CloudGenerator.StandardVariationCount, first.Count);

            for (int v = 0; v < first.Count; v++)
            {
                var c = first[v];
                CollectionAssert.AreEqual(c.Positions, second[v].Positions, $"variant {v} is reproducible");
                Assert.That(c.TriangleCount, Is.InRange(60, CloudGenerator.MaxTriangles), $"variant {v} is low-poly");
                Assert.That(c.Puffs, Is.InRange(3, 6));

                float minY = float.MaxValue;
                for (int i = 1; i < c.Positions.Length; i += 3) minY = Math.Min(minY, c.Positions[i]);
                Assert.AreEqual(0f, minY, "the base sits at y = 0");

                int flatUnder = 0;
                for (int t = 0; t < c.TriangleCount; t++)
                {
                    int a = c.Triangles[3 * t], b = c.Triangles[3 * t + 1], d = c.Triangles[3 * t + 2];
                    var pa = P(c.Positions, a); var pb = P(c.Positions, b); var pd = P(c.Positions, d);
                    var n = P(c.Normals, a);
                    Assert.That(Vector3.Dot(Vector3.Cross(pb - pa, pd - pa).normalized, n), Is.GreaterThan(0.99f), "winding matches the face normal");
                    if (n.y < -0.999f) flatUnder++;
                }

                Assert.That(flatUnder, Is.GreaterThan(0), "a flat underside");
                Assert.That(c.WidthMeters, Is.GreaterThan(c.DepthMeters), "longest east–west");
                Assert.That(c.WidthMeters, Is.InRange(150.0, 400.0));
            }

            Assert.That(first.Select(c => c.TriangleCount).Distinct().Count(), Is.GreaterThan(1), "variations differ");
        }

        [Test]
        public void CloudColors_AreWhiteOnTopAndBlueGreyUnderneath()
        {
            var c = CloudGenerator.Generate(0);
            for (int v = 0; v < c.VertexCount; v++)
            {
                float ny = c.Normals[3 * v + 1];
                float r = c.Colors[3 * v], b = c.Colors[3 * v + 2];
                if (ny > 0.5f) Assert.That(r, Is.GreaterThan(0.95f), "top faces are white");
                if (ny < -0.999f)
                {
                    Assert.AreEqual(CloudGenerator.UnderColor[0], r, 1e-6f);
                    Assert.That(b, Is.GreaterThan(r), "underside is blue-grey");
                }
            }
        }

        // Cloud placement

        [Test]
        public void CloudLayout_FramesTheMapWithoutEverCoveringIt()
        {
            var settings = new CloudSettings();
            var clouds = CloudLayout.Generate(20261225, settings);
            var again = CloudLayout.Generate(20261225, settings);
            Assert.AreEqual(settings.Count, clouds.Count);

            double halfDiagonal = MapFrame.Default.SizeMeters / Math.Sqrt(2.0);
            double widest = CloudGenerator.StandardVariations().Max(c => Math.Sqrt(c.WidthMeters * c.WidthMeters + c.DepthMeters * c.DepthMeters)) / 2.0;
            for (int i = 0; i < clouds.Count; i++)
            {
                var c = clouds[i];
                Assert.AreEqual(c.AngleRadians, again[i].AngleRadians, "reproducible");
                Assert.That(c.AltitudeMeters, Is.InRange(settings.MinAltitudeMeters, settings.MaxAltitudeMeters));
                Assert.That(c.RadiusMeters - widest * c.Scale, Is.GreaterThan(halfDiagonal), $"cloud {i} never reaches over the map");
                Assert.That(c.RadiusMeters, Is.LessThanOrEqualTo(settings.OuterRadiusMeters));
            }

            // Even spread: no gap round the ring wider than three average spacings.
            var angles = clouds.Select(c => (c.AngleRadians % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI)).OrderBy(a => a).ToList();
            double widestGap = angles.Zip(angles.Skip(1), (a, b) => b - a).Append(angles[0] + 2 * Math.PI - angles[angles.Count - 1]).Max();
            Assert.That(widestGap, Is.LessThan(3 * 2 * Math.PI / clouds.Count));
        }

        [Test]
        public void Drift_MovesCloudsRoundTheRingAtConstantRadius()
        {
            var cloud = CloudLayout.Generate(1)[0];
            var (e0, n0) = cloud.OffsetAt(0, 4);
            var (e1, n1) = cloud.OffsetAt(100, 4);
            Assert.AreEqual(cloud.RadiusMeters, Math.Sqrt(e1 * e1 + n1 * n1), 1e-6);
            double moved = Math.Sqrt((e1 - e0) * (e1 - e0) + (n1 - n0) * (n1 - n0));
            Assert.AreEqual(400.0, moved, 1.0, "4 m/s for 100 s");
            Assert.AreEqual((e0, n0), cloud.OffsetAt(0, 0), "no wind, no drift");
        }

        [Test]
        public void CloudView_BuildsUnshadowedCloudsAtTheirLayoutPositions()
        {
            var go = new GameObject("CloudViewTest");
            var material = new Material(Shader.Find(ConiferMeshFactory.ShaderName));
            try
            {
                var view = go.AddComponent<CloudView>();
                var serialized = new SerializedObject(view);
                serialized.FindProperty("material").objectReferenceValue = material;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                view.Build();

                Assert.AreEqual(view.Settings.Count, view.CloudObjects.Count);
                Assert.AreEqual(CloudGenerator.StandardVariationCount, view.VariantMeshes.Count);
                for (int i = 0; i < view.Clouds.Count; i++)
                {
                    var cloud = view.Clouds[i];
                    var t = view.CloudObjects[i].transform;
                    Assert.AreEqual((float)cloud.AltitudeMeters, t.localPosition.y, 1e-3f);
                    Assert.AreEqual((float)cloud.RadiusMeters, new Vector2(t.localPosition.x, t.localPosition.z).magnitude, 0.05f);
                    var renderer = view.CloudObjects[i].GetComponent<MeshRenderer>();
                    Assert.AreEqual(ShadowCastingMode.Off, renderer.shadowCastingMode);
                    Assert.IsFalse(renderer.receiveShadows);
                    Assert.AreSame(view.VariantMeshes[cloud.Variant], view.CloudObjects[i].GetComponent<MeshFilter>().sharedMesh);
                    Assert.AreEqual(HideFlags.DontSave, view.CloudObjects[i].hideFlags);
                }

                var before = view.CloudObjects[0].transform.localPosition;
                view.Place(60);
                Assert.AreNotEqual(before, view.CloudObjects[0].transform.localPosition, "clouds drift");

                view.Build();
                Assert.AreEqual(view.Settings.Count, go.transform.childCount, "rebuilding leaves no leftovers");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(material);
            }
        }

        // Sky and shadows

        [Test]
        public void Sky_IsBluerOverheadThanAtTheHorizonAndPaleBelowIt()
        {
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null), "rendering checks need a graphics device");
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var shader = Shader.Find(BootstrapSceneSetup.SkyShaderName);
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            var sky = new Material(shader);
            var cameraObject = new GameObject("SkyCamera");
            try
            {
                RenderSettings.skybox = sky;
                RenderSettings.fog = false;
                var camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.fieldOfView = 20f;
                camera.allowMSAA = false;

                Color up = RenderCenter(camera, Quaternion.Euler(-80f, 0f, 0f));
                Color horizon = RenderCenter(camera, Quaternion.Euler(-2f, 0f, 0f));
                Color below = RenderCenter(camera, Quaternion.Euler(40f, 0f, 0f));

                Assert.That(up.b - up.r, Is.GreaterThan(horizon.b - horizon.r + 0.15f), "zenith is a deeper blue");
                Assert.That(horizon.grayscale, Is.GreaterThan(up.grayscale), "horizon is paler");
                Assert.That(Math.Min(below.r, Math.Min(below.g, below.b)), Is.GreaterThan(0.6f), "below the horizon is pale haze, not dark ground");
                Assert.That(below.b, Is.GreaterThan(below.r), "with a cool tint");
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(sky);
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        [Test]
        public void PcQuality_ShadowsReachAcrossTheMountain()
        {
            var asset = GraphicsSettings.defaultRenderPipeline;
            Assert.IsNotNull(asset, "the project uses a render pipeline asset");
            Assert.AreEqual("PC_RPAsset", asset.name);
            var serialized = new SerializedObject(asset);
            Assert.That(serialized.FindProperty("m_ShadowDistance").floatValue, Is.GreaterThanOrEqualTo(1000f), "trees cast shadows in the home view, not only within 50 m");
            Assert.AreEqual(4096, serialized.FindProperty("m_MainLightShadowmapResolution").intValue);
            Assert.AreEqual(4, serialized.FindProperty("m_ShadowCascadeCount").intValue);
        }

        static Vector3 P(float[] a, int v) => new Vector3(a[3 * v], a[3 * v + 1], a[3 * v + 2]);

        static Color RenderCenter(Camera camera, Quaternion rotation)
        {
            const int size = 32;
            camera.transform.SetPositionAndRotation(Vector3.zero, rotation);
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(size, size, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                image.Apply();
                var color = image.GetPixel(size / 2, size / 2);
                Object.DestroyImmediate(image);
                return color;
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                Object.DestroyImmediate(target);
            }
        }
    }
}
